using System.Security.Claims;
using System.Security.Cryptography;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using Ibcraft.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ibcraft.API.Endpoints;

internal static class ProfileConnections
{
    private const string Settings = "/profile/settings";
    private const string Marker = "ib:connect";
    private static readonly string[] Providers = ["Google", "Discord"];

    private sealed record Flow(Guid User, string Session, string Version, string Action, string Target,
        string Proof, DateTimeOffset Until, string? ConfirmedKey = null);

    // The OAuth handler protects the nonce and enforces browser correlation. The server
    // consumes each stage once, even if two callbacks race with the same cookie.
    private sealed class Step(Flow flow, string provider)
    {
        private int used;
        public Flow? Take(string scheme) =>
            scheme == provider && Interlocked.Exchange(ref used, 1) == 0 ? flow : null;
    }

    private static T Service<T>(HttpContext http) where T : notnull => http.RequestServices.GetRequiredService<T>();
    private static DateTimeOffset Now(HttpContext http) =>
        (http.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
    private static IResult Back(string result) => Results.LocalRedirect(Settings + "?connection=" + result);
    private static async Task<bool> Enabled(HttpContext http, string name) =>
        Providers.Contains(name) && await Service<IAuthenticationSchemeProvider>(http).GetSchemeAsync(name) != null;

    private static async Task<bool> PasswordAvailable(UserManager<UserEntity> users, UserEntity user)
    {
        // The public sign-in screen only offers external providers. Staff can also use /admin/login.
        return !string.IsNullOrWhiteSpace(user.Email) && await users.HasPasswordAsync(user) &&
            (await users.IsInRoleAsync(user, AdminEndpoints.AdminRole) ||
             await users.IsInRoleAsync(user, AdminEndpoints.SeniorModeratorRole) ||
             await users.IsInRoleAsync(user, AdminEndpoints.ModeratorRole));
    }

    internal static async Task<IResult> List(HttpContext http, UserManager<UserEntity> users, IAntiforgery csrf)
    {
        var user = await users.GetUserAsync(http.User);
        if (user == null || await users.IsLockedOutAsync(user)) return Results.Unauthorized();
        var logins = await users.GetLoginsAsync(user);
        var providers = new List<object>();
        foreach (var name in Providers.Append("Telegram"))
        {
            var linked = logins.Any(x => x.LoginProvider == name);
            var enabled = await Enabled(http, name);
            if (enabled || linked || name == "Telegram" &&
                !string.IsNullOrWhiteSpace(Service<IConfiguration>(http)["Authentication:Telegram:BotToken"]))
                providers.Add(new { name, linked, enabled });
        }
        return Results.Ok(new
        {
            accountId = user.Id,
            // Keep one JWT jti throughout both OAuth callbacks. Renew before starting
            // only if this session can actually outlive the five-minute confirmation.
            renewBeforeAction = long.TryParse(http.User.FindFirstValue("exp"), out var exp) &&
                exp <= Now(http).AddMinutes(6).ToUnixTimeSeconds() &&
                user.TokenExpiration > Now(http).UtcDateTime.AddMinutes(6) &&
                !string.IsNullOrEmpty(user.RefreshToken) && http.Request.Cookies["REFRESH_TOKEN"] == user.RefreshToken,
            csrf = csrf.GetAndStoreTokens(http).RequestToken, providers,
            hasPassword = await users.HasPasswordAsync(user),
            canSignInWithPassword = await PasswordAvailable(users, user)
        });
    }

    internal static async Task<IResult> Start(HttpContext http, UserManager<UserEntity> users, IAntiforgery csrf)
    {
        // UseApiSafety checks the origin against the configured allowlist before this endpoint.
        if (string.IsNullOrWhiteSpace(http.Request.Headers.Origin) || !http.Request.HasFormContentType ||
            !await csrf.IsRequestValidAsync(http)) return Results.Forbid();
        var user = await users.GetUserAsync(http.User);
        var session = http.User.FindFirstValue("jti");
        if (user == null || string.IsNullOrEmpty(session) || await users.IsLockedOutAsync(user))
            return Results.Unauthorized();

        var form = await http.Request.ReadFormAsync();
        var target = form["target"].ToString();
        var proof = form["proof"].ToString();
        var action = form["action"].ToString();
        if (action is not ("link" or "unlink") || target == proof ||
            (action == "unlink" && form["confirm"] != "yes") || !await Enabled(http, target))
            return Back("unavailable");

        var linked = await users.GetLoginsAsync(user);
        if (linked.Count(x => x.LoginProvider == target) != (action == "link" ? 0 : 1))
            return Back("changed");

        var flow = new Flow(user.Id, session, AuthProvider.SessionVersion(user), action, target, proof,
            Now(http).AddMinutes(5));
        if (proof != "Password")
        {
            if (!await Enabled(http, proof) || !linked.Any(x => x.LoginProvider == proof))
                return Back("no_backup");
            return Challenge(http, flow, proof);
        }

        if (!await users.HasPasswordAsync(user) || action == "unlink" && !await PasswordAvailable(users, user))
            return Back("no_backup");
        var password = form["password"].ToString();
        if (password.Length is < 1 or > 256) return Back("proof");
        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return Back("proof");
        }
        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded) return Back("changed");
        return action == "link" ? Challenge(http, flow, target) : await Finish(http, flow, null);
    }

    private static IResult Challenge(HttpContext http, Flow flow, string provider)
    {
        var ttl = flow.Until - Now(http);
        if (ttl <= TimeSpan.Zero) return Back("expired");
        var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        Service<IMemoryCache>(http).Set(Marker + nonce, new Step(flow, provider), ttl);
        var props = new AuthenticationProperties { RedirectUri = Settings };
        props.Items[Marker] = nonce;
        props.Items["ib:provider"] = provider;
        return Results.Challenge(props, [provider]);
    }

    internal static void Configure(OAuthOptions options)
    {
        options.UsePkce = true;
        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            var url = context.RedirectUri;
            if (context.Properties.Items.ContainsKey(Marker))
                url = QueryHelpers.AddQueryString(url, "prompt",
                    context.Scheme.Name == "Google" ? "select_account" : "consent");
            context.Response.Redirect(url);
            return Task.CompletedTask;
        };
        options.Events.OnTicketReceived = async ticket =>
        {
            if (ticket.Properties?.GetString(Marker) is not string nonce) return;
            // Connection callbacks must never produce a normal External login cookie.
            ticket.HandleResponse();
            var http = ticket.HttpContext;
            var result = await Continue(http, ticket, nonce);
            await result.ExecuteAsync(http);
        };
        options.Events.OnRemoteFailure = failure =>
        {
            failure.HandleResponse();
            failure.Response.Redirect(failure.Properties?.Items.ContainsKey(Marker) == true
                ? Settings + "?connection=expired" : "/auth/login?error=external_login_failed");
            return Task.CompletedTask;
        };
    }

    private static async Task<IResult> Continue(HttpContext http, TicketReceivedContext ticket, string nonce)
    {
        var scheme = ticket.Scheme.Name;
        var key = ticket.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var step = Service<IMemoryCache>(http).Get<Step>(Marker + nonce);
        if (step?.Take(scheme) is not Flow flow || Now(http) >= flow.Until || ticket.ReturnUri != Settings ||
            ticket.Properties?.GetString("ib:provider") != scheme ||
            http.Request.Path != "/signin-" + scheme.ToLowerInvariant() ||
            string.IsNullOrWhiteSpace(key) || key.Length > 128) return Back("expired");

        // RemoteAuthenticationHandler runs before the default JWT middleware.
        var auth = await http.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (!auth.Succeeded || auth.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) != flow.User.ToString() ||
            auth.Principal.FindFirstValue("jti") != flow.Session ||
            auth.Principal.FindFirstValue("session_version") != flow.Version) return Back("expired");

        if (scheme == flow.Target) return await Finish(http, flow, key);
        var users = Service<UserManager<UserEntity>>(http);
        var owner = await users.FindByLoginAsync(scheme, key);
        if (scheme != flow.Proof || owner?.Id != flow.User) return Back("proof");
        flow = flow with { ConfirmedKey = key };
        return flow.Action == "link" ? Challenge(http, flow, flow.Target) : await Finish(http, flow, null);
    }

    private static async Task<IResult> Finish(HttpContext http, Flow flow, string? key)
    {
        var db = Service<IbCraftDbContext>(http);
        var users = Service<UserManager<UserEntity>>(http);
        var auth = Service<IAuthProvider>(http);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(http.RequestAborted);
            // Lock this account before checking the remaining methods. Drop the instance
            // previously loaded during bearer validation and read the latest security stamp.
            db.ChangeTracker.Clear();
            var stamp = Guid.NewGuid().ToString();
            if (await db.Users.Where(x => x.Id == flow.User)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConcurrencyStamp, stamp)) != 1)
                return Back("changed");
            var user = await users.FindByIdAsync(flow.User.ToString());
            if (user == null || AuthProvider.SessionVersion(user) != flow.Version ||
                await users.IsLockedOutAsync(user) || Now(http) >= flow.Until) return Back("expired");

            var logins = await users.GetLoginsAsync(user);
            var link = flow.Action == "link";
            var existing = logins.Where(l => l.LoginProvider == flow.Target).ToArray();
            if (!await Enabled(http, flow.Target) || existing.Length != (link ? 0 : 1)) return Back("changed");
            if (flow.Proof == "Password")
            {
                if (!await users.HasPasswordAsync(user) || !link && !await PasswordAvailable(users, user))
                    return Back("no_backup");
            }
            else if (flow.Target == flow.Proof || !await Enabled(http, flow.Proof) ||
                !logins.Any(l => l.LoginProvider == flow.Proof && l.ProviderKey == flow.ConfirmedKey))
                return Back("no_backup");

            if (link && (key == null || await users.FindByLoginAsync(flow.Target, key) != null))
                return Back("conflict");
            var result = link
                ? await users.AddLoginAsync(user, new UserLoginInfo(flow.Target, key!, flow.Target))
                : await users.RemoveLoginAsync(user, flow.Target, existing.Single().ProviderKey);
            if (!result.Succeeded) return Back("changed");

            // Revoke earlier tokens, preserving only the current session's existing refresh lifetime.
            var refresh = user.TokenExpiration > DateTime.UtcNow && !string.IsNullOrEmpty(user.RefreshToken) &&
                http.Request.Cookies["REFRESH_TOKEN"] == user.RefreshToken;
            user.RefreshToken = refresh ? auth.GenerateRefreshToken() : string.Empty;
            if (!refresh) user.TokenExpiration = null;
            if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) return Back("changed");
            var (jwt, expires) = auth.GenerateToken(user, await users.GetRolesAsync(user));
            await tx.CommitAsync();
            auth.WriteAuthTokenAsHttpOnlyCookie("ACCESS_TOKEN", jwt, expires);
            if (refresh) auth.WriteAuthTokenAsHttpOnlyCookie("REFRESH_TOKEN", user.RefreshToken, user.TokenExpiration!.Value);
            else http.Response.Cookies.Delete("REFRESH_TOKEN");
            return Back(link ? "linked" : "unlinked");
        }
        catch (DbUpdateException)
        {
            // The composite Identity login key also protects two different accounts racing for the same key.
            return Back("changed");
        }
    }
}
