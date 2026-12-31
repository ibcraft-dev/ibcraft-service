using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ibcraft.API.Endpoints;

public static class AdminEndpoints
{
    public const string UserRole = "User";
    public const string AdminRole = "Admin";
    public const string ModeratorRole = "Moderator";
    public const string SeniorModeratorRole = "SeniorModerator";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup("/admin/");
        var publicGroup = builder.MapGroup("/site/");

        group.MapPost("login", Login);
        group.MapPost("logout", AuthUserEndpoints.Logout);
        group.MapGet("me", Me).RequireAuthorization("AdminOnly");
        group.MapGet("users", Users).RequireAuthorization("AdminOnly");
        group.MapPut("users/{id:guid}", UpdateUser).RequireAuthorization("GameAccessModeration");
        group.MapPatch("users/{id:guid}/password", UpdateUserPassword).RequireAuthorization("AdministratorOnly");
        group.MapPatch("users/{id:guid}/ban", ToggleUserBan).RequireAuthorization("AdminOnly");
        group.MapDelete("users/{id:guid}", DeleteUser).RequireAuthorization("AdministratorOnly");
        group.MapGet("notifications", GetNotifications).RequireAuthorization("AdminOnly");
        group.MapGet("notifications/unread-count", GetUnreadNotificationCount).RequireAuthorization("AdminOnly");
        group.MapPatch("notifications/{id:guid}/read", MarkNotificationRead).RequireAuthorization("AdminOnly");
        group.MapPost("notifications/read-all", MarkAllNotificationsRead).RequireAuthorization("AdminOnly");
        group.MapGet("stats", GetStats).RequireAuthorization("AdminOnly");
        group.MapGet("settings/social", GetSocialSettings).RequireAuthorization("AdministratorOnly");
        group.MapPut("settings/social", UpdateSocialSettings).RequireAuthorization("AdministratorOnly");
        publicGroup.MapGet("settings", GetPublicSiteSettings);

