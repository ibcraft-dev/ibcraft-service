
using Microsoft.AspNetCore.Antiforgery;
using Ibcraft.DataAccess;
using Microsoft.EntityFrameworkCore;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Entity;
using Ibcraft.Application.Interfaces.Repositories;
using Ibcraft.Core.Requests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ibcraft.API.Endpoints;

public static class AuthUserEndpoints
{
    public static IEndpointRouteBuilder MapAuthUserEndpoints(this IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup("/auth/");

        group.MapPost("register", Register);
        group.MapPost("login", Login);
        group.MapPost("logout", Logout);
        group.MapGet("get-me", GetMe).RequireAuthorization();
        group.MapGet("connections", ProfileConnections.List).RequireAuthorization();
        group.MapPost("connections/start", ProfileConnections.Start).RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(8192));
        group.MapPut("nikname-update", UpdateNikname).RequireAuthorization();
        group.MapPut("update-avatar", UpdateAvatar).RequireAuthorization("CustomAvatar").DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(AvatarFile.MaxBytes + 65536));
        group.MapPost("refresh", ResetRefreshToken);
        group.MapDelete("delete-user", DeleteUser).RequireAuthorization();
        group.MapGet("/google", authAccountGoogle);
        group.MapGet("/google/callback", callbackGoogle).WithName("GoogleLoginCallback");
        group.MapGet("/discord", authAccountDiscord);
        group.MapGet("/discord/callback", callbackDiscord).WithName("DiscordLoginCallback");
        group.MapGet("/telegram/challenge", (HttpContext http, IAntiforgery csrf) =>
            Results.Ok(new { csrf = csrf.GetAndStoreTokens(http).RequestToken }));
        group.MapPost("/telegram/callback", callbackTelegram).WithName("TelegramLoginCallback")
            .WithMetadata(new RequestSizeLimitAttribute(8192));

        return builder;
    }

    private static async Task<IResult> authAccountGoogle(
        [FromQuery] string returnUrl,
        IConfiguration config,
        [FromServices] IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync("Google") is null)
        {
            return Results.Redirect("/auth/login?error=google_not_configured");
        }

        
        var props = new AuthenticationProperties
        {
            RedirectUri = $"/api/auth/google/callback?returnUrl={Uri.EscapeDataString(LoginDestination.Resolve(returnUrl, config))}"
        };

        props.Items["ib:provider"] = "Google";
        return Results.Challenge(props, new[] { "Google" });
    }

    private static async Task<IResult> callbackGoogle( 
        [FromQuery] string returnUrl,
        HttpContext context,
        IAccountService accountService,
        IConfiguration configuration)
    {
        var result = await context.AuthenticateAsync("External");
        await context.SignOutAsync("External");

        if (!result.Succeeded || result.Principal == null || result.Properties?.GetString("ib:provider") != "Google")
        {
           return Results.Redirect("/auth/login?error=external_login_failed");
        }

        await accountService.LoginWithGoogleAsync(result.Principal);
        return Results.Redirect(LoginDestination.Resolve(returnUrl, configuration));
    }

    private static async Task<IResult> authAccountDiscord(
        [FromQuery] string returnUrl,
        IConfiguration config,
        [FromServices] IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync("Discord") is null)
        {
            return Results.Redirect("/auth/login?error=discord_not_configured");
        }

        var props = new AuthenticationProperties
        {
            RedirectUri = $"/api/auth/discord/callback?returnUrl={Uri.EscapeDataString(LoginDestination.Resolve(returnUrl, config))}"
        };

        props.Items["ib:provider"] = "Discord";
        return Results.Challenge(props, new[] { "Discord" });
    }

    private static async Task<IResult> callbackDiscord(
        [FromQuery] string returnUrl,
        HttpContext context,
        IAccountService accountService,
        IConfiguration configuration)
    {
        var result = await context.AuthenticateAsync("External");
        await context.SignOutAsync("External");

        if (!result.Succeeded || result.Principal == null || result.Properties?.GetString("ib:provider") != "Discord")
        {
            return Results.Redirect("/auth/login?error=external_login_failed");
        }

        var providerKey = result.Principal.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(providerKey))
        {
            return Results.Redirect("/auth/login?error=external_login_failed");
        }

        var email = bool.TryParse(result.Principal.FindFirstValue("urn:discord:verified"), out var verified) && verified
            ? result.Principal.FindFirstValue(ClaimTypes.Email)
            : null;
        var username = result.Principal.FindFirstValue(ClaimTypes.Name);
        var avatarHash = result.Principal.FindFirstValue("urn:discord:avatar");
        var avatarUrl = string.IsNullOrWhiteSpace(avatarHash)
            ? null
            : $"https://cdn.discordapp.com/avatars/{providerKey}/{avatarHash}.png";

        await accountService.LoginWithExternalAsync("Discord", providerKey, email, username, avatarUrl);
        return Results.Redirect(LoginDestination.Resolve(returnUrl, configuration));
    }

    private static async Task<IResult> callbackTelegram(
        IAntiforgery csrf,
        HttpContext context,
        IAccountService accountService,
        IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(context.Request.Headers.Origin) || !context.Request.HasFormContentType ||
            !await csrf.IsRequestValidAsync(context)) return Results.Forbid();

        var botToken = configuration["Authentication:Telegram:BotToken"];

        if (string.IsNullOrWhiteSpace(botToken))
        {
            return Results.Redirect("/auth/login?error=telegram_not_configured");
        }

        var form = await context.Request.ReadFormAsync();
        var returnUrl = form["returnUrl"].ToString();
        var authData = form.Where(x => x.Key is not ("returnUrl" or "__RequestVerificationToken"))
            .ToDictionary(x => x.Key, x => x.Value.ToString(), StringComparer.Ordinal);

        if (!IsValidTelegramAuthData(authData, botToken, configuration))
        {
            return Results.Redirect("/auth/login?error=telegram_auth_failed");
        }

        var providerKey = authData["id"];
        var username = authData.GetValueOrDefault("username");
        var firstName = authData.GetValueOrDefault("first_name");
        var lastName = authData.GetValueOrDefault("last_name");
        var displayName = string.Join(" ", new[] { firstName, lastName }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var avatarUrl = authData.GetValueOrDefault("photo_url");
        var email = $"telegram_{providerKey}@external.ibcraft.local";

        await accountService.LoginWithExternalAsync(
            "Telegram",
            providerKey,
            email,
            string.IsNullOrWhiteSpace(username) ? displayName : username,
            avatarUrl,
            long.Parse(authData["auth_date"], System.Globalization.CultureInfo.InvariantCulture));

        return Results.Redirect(LoginDestination.Resolve(returnUrl, configuration));
    }

    private static bool IsValidTelegramAuthData(
        IReadOnlyDictionary<string, string> authData,
        string botToken,
        IConfiguration configuration)
    {
        if (!authData.TryGetValue("hash", out var receivedHash) ||
            string.IsNullOrWhiteSpace(receivedHash) ||
            !authData.TryGetValue("id", out var id) ||
            id.Length is < 1 or > 20 || !id.All(char.IsAsciiDigit) ||
            authData.Any(x => !x.Key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
                x.Value.Contains('\n') || x.Value.Contains('\r')) ||
            !authData.TryGetValue("auth_date", out var authDateValue) ||
            !authDateValue.All(char.IsAsciiDigit) || !long.TryParse(authDateValue, out var authDateUnix))
        {
            return false;
        }

        var maxAgeMinutes = Math.Clamp(configuration.GetValue("Authentication:Telegram:MaxAuthAgeMinutes", 5), 1, 5);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (authDateUnix > now + 60 || authDateUnix < now - maxAgeMinutes * 60L)
        {
            return false;
        }

        var dataCheckString = string.Join(
            "\n",
            authData
                .Where(x => x.Key != "hash")
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => $"{x.Key}={x.Value}"));

        var secretKey = SHA256.HashData(Encoding.UTF8.GetBytes(botToken));
        using var hmac = new HMACSHA256(secretKey);
        var computedHash = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computedHash),
            Encoding.UTF8.GetBytes(receivedHash.ToLowerInvariant()));
    }

        private static IResult DeleteUser() => Results.StatusCode(StatusCodes.Status501NotImplemented);


        internal static async Task<IResult> Logout(HttpContext context, IUserRepository repository, UserManager<UserEntity> users)
        {
            DeleteAuthCookies(context);
            var token = context.Request.Cookies["REFRESH_TOKEN"];
            // Revoke the session even if one cookie has expired.
            var user = context.User.Identity?.IsAuthenticated == true ? await users.GetUserAsync(context.User) : null;
            if (user is null && !string.IsNullOrEmpty(token))
                user = await repository.GetUserByRefreshTokenAsync(token);
            if (user is not null)
            {
                user.RefreshToken = string.Empty;
                user.TokenExpiration = null;
                if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) return Results.Conflict();
            }
            return Results.Ok();
        }

        private static void DeleteAuthCookies(HttpContext context)
        {
            var isHttps = context.Request.IsHttps;
            var sameSite = isHttps ? SameSiteMode.None : SameSiteMode.Lax;

            foreach (var cookieName in new[] { "ACCESS_TOKEN", "REFRESH_TOKEN" })
            {
                foreach (var path in new[] { "/", "/api/auth", "/api/admin" })
                {
                    context.Response.Cookies.Delete(cookieName, new CookieOptions
                    {
                        Path = path,
                        Secure = isHttps,
                        SameSite = sameSite
                    });
                }
            }
        }

        private static async Task<IResult> GetMe(
            HttpContext context, IbCraftDbContext db,
            [FromServices] UserManager<UserEntity> userManager)
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                return Results.Unauthorized();
            }

            var user = await userManager.FindByIdAsync(userId);

            if (user is null)
            {
                return Results.NotFound();
            }

            var roles = await userManager.GetRolesAsync(user);
            var isBanned = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow;
            var game = await db.MinecraftPlayers.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user.Id);
            var gameBanned = game?.IsBanned(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) == true;

            return Results.Ok(new
            {
                id = user.Id,
                name = user.Nikname,
                minecraftUsername = user.Nikname,
                avatarIco = user.UserAvatar,
                roles,
                isBanned = isBanned || gameBanned,
                gameBan = gameBanned ? new { reason = game!.BanReason, expiresAtUnixMs = game.BanExpiresAtUnixMs } : null,
                minecraftWhitelisted = game?.Whitelisted,
                createdAt = user.Created_at == default ? (DateTime?)null : DateTime.SpecifyKind(user.Created_at, DateTimeKind.Utc),
                canEditNickname = !await db.Questions.AnyAsync(q => q.UserId == user.Id && q.Status == "Approved"),
                requiresNickname = string.IsNullOrWhiteSpace(user.Nikname)
            });
        }

        private static async Task<IResult> UpdateNikname(
            [FromBody] UpdateNiknameRequest request,
            HttpContext context,
            [FromServices] IUserRepository userRepository, IbCraftDbContext db)
        {
            var userId = GetCurrentUserId(context);

            if (userId is null)
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.NewNikname))
            {
                return Results.BadRequest("Nikname cannot be empty.");
            }

            var nextNikname = request.NewNikname.Trim();

            if (nextNikname.Length > UserEntityFactory.MAX_NIKNAME_LENGTH)
            {
                return Results.BadRequest($"Nikname cannot be longer than {UserEntityFactory.MAX_NIKNAME_LENGTH} characters.");
            }

            if (!Regex.IsMatch(nextNikname, "^[A-Za-z0-9_]{3,16}$"))
            {
                return Results.BadRequest("Minecraft nickname can contain only latin letters, digits and underscore, from 3 to 16 characters.");
            }

            var normalized = nextNikname.ToLowerInvariant();
            if (await db.MinecraftPlayers.AnyAsync(p => p.UserId == userId.Value && p.Name != nextNikname))
                return Results.Conflict("Связанный игровой UUID нельзя переименовать через профиль.");
            if (await db.MinecraftPlayers.AnyAsync(p => p.Name.ToLower() == normalized && p.UserId != userId.Value))
                return Results.Conflict("Игровой ник зарезервирован. Обратитесь к администратору для подтверждения владения.");
            if (await db.Users.AnyAsync(x => x.Id != userId.Value && x.Nikname != null && x.Nikname.ToLower() == normalized))
                return Results.Conflict("Nikname is already taken.");
            var existingUser = await userRepository.GetByNikname(nextNikname);
            if (existingUser is not null && existingUser.Id != userId.Value)
            {
                return Results.Conflict("Nikname is already taken.");
            }

            if (!await userRepository.UpdateNikname(userId.Value, nextNikname))
                return Results.Forbid();

            return Results.Ok();
        }

        private static async Task<IResult> UpdateAvatar(
            IFormFile file,
            HttpContext context,
            [FromServices] IUserRepository userRepository,
            [FromServices] IWebHostEnvironment environment)
        {
            var userId = GetCurrentUserId(context);

            if (userId is null)
            {
                return Results.Unauthorized();
            }

            if (file.Length is <= 0 or > AvatarFile.MaxBytes)
                return Results.BadRequest("Размер файла должен быть от 1 байта до 5 МБ.");

            await using var input = file.OpenReadStream();
            var header = new byte[12];
            if (await input.ReadAtLeastAsync(header, header.Length, false, context.RequestAborted) != header.Length ||
                !AvatarFile.TryGetExtension(header, file.ContentType, out var extension))
                return Results.BadRequest("Ожидается JPEG, PNG, GIF или WebP.");

            var avatarsPath = Path.Combine(environment.ContentRootPath, "static", "avatars");
            Directory.CreateDirectory(avatarsPath);

            var fileName = $"{userId.Value:N}-{Guid.NewGuid():N}{extension}";
            var filePath = Path.Combine(avatarsPath, fileName);

            var avatarUrl = $"/static/avatars/{fileName}";
            var temporary = filePath + ".partial";
            var saved = false;
            try
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await output.WriteAsync(header, context.RequestAborted);
                    await input.CopyToAsync(output, context.RequestAborted);
                }
                File.Move(temporary, filePath);
                saved = await userRepository.UpdateAvatarUrl(userId.Value, avatarUrl);
                return saved ? Results.Ok(new { avatarIco = avatarUrl }) : Results.Unauthorized();
            }
            finally
            {
                File.Delete(temporary);
                if (!saved) File.Delete(filePath);
            }
        }

        private static Guid? GetCurrentUserId(HttpContext context)
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

            return Guid.TryParse(userId, out var parsedUserId) ? parsedUserId : null;
        }


        private static async Task<IResult> Login([FromBody] LoginRequest request, IAccountService accountService)
        {
            if (string.IsNullOrWhiteSpace(request.Nikname) || string.IsNullOrWhiteSpace(request.Password))
                return Results.Unauthorized();
            await accountService.LoginAsync(request);
            return Results.Ok();
        }

        private static async Task<IResult> Register([FromBody] RegisterRequest request, IAccountService accountService, IbCraftDbContext db)
        {
            if (RconCheck.ValidName(request.Nikname))
            {
                var name = request.Nikname.ToLowerInvariant();
                if (await db.MinecraftPlayers.AnyAsync(p => p.Name.ToLower() == name) ||
                    await db.Users.AnyAsync(u => u.Nikname != null && u.Nikname.ToLower() == name))
                    return Results.Conflict(new { message = "Игровой ник уже занят или зарезервирован. Обратитесь к администратору." });
            }
            await accountService.RegisterAsync(request);
            return Results.Ok();
        }

        private static async Task<IResult> ResetRefreshToken(HttpContext context, IAccountService accountService)
        {
            var refreshToken = context.Request.Cookies["REFRESH_TOKEN"];
            if (string.IsNullOrWhiteSpace(refreshToken)) return Results.Unauthorized();
            // UseApiSafety checks the Origin allowlist. Never accept a cross-site form.
            if (string.IsNullOrWhiteSpace(context.Request.Headers.Origin) ||
                context.Request.Headers["X-IBCraft-Refresh"] != "1") return Results.Forbid();
            await accountService.RefreshTokenAsync(refreshToken);
            return Results.Ok();
        }

        public sealed record UpdateNiknameRequest(string NewNikname);

}
