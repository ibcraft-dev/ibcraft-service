using System.Security.Claims;
using System.Text.RegularExpressions;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ibcraft.API.Endpoints;

public static class AdminEndpoints
{
    public const string AdminRole = "Admin";
    public const string ModeratorRole = "Moderator";
    private const string AccessTokenCookieName = "ACCESS_TOKEN";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup("/admin/");
        var publicGroup = builder.MapGroup("/site/");

        group.MapPost("login", Login);
        group.MapPost("logout", Logout);
        group.MapGet("me", Me).RequireAuthorization("AdminOnly");
        group.MapGet("users", Users).RequireAuthorization("AdminOnly");
        group.MapPut("users/{id:guid}", UpdateUser).RequireAuthorization("AdminOnly");
        group.MapPatch("users/{id:guid}/password", UpdateUserPassword).RequireAuthorization("AdminOnly");
        group.MapPatch("users/{id:guid}/ban", ToggleUserBan).RequireAuthorization("AdminOnly");
        group.MapDelete("users/{id:guid}", DeleteUser).RequireAuthorization("AdminOnly");
        group.MapGet("notifications", GetNotifications).RequireAuthorization("AdminOnly");
        group.MapGet("notifications/unread-count", GetUnreadNotificationCount).RequireAuthorization("AdminOnly");
        group.MapPatch("notifications/{id:guid}/read", MarkNotificationRead).RequireAuthorization("AdminOnly");
        group.MapPost("notifications/read-all", MarkAllNotificationsRead).RequireAuthorization("AdminOnly");
        group.MapGet("stats", GetStats).RequireAuthorization("AdminOnly");
        group.MapGet("settings/social", GetSocialSettings).RequireAuthorization("AdminOnly");
        group.MapPut("settings/social", UpdateSocialSettings).RequireAuthorization("AdminOnly");
        publicGroup.MapGet("settings", GetPublicSiteSettings);