        return builder;
    }

    private static async Task<IResult> Login(
        [FromBody] AdminLoginRequest request,
        [FromServices] UserManager<UserEntity> userManager,
        [FromServices] IAccountService accounts)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return Results.Unauthorized();
        var user = await userManager.FindByEmailAsync(request.Email);

        if (user is null || await userManager.IsLockedOutAsync(user) || !await userManager.CheckPasswordAsync(user, request.Password))
        {
            return Results.Unauthorized();
        }

        if (!await userManager.IsInRoleAsync(user, AdminRole) &&
            !await userManager.IsInRoleAsync(user, SeniorModeratorRole) &&
            !await userManager.IsInRoleAsync(user, ModeratorRole))
        {
            return Results.Forbid();
        }

        var roles = await accounts.StartSessionAsync(user);

        return Results.Ok(new
        {
            id = user.Id,
            email = user.Email,
            name = user.Nikname ?? user.UserName ?? user.Email,
            minecraftUsername = user.Nikname,
            avatarIco = user.UserAvatar,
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
            minecraftUsername = user.Nikname,
            avatarIco = user.UserAvatar,
            roles
        });
    }

    private static async Task<IResult> Users(
        HttpContext context,
        [FromQuery] string? search, [FromQuery] string? role,
        [FromServices] UserManager<UserEntity> userManager,
        [FromServices] IbCraftDbContext db)
    {
        var actor = await AccountActor.Resolve(context.User, userManager);
        if (actor is null) return Results.Forbid();

        var query = userManager.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalizedSearch = search.Trim().ToLower();
            query = query.Where(user =>
                (user.Nikname != null && user.Nikname.ToLower().Contains(normalizedSearch)) ||
                (user.Email != null && user.Email.ToLower().Contains(normalizedSearch)));
        }

        if (!string.IsNullOrEmpty(role))
        {
            if (role is not (AdminRole or SeniorModeratorRole or ModeratorRole or UserRole))
                return Results.BadRequest();
            var staffMemberships = from member in db.UserRoles join assigned in db.Roles on member.RoleId equals assigned.Id
                                   select new { member.UserId, assigned.Name };
            query = role switch
            {
                AdminRole => query.Where(u => staffMemberships.Any(m => m.UserId == u.Id && m.Name == AdminRole)),
                SeniorModeratorRole => query.Where(u => staffMemberships.Any(m => m.UserId == u.Id && m.Name == SeniorModeratorRole) &&
                    !staffMemberships.Any(m => m.UserId == u.Id && m.Name == AdminRole)),
                ModeratorRole => query.Where(u => staffMemberships.Any(m => m.UserId == u.Id && m.Name == ModeratorRole) &&
                    !staffMemberships.Any(m => m.UserId == u.Id && (m.Name == AdminRole || m.Name == SeniorModeratorRole))),
                _ => query.Where(u => !staffMemberships.Any(m => m.UserId == u.Id &&
                    (m.Name == AdminRole || m.Name == SeniorModeratorRole || m.Name == ModeratorRole)))
            };
        }
        var users = await query.OrderBy(user => user.Nikname ?? user.UserName ?? user.Email)
            .Take(80).ToListAsync();
        // Load the roles for the whole search result in one query.
        var ids = users.Select(user => user.Id).ToArray();
        var memberships = await (from member in db.UserRoles
                                 join assignedRole in db.Roles on member.RoleId equals assignedRole.Id
                                 where ids.Contains(member.UserId) && assignedRole.Name != null
                                 select new { member.UserId, assignedRole.Name }).ToListAsync();
        var roles = memberships.ToLookup(m => m.UserId, m => m.Name!);
        var gamePlayers = await db.MinecraftPlayers.AsNoTracking().Where(p => p.UserId != null && ids.Contains(p.UserId.Value))
            .ToDictionaryAsync(p => p.UserId!.Value);
        return Results.Ok(users.Select(user => ToAdminUserResponse(user, roles[user.Id].ToList(), actor, gamePlayers.GetValueOrDefault(user.Id))));
    }

    private static Task<IResult> UpdateUser(
        Guid id,
        HttpContext context,
        [FromBody] AdminUpdateUserRequest request,
        [FromServices] UserManager<UserEntity> userManager,
        [FromServices] RoleManager<IdentityRole<Guid>> roleManager,
        [FromServices] IbCraftDbContext db) =>
        WithAccount(id, context, userManager, db, async (user, actor, roles, permissions) =>
        {
            if (!permissions.CanEdit) return Results.Forbid();

            var role = request.Role?.Trim();
            if (role is not (null or AdminRole or SeniorModeratorRole or ModeratorRole or UserRole))
            {
                return Results.BadRequest(new { message = "Неизвестная роль." });
            }

            // Omitted and unchanged roles preserve all memberships, including multiple roles.
            var changeRole = role != null && role != AccountActor.HighestRole(roles);
            if (changeRole && !permissions.CanChangeRole) return Results.Forbid();

            var nickname = request.Nickname?.Trim();
            if (nickname != user.Nikname && actor.Id == id &&
                await db.Questions.AnyAsync(q => q.UserId == id && q.Status == "Approved"))
                return Results.Forbid();
            if (nickname != user.Nikname && await db.MinecraftPlayers.AnyAsync(p => p.UserId == id))
                return Results.Conflict(new { message = "Связанный игровой UUID нельзя переименовать без переноса игровой личности." });
            // An external account can still be waiting for its first Minecraft nickname.
            if ((string.IsNullOrEmpty(nickname) && !string.IsNullOrEmpty(user.Nikname)) ||
                nickname?.Length > UserEntityFactory.MAX_NIKNAME_LENGTH)
            {
                return Results.BadRequest(new { message = "Укажите никнейм длиной от 1 до 60 символов." });
            }
            var email = request.Email?.Trim();
            if (!permissions.CanEditEmail && !string.Equals(user.Email ?? "", email ?? "", StringComparison.OrdinalIgnoreCase))
                return Results.Forbid();
            if (permissions.CanEditEmail && string.IsNullOrWhiteSpace(email))
            {
                return Results.BadRequest(new { message = "Укажите email." });
            }

            // Identity can save on each call. Every failure before commit rolls back the full edit.
            if (nickname != user.Nikname && !string.IsNullOrEmpty(nickname))
            {
                if (!RconCheck.ValidName(nickname))
                    return Results.BadRequest(new { message = "Некорректный игровой ник: 3–16 латинских букв, цифр или подчёркиваний." });
                var lower = nickname.ToLowerInvariant();
                if (await db.Users.AnyAsync(x => x.Id != id && x.Nikname != null && x.Nikname.ToLower() == lower) ||
                    await db.MinecraftPlayers.AnyAsync(p => p.Name.ToLower() == lower && p.UserId != null && p.UserId != id))
                    return Results.Conflict(new { message = "Ник уже занят другим аккаунтом сайта." });
                if (actor.IsSenior && await db.MinecraftPlayers.AnyAsync(p => p.Name.ToLower() == lower && p.IsOperator))
                    return Results.Forbid();
            }
            if (!string.IsNullOrEmpty(nickname)) user.Nikname = nickname;
            if (permissions.CanEditEmail && !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                var setEmail = await userManager.SetEmailAsync(user, email);
                if (!setEmail.Succeeded) return IdentityError(setEmail);
                var setName = await userManager.SetUserNameAsync(user, email);
                if (!setName.Succeeded) return IdentityError(setName);
            }
            var update = await userManager.UpdateAsync(user);
            if (!update.Succeeded) return IdentityError(update);

            if (changeRole && role != null)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    var create = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
                    if (!create.Succeeded) return IdentityError(create);
                }
                var remove = await userManager.RemoveFromRolesAsync(user, roles);
                if (!remove.Succeeded) return IdentityError(remove);
                var add = await userManager.AddToRoleAsync(user, role);
                if (!add.Succeeded) return IdentityError(add);
                roles = await userManager.GetRolesAsync(user);
            }

            var game = await db.MinecraftPlayers.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == id);
            return Results.Ok(ToAdminUserResponse(user, roles, actor, game));
        });

    private static IResult IdentityError(IdentityResult result) =>
        Results.BadRequest(new { errors = result.Errors.Select(error => error.Description) });

    private static Task<IResult> UpdateUserPassword(
        Guid id, HttpContext context, [FromBody] AdminUpdatePasswordRequest request,
        [FromServices] UserManager<UserEntity> userManager, [FromServices] IbCraftDbContext db) =>
        WithAccount(id, context, userManager, db, async (user, _, _, permissions) =>
        {
            if (!permissions.CanResetPassword) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password != request.ConfirmPassword)
            {
                return Results.BadRequest(new { message = "Пароли должны совпадать." });
            }

            user.RefreshToken = string.Empty;
            user.TokenExpiration = null;
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var result = await userManager.ResetPasswordAsync(user, token, request.Password);
            return result.Succeeded ? Results.Ok() : IdentityError(result);
        });

    private static async Task<IResult> ToggleUserBan(
        Guid id, HttpContext context, [FromBody] AdminBanUserRequest request,
        [FromServices] UserManager<UserEntity> userManager, [FromServices] IbCraftDbContext db)
    {
        if (context.RequestServices.GetService<MinecraftSync>() is { } sync)
        {
            // Validate origin before any game-side mutation. Legacy site-only routes are unchanged.
            if (await db.MinecraftPlayers.AnyAsync(x => x.UserId == id) &&
                (string.IsNullOrEmpty(context.Request.Headers.Origin) || context.Request.Headers["X-IBCraft-Panel"] != "minecraft"))
                return Results.Forbid();
            var game = await sync.ModerateAccountAsync(db, userManager, context, id, request.IsBanned, context.RequestAborted);
            if (game is not null) return game;
        }
        return await WithAccount(id, context, userManager, db, async (user, actor, roles, permissions) =>
        {
            if (!permissions.CanModerate) return Results.Forbid();
            user.LockoutEnabled = true;
            user.LockoutEnd = request.IsBanned ? DateTimeOffset.MaxValue : null;
            if (request.IsBanned)
            {
                user.RefreshToken = string.Empty;
                user.TokenExpiration = null;
                user.SecurityStamp = Guid.NewGuid().ToString("N");
            }
            var update = await userManager.UpdateAsync(user);
            return update.Succeeded ? Results.Ok(ToAdminUserResponse(user, roles, actor)) : IdentityError(update);
        });
    }

    private static Task<IResult> DeleteUser(
        Guid id, HttpContext context,
        [FromServices] UserManager<UserEntity> userManager, [FromServices] IbCraftDbContext db) =>
        WithAccount(id, context, userManager, db, async (user, _, _, permissions) =>
        {
            if (!permissions.CanDelete) return Results.Forbid();
            var deleted = await userManager.DeleteAsync(user);
            return deleted.Succeeded ? Results.Ok() : IdentityError(deleted);
        });

    private static async Task<IResult> WithAccount(
        Guid id, HttpContext context, UserManager<UserEntity> userManager, IbCraftDbContext db,
        Func<UserEntity, AccountActor, IList<string>, AccountPermissions, Task<IResult>> operation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var actor = await AccountActor.Resolve(context.User, userManager);
        if (actor is null) return Results.Forbid();
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return Results.NotFound();
        var roles = await userManager.GetRolesAsync(user);
        if (actor.IsSenior && await db.MinecraftPlayers.AnyAsync(p => p.UserId == id && p.IsOperator))
            return Results.Forbid();

        var result = await operation(user, actor, roles, actor.For(id, roles));
        if (result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 })
        {
            await transaction.CommitAsync();
        }
        return result;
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
            .Select(question => new { question.CreatedAtUtc, question.Status })
            .ToListAsync();
        var byDay = questions.ToLookup(question => question.CreatedAtUtc.Day);

        var daysInMonth = DateTime.DaysInMonth(selectedYear, selectedMonth);
        var days = Enumerable.Range(1, daysInMonth).Select(day =>
        {
            var daily = byDay[day];
            return new
            {
                day,
                newRequests = daily.Count(),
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
            useSkinHeads = settings.UseSkinHeads,
            modpackUrl = settings.ModpackUrl,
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
            minecraftVersion = settings.MinecraftVersion,
            useSkinHeads = settings.UseSkinHeads,
            modpackUrl = settings.ModpackUrl
        });
    }

    private static async Task<IResult> UpdateSocialSettings(
        [FromBody] SocialSettingsRequest request,
        [FromServices] IbCraftDbContext db)
    {
        var telegramUrl = request.TelegramUrl?.Trim() ?? string.Empty;
        var discordUrl = request.DiscordUrl?.Trim() ?? string.Empty;
        var minecraftVersion = request.MinecraftVersion?.Trim();
        var modpackUrl = request.ModpackUrl?.Trim();

        if (modpackUrl is not null && !IsSafeModpackUrl(modpackUrl))
        {
            return Results.BadRequest(new { message = "Укажите полный HTTP или HTTPS URL сборки без учётных данных." });
        }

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
        // Older admin clients may omit newly introduced settings.
        if (minecraftVersion is not null)
        {
            settings.MinecraftVersion = minecraftVersion;
        }
        if (modpackUrl is not null)
        {
            settings.ModpackUrl = modpackUrl;
        }
        if (request.UseSkinHeads is bool useSkinHeads)
        {
            settings.UseSkinHeads = useSkinHeads;
        }
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return Results.Ok(new
        {
            telegramUrl,
            discordUrl,
            minecraftVersion = settings.MinecraftVersion,
            modpackUrl = settings.ModpackUrl,
            useSkinHeads = settings.UseSkinHeads,
            updatedAt = settings.UpdatedAtUtc
        });
    }

    private static async Task<SiteSettingsEntity> GetOrCreateSiteSettings(IbCraftDbContext db)
    {
        var settings = await db.CurrentSiteSettings.FirstOrDefaultAsync();
        if (settings is not null)
        {
            return settings;
        }

        settings = new SiteSettingsEntity();
        db.SiteSettings.Add(settings);
        await db.SaveChangesAsync();
        return settings;
    }

    private static bool IsSafeModpackUrl(string value)
    {
        return value.Length is > 0 and <= 2048 &&
               !value.Any(char.IsControl) &&
               !value.Contains('\\') &&
               Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) &&
               (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
               !string.IsNullOrWhiteSpace(uri.Host) &&
               string.IsNullOrEmpty(uri.UserInfo);
    }

    private static bool IsSafeSocialLink(string value)
    {
        if (value.StartsWith('/'))
            return value.Length <= 2048 && !value.StartsWith("//", StringComparison.Ordinal) &&
                   !value.Contains('\\') && !value.Any(char.IsControl);
        return IsSafeModpackUrl(value);
    }

    internal static object ToAdminUserResponse(UserEntity user, IList<string> roles, AccountActor actor, MinecraftPlayerEntity? game = null)
    {
        var isBanned = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow;

        return new
        {
            id = user.Id,
            username = user.Nikname ?? "Без ника",
            minecraftUsername = user.Nikname,
            avatarIco = user.UserAvatar,
            email = user.Email ?? string.Empty,
            createdAt = user.Created_at == DateTime.MinValue ? (DateTime?)null : DateTime.SpecifyKind(user.Created_at, DateTimeKind.Utc),
            role = AccountActor.HighestRole(roles),
            permissions = actor.IsSenior && game?.IsOperator == true
                ? new AccountPermissions(false, false, false, false, false, false)
                : actor.For(user.Id, roles),
            roles,
            isBanned = isBanned || game?.IsBanned(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) == true,
            minecraftPlayer = game is null ? null : MinecraftSync.View(game),
            nicknameIdentityLinked = game is not null,
            canEditNickname = actor.Id != user.Id && game is null && actor.For(user.Id, roles).CanEdit
        };
    }


    [method: JsonConstructor]
    public sealed record AdminLoginRequest(string Email, string Password);

    [method: JsonConstructor]
    public sealed record AdminUpdateUserRequest(string Nickname, string Email, string? Role = null);

    [method: JsonConstructor]
    public sealed record AdminUpdatePasswordRequest(string Password, string ConfirmPassword);

    [method: JsonConstructor]
    public sealed record AdminBanUserRequest(bool IsBanned);

    [method: JsonConstructor]
    public sealed record SocialSettingsRequest(
        string? TelegramUrl,
        string? DiscordUrl,
        string? MinecraftVersion = null,
        string? ModpackUrl = null,
        bool? UseSkinHeads = null);
}
