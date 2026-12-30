using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Interfaces.Repositories;
using Ibcraft.Infrastructure;
using Ibcraft.Application.Entity;
using Ibcraft.Application.Service;
using Microsoft.Extensions.Configuration;
using Ibcraft.DataAccess;
using Ibcraft.DataAccess.Repositories;
using ibcraft.API.Extensions;
using ibcraft.API.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Ibcraft.Tests;

// Real JWT, antiforgery, correlation cookies and OAuth handlers. Never contact an IdP.
public sealed class ProfileTests : IAsyncLifetime
{
    private const string Api = "/api/auth/";
    private const string Origin = "https://site.example.test";
    private readonly SqliteConnection anchor = new($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
    // Optional real PostgreSQL integration runs against a disposable test-only server.
    private readonly string? postgres = CreatePostgresConnection();
    private static string? CreatePostgresConnection()
    {
        var connection = Environment.GetEnvironmentVariable("IBCRAFT_PROFILE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) return null;
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connection)
        {
            Database = "ibcraft_profile_qa_" + Guid.NewGuid().ToString("N"),
            Pooling = false
        };
        return builder.ConnectionString;
    }

    private readonly WebApplication app;
    private readonly Clock clock = new();
    private readonly Provider remote = new();
    private readonly CookieContainer browser = new();
    private HttpClient client = null!;

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }

    private sealed class Provider : HttpMessageHandler
    {
        public string Email = "member@example.test";
        public string Google = "g-example";
        public string Discord = "d-example";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var google = request.RequestUri!.Host.Contains("google");
            object body = request.Method == HttpMethod.Post
                ? new { access_token = "synthetic", token_type = "Bearer", expires_in = 300 }
                : new { id = google ? Google : Discord, name = "Player", username = "Player", email = Email, verified = true };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }

    public ProfileTests()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        var cfg = builder.Configuration;
        cfg["Authentication:Telegram:BotToken"] = Guid.NewGuid().ToString();
        cfg["AuthOption:Issuer"] = cfg["AuthOption:Audience"] = Origin;
        cfg["AuthOption:SecretKey"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        cfg["AuthOption:AccessTokenMinutes"] = "30";
        foreach (var provider in new[] { "Google", "Discord" })
        {
            cfg[$"Authentication:{provider}:ClientId"] = "sample";
            cfg[$"Authentication:{provider}:ClientSecret"] = Guid.NewGuid().ToString();
        }
        var services = builder.Services;
        services.AddSingleton<TimeProvider>(clock);
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddDbContext<IbCraftDbContext>(o =>
        {
            if (postgres == null) o.UseSqlite(anchor.ConnectionString);
            else o.UseNpgsql(postgres);
        });
        services.AddIdentityCore<UserEntity>(o => o.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<IbCraftDbContext>().AddDefaultTokenProviders();
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthProvider, AuthProvider>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddApiAuthentication(cfg);
        services.Configure<Microsoft.AspNetCore.Authentication.Google.GoogleOptions>("Google",
            o => o.Backchannel = new HttpClient(remote, false));
        services.Configure<Microsoft.AspNetCore.Authentication.OAuth.OAuthOptions>("Discord",
            o => o.Backchannel = new HttpClient(remote, false));
        app = builder.Build();
        app.UseApiSafety(new HashSet<string> { Origin });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("/api").MapAuthUserEndpoints();
        app.MapGroup("/api").MapAdminEndpoints();
    }

    public async Task InitializeAsync()
    {
        if (postgres == null) await anchor.OpenAsync();
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IbCraftDbContext>().Database.EnsureCreatedAsync();
        await app.StartAsync();
        client = app.GetTestClient();
        client.BaseAddress = new Uri(Origin);
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        if (postgres != null)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IbCraftDbContext>().Database.EnsureDeletedAsync();
        }
        await app.DisposeAsync();
        await anchor.DisposeAsync();
        remote.Dispose();
    }

    private async Task<HttpResponseMessage> Send(string path, HttpContent? content = null, string origin = Origin,
        CookieContainer? jar = null, HttpMethod? method = null, bool refreshHeader = true)
    {
        jar ??= browser;
        var uri = new Uri(client.BaseAddress!, path);
        Assert.Equal(client.BaseAddress!.Host, uri.Host);
        using var request = new HttpRequestMessage(method ?? (content == null ? HttpMethod.Get : HttpMethod.Post), uri);
        request.Content = content;
        if (refreshHeader && path == Api + "refresh") request.Headers.Add("X-IBCraft-Refresh", "1");
        request.Headers.TryAddWithoutValidation("Cookie", jar.GetCookieHeader(uri));
        if (origin.Length > 0) request.Headers.Add("Origin", origin);
        var response = await client.SendAsync(request);
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
            foreach (var cookie in cookies) jar.SetCookies(uri, cookie);
        return response;
    }