        return builder;
    }

    private static async Task<IResult> Login(
        [FromBody] AdminLoginRequest request,
        [FromServices] UserManager<UserEntity> userManager,
        [FromServices] IAuthProvider authProvider)
    {
        var user = await userManager.FindByEmailAsync(request.Email);

        if (user is null || !await userManager.CheckPasswordAsync(user, request.Password))
        {
            return Results.Unauthorized();
        }

        if (!await userManager.IsInRoleAsync(user, AdminRole) &&
            !await userManager.IsInRoleAsync(user, ModeratorRole))
        {
            return Results.Forbid();
        }

        var roles = await userManager.GetRolesAsync(user);
        var (jwtToken, expiresAtUtc) = authProvider.GenerateToken(user, roles);
        authProvider.WriteAuthTokenAsHttpOnlyCookie(AccessTokenCookieName, jwtToken, expiresAtUtc);

        return Results.Ok(new
        {
            id = user.Id,
            email = user.Email,
            name = user.Nikname ?? user.UserName ?? user.Email,
            roles
        });
    }

    private static async Task<IResult> Me(
        HttpContext context,
        [FromServices] UserManager<UserEntity> userManager)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Results.NotFound();
        }

        var roles = await userManager.GetRolesAsync(user);

        return Results.Ok(new
        {
            id = user.Id,
            email = user.Email,
            name = user.Nikname ?? user.UserName ?? user.Email,
            roles
        });
    }

    private static IResult Logout(HttpContext context)
    {
        DeleteAuthCookies(context);
        return Results.Ok();
    }

    private static void DeleteAuthCookies(HttpContext context)
    {
        var isHttps = context.Request.IsHttps;
        var options = new CookieOptions
        {
            Secure = isHttps,
            SameSite = isHttps ? SameSiteMode.None : SameSiteMode.Lax
        };

        foreach (var cookieName in new[] { AccessTokenCookieName, "REFRESH_TOKEN" })
        {
            foreach (var path in new[] { "/", "/api/auth", "/api/admin" })
            {
                context.Response.Cookies.Delete(cookieName, new CookieOptions
                {
                    Path = path,
                    Secure = options.Secure,
                    SameSite = options.SameSite
                });
            }
        }
    }

    private static async Task<IResult> Users(
        [FromQuery] string? search,
        [FromServices] UserManager<UserEntity> userManager)
    {
        var query = userManager.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalizedSearch = search.Trim().ToLower();
            query = query.Where(user =>
                (user.Nikname != null && user.Nikname.ToLower().Contains(normalizedSearch)) ||
                (user.Email != null && user.Email.ToLower().Contains(normalizedSearch)));
        }

        var users = await query
            .OrderBy(user => user.Nikname ?? user.UserName ?? user.Email)
            .Take(80)
            .ToListAsync();

        var response = new List<object>(users.Count);

        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);
            response.Add(ToAdminUserResponse(user, roles));
        }

        return Results.Ok(response);
    }

    private static async Task<IResult> UpdateUser(
        Guid id,
        [FromBody] AdminUpdateUserRequest request,
        [FromServices] UserManager<UserEntity> userManager,
        [FromServices] RoleManager<IdentityRole<Guid>> roleManager)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return Results.NotFound();
        }

        var nickname = request.Nickname?.Trim();
        if (string.IsNullOrWhiteSpace(nickname) || nickname.Length > UserEntityFactory.MAX_NIKNAME_LENGTH)
        {
            return Results.BadRequest(new { message = "Nickname must be between 1 and 60 characters." });
        }

        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            return Results.BadRequest(new { message = "Email is required." });
        }

        user.Nikname = nickname;

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            var setEmailResult = await userManager.SetEmailAsync(user, email);
            if (!setEmailResult.Succeeded)
            {
                return Results.BadRequest(new { errors = setEmailResult.Errors.Select(error => error.Description) });
            }

            var setUserNameResult = await userManager.SetUserNameAsync(user, email);
            if (!setUserNameResult.Succeeded)
            {
                return Results.BadRequest(new { errors = setUserNameResult.Errors.Select(error => error.Description) });
            }
        }

        user.EmailConfirmed = request.EmailConfirmed;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Results.BadRequest(new { errors = updateResult.Errors.Select(error => error.Description) });
        }

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var role = request.Role.Trim();

            if (!await roleManager.RoleExistsAsync(role))
            {
                var createRoleResult = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
                if (!createRoleResult.Succeeded)
                {
                    return Results.BadRequest(new { errors = createRoleResult.Errors.Select(error => error.Description) });
                }
            }

            var currentRoles = await userManager.GetRolesAsync(user);
            var removeRolesResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
            if (!removeRolesResult.Succeeded)
            {
                return Results.BadRequest(new { errors = removeRolesResult.Errors.Select(error => error.Description) });
            }

            var addRoleResult = await userManager.AddToRoleAsync(user, role);
            if (!addRoleResult.Succeeded)
            {
                return Results.BadRequest(new { errors = addRoleResult.Errors.Select(error => error.Description) });
            }
        }

        var roles = await userManager.GetRolesAsync(user);
        return Results.Ok(ToAdminUserResponse(user, roles));
    }

    private static async Task<IResult> UpdateUserPassword(
        Guid id,
        [FromBody] AdminUpdatePasswordRequest request,
        [FromServices] UserManager<UserEntity> userManager)
    {
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password != request.ConfirmPassword)
        {
            return Results.BadRequest(new { message = "Passwords must match." });
        }

        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return Results.NotFound();
        }

        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await userManager.ResetPasswordAsync(user, resetToken, request.Password);

        if (!resetResult.Succeeded)
        {
            return Results.BadRequest(new { errors = resetResult.Errors.Select(error => error.Description) });
        }

        return Results.Ok();
    }

    private static async Task<IResult> ToggleUserBan(
        Guid id,
        [FromBody] AdminBanUserRequest request,
        [FromServices] UserManager<UserEntity> userManager)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return Results.NotFound();
        }

        if (await userManager.IsInRoleAsync(user, AdminRole))
        {
            return Results.BadRequest(new { message = "Admin users cannot be banned." });
        }

        user.LockoutEnabled = true;
        user.LockoutEnd = request.IsBanned ? DateTimeOffset.MaxValue : null;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Results.BadRequest(new { errors = updateResult.Errors.Select(error => error.Description) });
        }

        var roles = await userManager.GetRolesAsync(user);
        return Results.Ok(ToAdminUserResponse(user, roles));
    }

    private static async Task<IResult> DeleteUser(
        Guid id,
        [FromServices] UserManager<UserEntity> userManager)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return Results.NotFound();
        }

        if (await userManager.IsInRoleAsync(user, AdminRole))
        {
            return Results.BadRequest(new { message = "Admin users cannot be deleted." });
        }

        var deleteResult = await userManager.DeleteAsync(user);
        if (!deleteResult.Succeeded)
        {
            return Results.BadRequest(new { errors = deleteResult.Errors.Select(error => error.Description) });
        }

        return Results.Ok();
    }

    private static async Task<IResult> GetNotifications(
        [FromQuery] int? limit,
        [FromServices] IbCraftDbContext db)
    {
        var take = Math.Clamp(limit ?? 80, 1, 200);
        var notifications = await db.AdminNotifications
            .AsNoTracking()
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .Take(take)
            .Select(notification => new
            {
                id = notification.Id,
                title = notification.Title,
                message = notification.Message,
                type = notification.Type,
                link = notification.Link,
                createdAt = notification.CreatedAtUtc,
                isRead = notification.IsRead
            })
            .ToListAsync();

        return Results.Ok(notifications);
    }

    private static async Task<IResult> GetUnreadNotificationCount(
        [FromServices] IbCraftDbContext db)
    {
        var count = await db.AdminNotifications.CountAsync(notification => !notification.IsRead);
        return Results.Ok(new { count });
    }

    private static async Task<IResult> MarkNotificationRead(
        Guid id,
        [FromServices] IbCraftDbContext db)
    {
        var notification = await db.AdminNotifications.FirstOrDefaultAsync(item => item.Id == id);
        if (notification is null)
        {
            return Results.NotFound();
        }

        notification.IsRead = true;
        await db.SaveChangesAsync();
        return Results.Ok();
    }

    private static async Task<IResult> MarkAllNotificationsRead(
        [FromServices] IbCraftDbContext db)
    {
        await db.AdminNotifications
            .Where(notification => !notification.IsRead)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.IsRead, true));

        return Results.Ok();
    }

    private static async Task<IResult> GetStats(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromServices] IbCraftDbContext db)
    {
        var selectedYear = year ?? DateTime.UtcNow.Year;
        var selectedMonth = month ?? DateTime.UtcNow.Month;

        if (selectedMonth is < 1 or > 12 || selectedYear is < 2000 or > 2200)
        {
            return Results.BadRequest(new { message = "Укажите корректный год и месяц." });
        }

        var start = new DateTime(selectedYear, selectedMonth, 1);
        var end = start.AddMonths(1);
        var questions = await db.Questions
            .AsNoTracking()
            .Where(question => question.CreatedAtUtc >= start && question.CreatedAtUtc < end)
            .ToListAsync();

        var daysInMonth = DateTime.DaysInMonth(selectedYear, selectedMonth);
        var days = Enumerable.Range(1, daysInMonth).Select(day =>
        {
            var date = new DateTime(selectedYear, selectedMonth, day);
            var daily = questions.Where(question => question.CreatedAtUtc.Date == date.Date).ToList();
            return new
            {
                day,
                newRequests = daily.Count,
                approved = daily.Count(question => question.Status == "Approved"),
                rejected = daily.Count(question => question.Status == "Reject" || question.Status == "Rejected")
            };
        });

        return Results.Ok(new
        {
            year = selectedYear,
            month = selectedMonth,
            days,
            totals = new
            {
                newRequests = questions.Count,
                approved = questions.Count(question => question.Status == "Approved"),
                rejected = questions.Count(question => question.Status == "Reject" || question.Status == "Rejected"),
                pending = questions.Count(question => question.Status == "Pending")
            }
        });
    }

    private static async Task<IResult> GetSocialSettings(
        [FromServices] IbCraftDbContext db)
    {
        var settings = await GetOrCreateSiteSettings(db);
        return Results.Ok(new
        {
            telegramUrl = settings.TelegramUrl,
            discordUrl = settings.DiscordUrl,
            minecraftVersion = settings.MinecraftVersion,
            updatedAt = settings.UpdatedAtUtc
        });
    }

    private static async Task<IResult> GetPublicSiteSettings(
        [FromServices] IbCraftDbContext db)
    {
        var settings = await GetOrCreateSiteSettings(db);
        return Results.Ok(new
        {
            telegramUrl = settings.TelegramUrl,
            discordUrl = settings.DiscordUrl,
            minecraftVersion = settings.MinecraftVersion
        });
    }

    private static async Task<IResult> UpdateSocialSettings(
        [FromBody] SocialSettingsRequest request,
        [FromServices] IbCraftDbContext db)
    {
        var telegramUrl = request.TelegramUrl?.Trim() ?? string.Empty;
        var discordUrl = request.DiscordUrl?.Trim() ?? string.Empty;
        var minecraftVersion = request.MinecraftVersion?.Trim();

        if (minecraftVersion is not null &&
            (minecraftVersion.Length > 32 || !Regex.IsMatch(minecraftVersion, @"^[0-9]{1,4}(?:\.[0-9]{1,4}){1,2}(?:[-+][A-Za-z0-9._-]{1,16})?$")))
        {
            return Results.BadRequest(new { message = "Укажите корректную версию Minecraft, например 26.2 или 1.21.11." });
        }

        if (!IsSafeSocialLink(telegramUrl) || !IsSafeSocialLink(discordUrl))
        {
            return Results.BadRequest(new { message = "Ссылки должны начинаться с http://, https:// или /." });
        }

        var settings = await GetOrCreateSiteSettings(db);
        settings.TelegramUrl = telegramUrl;
        settings.DiscordUrl = discordUrl;
        // Older admin clients can still update social links without resetting the Minecraft version.
        if (minecraftVersion is not null)
        {
            settings.MinecraftVersion = minecraftVersion;
        }
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return Results.Ok(new { telegramUrl, discordUrl, minecraftVersion = settings.MinecraftVersion, updatedAt = settings.UpdatedAtUtc });
    }

    private static async Task<SiteSettingsEntity> GetOrCreateSiteSettings(IbCraftDbContext db)
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync();
        if (settings is not null)
        {
            return settings;
        }

        settings = new SiteSettingsEntity();
        db.SiteSettings.Add(settings);
        await db.SaveChangesAsync();
        return settings;
    }

    private static bool IsSafeSocialLink(string value)
    {
        if (value.StartsWith('/'))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static object ToAdminUserResponse(UserEntity user, IList<string> roles)
    {
        var isBanned = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow;

        return new
        {
            id = user.Id,
            username = user.Nikname ?? user.UserName ?? user.Email ?? "Без ника",
            email = user.Email ?? string.Empty,
            createdAt = user.Created_at,
            emailVerified = user.EmailConfirmed,
            role = roles.FirstOrDefault() ?? "User",
            roles,
            isBanned
        };
    }

    private record AdminLoginRequest(string Email, string Password);
    private record AdminUpdateUserRequest(string Nickname, string Email, bool EmailConfirmed, string Role);
    private record AdminUpdatePasswordRequest(string Password, string ConfirmPassword);
    private record AdminBanUserRequest(bool IsBanned);
    private record SocialSettingsRequest(string? TelegramUrl, string? DiscordUrl, string? MinecraftVersion = null);
}