    private static string Location(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }

    private static string Callback(HttpResponseMessage challenge)
    {
        var uri = new Uri(Location(challenge));
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
        var path = new Uri(query["redirect_uri"].ToString()).AbsolutePath;
        Assert.Contains(path, new[] { "/signin-google", "/signin-discord" });
        return path + "?code=synthetic&state=" + Uri.EscapeDataString(query["state"].ToString());
    }

    private async Task<string> Login(string provider, CookieContainer? jar = null)
    {
        var begin = await Send(Api + provider + "?returnUrl=/profile", jar: jar);
        var external = await Send(Callback(begin), jar: jar);
        return Location(await Send(Location(external), jar: jar));
    }

    private async Task<JsonElement> Get(string path = "get-me", CookieContainer? jar = null) =>
        await (await Send(Api + path, jar: jar)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();

    private async Task<HttpResponseMessage> Start(string action = "link", string target = "Discord",
        string proof = "Google", string? csrf = null, string origin = Origin, CookieContainer? jar = null,
        string password = "", string confirm = "yes")
    {
        var token = csrf ?? (await Get("connections", jar)).GetProperty("csrf").GetString()!;
        return await Send(Api + "connections/start", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["target"] = target, ["proof"] = proof,
            ["password"] = password, ["action"] = action, ["confirm"] = confirm
        }), origin, jar);
    }

    private async Task<HttpResponseMessage> Prove() => await Send(Callback(await Start()));

    [Fact]
    public async Task OAuthLinkPreservesAccountAndRevokesOldSessions()
    {
        Assert.Equal("/profile", await Login("google"));
        var id = (await Get()).GetProperty("id").GetGuid();
        Assert.Equal("/auth/login?error=external_login_failed", await Login("discord"));
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<IbCraftDbContext>();
            var user = await db.Users.SingleAsync();
            user.Nikname = "Synthetic";
            user.UserAvatar = "/static/avatars/example.png";
            db.Questions.Add(new QuestionnairePlayerEntity { UserId = id, Status = "Pending", Age = 19 });
            await db.SaveChangesAsync();
            var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("Admin"))).Succeeded);
            Assert.True((await services.GetRequiredService<UserManager<UserEntity>>().AddToRoleAsync(user, "Admin")).Succeeded);
        }
        var old = new CookieContainer();
        foreach (Cookie cookie in browser.GetCookies(client.BaseAddress!)) old.Add(cookie);
        var target = await Prove();
        Assert.Contains("discord.com", Location(target));
        Assert.Equal("/profile/settings?connection=linked", Location(await Send(Callback(target))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "get-me", jar: old)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "refresh", new StringContent(""), jar: old)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(Api + "refresh", new StringContent(""))).StatusCode);
        Assert.Equal(id, (await Get()).GetProperty("id").GetGuid());
        Assert.EndsWith("=changed", Location(await Start()));
        foreach (var provider in new[] { "discord", "google" })
        {
            Assert.Equal("/profile", await Login(provider));
            var me = await Get();
            Assert.Equal(id, me.GetProperty("id").GetGuid());
            Assert.Equal("Admin", me.GetProperty("roles")[0].GetString());
            Assert.Equal("Synthetic", me.GetProperty("name").GetString());
            Assert.Equal("/static/avatars/example.png", me.GetProperty("avatarIco").GetString());
        }
        await using var check = app.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        Assert.Equal(remote.Email, (await data.Users.SingleAsync()).Email);
        Assert.Equal(id, (await data.Questions.SingleAsync()).UserId);
        Assert.Equal(2, await data.UserLogins.CountAsync());
    }

    [Fact]
    public async Task ConnectionRejectsCsrfUnknownProviderAndLastMethod()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "connections")).StatusCode);
        await Login("google");
        var list = await Get("connections");
        Assert.DoesNotContain(remote.Google, list.GetRawText());
        Assert.DoesNotContain(remote.Email, list.GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, (await Start(csrf: "invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Start(origin: "")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Start(origin: "https://other.example.test")).StatusCode);
        Assert.EndsWith("=unavailable", Location(await Start(target: "Telegram")));
        Assert.EndsWith("=unavailable", Location(await Start(target: "other")));
        Assert.EndsWith("=no_backup", Location(await Start("unlink", "Google", "Discord")));
        Assert.EndsWith("=no_backup", Location(await Start("unlink", "Google", "Password")));
        Assert.EndsWith("=unavailable", Location(await Start("unlink", "Google", "Google")));
        Assert.EndsWith("=unavailable", Location(await Start("unlink", "Google", "Discord", confirm: "")));
        Assert.Equal("/profile", await Login("google"));
    }

    [Fact]
    public async Task OAuthLinkRejectsWrongProofTamperedStateAndExpiredCallback()
    {
        await Login("google");
        var wrong = Callback(await Start());
        remote.Google = "other";
        Assert.EndsWith("=proof", Location(await Send(wrong)));
        remote.Google = "g-example";
        var forged = Callback(await Start());
        Assert.Contains("error=", Location(await Send(forged.Replace("state=", "state=broken"))));
        Assert.Contains("error=", Location(await Send(forged.Replace("signin-google", "signin-discord"))));
        var expired = Callback(await Prove());
        clock.Offset = TimeSpan.FromMinutes(6);
        Assert.EndsWith("=expired", Location(await Send(expired)));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IbCraftDbContext>().UserLogins.CountAsync());
    }

    [Fact]
    public async Task OAuthLinkRejectsChangedSessionAndReplayEvenWithOriginalCookies()
    {
        await Login("google");
        var proof = Callback(await Start());
        var replay = new CookieContainer();
        foreach (Cookie cookie in browser.GetCookies(new Uri(Origin + proof))) replay.Add(cookie);
        Assert.Contains("discord.com", Location(await Send(proof)));
        Assert.EndsWith("=expired", Location(await Send(proof, jar: replay)));
        var target = Callback(await Prove());
        await Login("google");
        Assert.EndsWith("=expired", Location(await Send(target)));
        var changed = Callback(await Prove());
        remote.Email = "other@example.test";
        remote.Google = "someone";
        await Login("google");
        Assert.EndsWith("=expired", Location(await Send(changed)));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IbCraftDbContext>().UserLogins
            .AnyAsync(l => l.LoginProvider == "Discord"));
    }

    [Fact]
    public async Task OAuthLinkDoesNotMoveExistingIdentity()
    {
        await Login("discord");
        var original = (await Get()).GetProperty("id").GetGuid();
        remote.Email = "second@example.test";
        await Login("google");
        var current = (await Get()).GetProperty("id").GetGuid();
        Assert.NotEqual(original, current);
        Assert.EndsWith("=conflict", Location(await Send(Callback(await Prove()))));
        Assert.Equal(current, (await Get()).GetProperty("id").GetGuid());
        await Login("discord");
        Assert.Equal(original, (await Get()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ConcurrentUnlinkRetainsOneRealMethod()
    {
        await Login("google");
        Assert.EndsWith("=linked", Location(await Send(Callback(await Prove()))));
        var other = new CookieContainer();
        await Login("discord", other);
        var a = Callback(await Start("unlink", "Google", "Discord"));
        var b = Callback(await Start("unlink", "Discord", "Google", jar: other));
        var responses = await Task.WhenAll(Send(a), Send(b, jar: other));
        Assert.Single(responses, x => x.Headers.Location?.ToString().EndsWith("=unlinked") == true);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var remaining = await db.UserLogins.SingleAsync();
        Assert.Equal("/profile", await Login(remaining.LoginProvider.ToLowerInvariant()));
        Assert.Equal(remaining.UserId, (await Get()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task StaffPasswordCanConfirmUnlinkWithoutExposingThePassword()
    {
        await Login("google");
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var users = services.GetRequiredService<UserManager<UserEntity>>();
            var user = await users.Users.SingleAsync();
            Assert.True((await users.AddPasswordAsync(user, password)).Succeeded);
            Assert.True((await services.GetRequiredService<RoleManager<IdentityRole<Guid>>>()
                .CreateAsync(new IdentityRole<Guid>("Moderator"))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "Moderator")).Succeeded);
        }
        await Login("google");
        Assert.True((await Get("connections")).GetProperty("canSignInWithPassword").GetBoolean());
        Assert.EndsWith("=proof", Location(await Start("unlink", "Google", "Password", password: "wrong")));
        Assert.EndsWith("=unlinked", Location(await Start("unlink", "Google", "Password", password: password)));
        Assert.Equal("Moderator", (await Get()).GetProperty("roles")[0].GetString());
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("Pending")]
    [InlineData("Reject")]
    [InlineData("Approved")]
    public async Task NicknameLockAppliesAtWriteTime(string status)
    {
        await Login("google");
        var me = await Get();
        Assert.True(me.GetProperty("canEditNickname").GetBoolean());
        var id = me.GetProperty("id").GetGuid();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        if (status != "Missing")
        {
            db.Questions.Add(new QuestionnairePlayerEntity { UserId = id, Status = status, Age = 19 });
            await db.SaveChangesAsync();
        }
        var update = await Send(Api + "nikname-update", JsonContent.Create(new { newNikname = "NewPlayer" }),
            method: HttpMethod.Put);
        var allowed = status != "Approved";
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(allowed, (await Get()).GetProperty("canEditNickname").GetBoolean());
        Assert.Equal(allowed ? "NewPlayer" : null, (await db.Users.SingleAsync()).Nikname);
    }

    [Fact]
    public async Task TelegramRequiresOriginCsrfFreshSignatureAndRejectsReplay()
    {
        const string path = Api + "telegram/callback";
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        async Task<HttpResponseMessage> Submit(long date, bool tamper = false, string origin = Origin, bool csrf = true)
        {
            var token = app.Configuration["Authentication:Telegram:BotToken"]!;
            var bytes = System.Text.Encoding.UTF8;
            var key = System.Security.Cryptography.SHA256.HashData(bytes.GetBytes(token));
            var signature = System.Security.Cryptography.HMACSHA256.HashData(key, bytes.GetBytes($"auth_date={date}\nid=123"));
            return await Send(path, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["id"] = tamper ? "456" : "123", ["auth_date"] = date.ToString(),
                ["hash"] = Convert.ToHexString(signature), ["returnUrl"] = "/profile",
                ["__RequestVerificationToken"] = csrf ? (await Get("telegram/challenge")).GetProperty("csrf").GetString()! : ""
            }), origin);
        }
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Submit(now, origin: "")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Submit(now, csrf: false)).StatusCode);
        Assert.Contains("error=", Location(await Submit(now - 600)));
        Assert.Contains("error=", Location(await Submit(now, tamper: true)));
        Assert.Equal("/profile", Location(await Submit(now)));
        Assert.Contains("error=", Location(await Submit(now)));
        Assert.Equal("/profile", Location(await Submit(now + 1)));
    }

    [Fact]
    public async Task OAuthLinkRejectsLockoutBetweenStages()
    {
        await Login("google");
        var callback = Callback(await Prove());
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var user = await db.Users.SingleAsync();
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        await db.SaveChangesAsync();
        Assert.EndsWith("=expired", Location(await Send(callback)));
        Assert.Single(await db.UserLogins.ToListAsync());
    }

    private CookieContainer CopyRefresh()
    {
        var jar = new CookieContainer();
        var credential = browser.GetCookies(client.BaseAddress!)["REFRESH_TOKEN"];
        Assert.NotNull(credential);
        Assert.True(credential.HttpOnly);
        Assert.True(credential.Secure);
        jar.Add(client.BaseAddress!, new Cookie("REFRESH_TOKEN", credential.Value));
        return jar;
    }

    private Task<HttpResponseMessage> Refresh(CookieContainer? jar = null) =>
        Send(Api + "refresh", new StringContent(""), jar: jar);

    [Fact]
    public async Task SessionExpiresAtOriginalSevenDayDeadlineEvenAfterRotation()
    {
        await Login("google");
        var start = DateTime.UtcNow;
        var original = browser.GetCookies(client.BaseAddress!);
        var deadline = original["REFRESH_TOKEN"]!.Expires.ToUniversalTime();
        Assert.InRange((deadline - start).TotalSeconds, 604790, 604801);
        Assert.InRange((original["ACCESS_TOKEN"]!.Expires.ToUniversalTime() - start).TotalSeconds, 1790, 1801);
        var old = CopyRefresh();
        var session = CopyRefresh();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "get-me", jar: session)).StatusCode);
        foreach (var elapsed in new[] { TimeSpan.FromDays(1), TimeSpan.FromDays(6), TimeSpan.FromDays(7).Subtract(TimeSpan.FromMinutes(2)) })
        {
            clock.Offset = elapsed;
            var previous = session.GetCookies(client.BaseAddress!)["REFRESH_TOKEN"]!.Value;
            Assert.Equal(HttpStatusCode.OK, (await Refresh(session)).StatusCode);
            var next = session.GetCookies(client.BaseAddress!);
            Assert.NotEqual(previous, next["REFRESH_TOKEN"]!.Value);
            Assert.Equal(deadline, next["REFRESH_TOKEN"]!.Expires.ToUniversalTime());
            Assert.True(next["ACCESS_TOKEN"]!.Expires.ToUniversalTime() <= deadline);
            Assert.Equal(HttpStatusCode.OK, (await Send(Api + "get-me", jar: session)).StatusCode);
            next["ACCESS_TOKEN"]!.Expired = true;
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(old)).StatusCode);
        clock.Offset = TimeSpan.FromDays(7).Add(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(session)).StatusCode);
    }

    [Fact]
    public async Task SessionRejectsExpiredJwtAndRefreshesConnectionsForNativePost()
    {
        await Login("google");
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var user = await db.Users.SingleAsync();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthProvider>();
        var jar = CopyRefresh();
        clock.Offset = TimeSpan.FromMinutes(-31);
        var (expired, _) = auth.GenerateToken(user);
        clock.Offset = TimeSpan.Zero;
        jar.Add(client.BaseAddress!, new Cookie("ACCESS_TOKEN", expired));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "connections", jar: jar)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(jar)).StatusCode);
        var settings = await Get("connections", jar);
        Assert.Equal(user.Id, settings.GetProperty("accountId").GetGuid());
        Assert.False(settings.GetProperty("renewBeforeAction").GetBoolean());
        clock.Offset = TimeSpan.FromMinutes(26);
        Assert.True((await Get("connections", jar)).GetProperty("renewBeforeAction").GetBoolean());
        clock.Offset = TimeSpan.Zero;
        Assert.Equal(HttpStatusCode.OK, (await Refresh(jar)).StatusCode);
        var proof = Callback(await Start(jar: jar));
        var target = Callback(await Send(proof, jar: jar));
        Assert.EndsWith("=linked", Location(await Send(target, jar: jar)));
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Moderator")]
    [InlineData("User")]
    public async Task SessionPasswordSignInAndStaffRefreshRespectCurrentRoles(string role)
    {
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var user = UserEntityFactory.Create("SessionUser", "session@example.test");
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        var login = await Send("/api/admin/login", JsonContent.Create(new { user.Email, password }));
        if (role == "User")
        {
            Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
            Assert.Null(browser.GetCookies(client.BaseAddress!)["REFRESH_TOKEN"]);
            login = await Send(Api + "login", JsonContent.Create(new { user.Nikname, password }));
        }
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var jar = CopyRefresh();
        clock.Offset = TimeSpan.FromDays(2);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(jar)).StatusCode);
        Assert.Equal(user.Id, (await Get(jar: jar)).GetProperty("id").GetGuid());
        if (role != "User")
        {
            Assert.Equal(HttpStatusCode.OK, (await Send("/api/admin/me", jar: jar)).StatusCode);
            await using var fresh = app.Services.CreateAsyncScope();
            var manager = fresh.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
            Assert.True((await manager.RemoveFromRoleAsync((await manager.Users.SingleAsync()), role)).Succeeded);
            Assert.Equal(HttpStatusCode.OK, (await Refresh(jar)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/admin/me", jar: jar)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await Send(Api + "logout", new StringContent(""), jar: jar)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(jar)).StatusCode);
    }

    [Fact]
    public async Task SessionAllowsOneRotationAndNeverClearsWinningCookies()
    {
        await Login("discord");
        var jars = new[] { CopyRefresh(), CopyRefresh() };
        var responses = await Task.WhenAll(jars.Select(Refresh));
        Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.OK));
        var loser = Assert.Single(responses.Where(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.False(loser.Headers.Contains("Set-Cookie"));
        var winner = jars[Array.FindIndex(responses, r => r.IsSuccessStatusCode)];
        Assert.Equal(HttpStatusCode.OK, (await Send(Api + "get-me", jar: winner)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(winner)).StatusCode);
    }

    [Fact]
    public async Task SessionRejectsUntrustedRefreshAndLockout()
    {
        var anonymous = await Send(Api + "get-me");
        Assert.Equal("none", anonymous.Headers.GetValues("X-IBCraft-Refresh").Single());
        await Login("google");
        var jar = CopyRefresh();
        foreach (var origin in new[] { "", "https://wrong.example.test" })
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(Api + "refresh", new StringContent(""), origin, jar)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(Api + "refresh", new StringContent(""), jar: jar, refreshHeader: false)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(jar)).StatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var user = await db.Users.SingleAsync();
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(2);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(jar)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(Api + "get-me", jar: jar)).StatusCode);
    }

    [Fact]
    public void SessionLifetimeHasExplicitMinutesAndBoundedLegacyFallback()
    {
        Assert.Equal(30, new AuthOption().AccessLifetimeMinutes);
        Assert.Equal(12, new AuthOption { ExpiresHours = 12 }.AccessLifetimeMinutes);
        Assert.Equal(30, new AuthOption { ExpiresHours = 12, AccessTokenMinutes = 30 }.AccessLifetimeMinutes);
        Assert.Equal(60, new AuthOption { AccessTokenMinutes = 9999 }.AccessLifetimeMinutes);
    }
}
