using System.Data;
using System.Text.Json.Serialization;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ibcraft.API.Endpoints;

public sealed class MinecraftSync(RconCheck rcon)
{
    internal const string WebBanReason = "Бан выдан бессрочно оператором из веб панели. Обратитесь в поддержку.";
    private readonly SemaphoreSlim gate = new(1, 1);
    public long? LastSuccess { get; private set; }
    public string State { get; private set; } = "disabled";
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static object View(MinecraftPlayerEntity player, string? avatarIco = null, bool? canManage = null, bool? canBind = null) => new
    {
        player.Uuid, player.Name, player.UserId, player.Whitelisted, player.IsOperator,
        avatarIco = player.UserId is null ? null : avatarIco,
        canManage, canBind,
        gameRoles = MinecraftRoleMirror.Read(player),
        gameRolesUpdatedAtUnixMs = player.LuckPermsRolesUpdatedUnixMs,
        isBanned = player.IsBanned(Now),
        player.BanReason, player.BanExpiresAtUnixMs, player.BanCreatedAtUnixMs, player.LastSyncedUnixMs
    };

    private static async Task<string?> Target(IbCraftDbContext db, CancellationToken ct) =>
        await db.CurrentSiteSettings.Select(s => s.RconTarget).FirstOrDefaultAsync(ct);

    private static void Validate(MinecraftSnapshot snapshot)
    {
        if (snapshot.Whitelist is null || snapshot.Bans is null ||
            snapshot.Whitelist.Length + snapshot.Bans.Length > 10_000 ||
            snapshot.Whitelist.Any(x => x is null || x.Uuid == Guid.Empty || !RconCheck.ValidName(x.Name)) ||
            snapshot.Whitelist.GroupBy(x => x.Uuid).Any(g => g.Count() != 1) ||
            snapshot.Bans.Any(x => x is null || x.Uuid == Guid.Empty || !RconCheck.ValidName(x.Name) ||
                string.IsNullOrWhiteSpace(x.Reason) || x.Reason.Length > 4096 ||
                x.CreatedAtUnixMs < 0 || x.CreatedAtUnixMs > 253402300799999 ||
                x.ExpiresAtUnixMs is < 0 or > 253402300799999))
            throw new IOException("Malformed server snapshot");
    }

    private async Task Refresh(IbCraftDbContext db, string target, CancellationToken ct)
    {
        var snapshot = await rcon.SnapshotAsync(target, ct);
        Validate(snapshot);
        var now = Now;
        var rows = await db.MinecraftPlayers.ToListAsync(ct);
        var index = rows.ToDictionary(x => x.Uuid);
        // Keep historical identities and verified bindings even after removal/unban. Never
        // infer ownership from a name, and never clear state on a failed or partial snapshot.
        foreach (var row in rows)
        {
            row.Whitelisted = false;
            row.IsOperator = false;
            row.BanReason = null;
            row.BanCreatedAtUnixMs = null;
            row.BanExpiresAtUnixMs = null;
            row.LastSyncedUnixMs = now;
        }
        MinecraftPlayerEntity Get(Guid uuid, string name)
        {
            if (index.TryGetValue(uuid, out var row))
            {
                row.Name = name;
                return row;
            }
            row = new MinecraftPlayerEntity { Uuid = uuid, Name = name, LastSyncedUnixMs = now };
            db.MinecraftPlayers.Add(row);
            index.Add(uuid, row);
            return row;
        }
        foreach (var entry in snapshot.Whitelist)
        {
            var row = Get(entry.Uuid, entry.Name);
            row.Whitelisted = true;
            row.IsOperator = entry.Operator;
            MinecraftRoleMirror.Apply(row, entry.Roles, now);
        }
        foreach (var entry in snapshot.Bans.Where(x => x.ExpiresAtUnixMs is null || x.ExpiresAtUnixMs > now)
                     .GroupBy(x => x.Uuid).Select(g => g.OrderByDescending(x => x.ExpiresAtUnixMs ?? long.MaxValue)
                         .ThenByDescending(x => x.CreatedAtUnixMs).First()))
        {
            var row = Get(entry.Uuid, entry.Name);
            row.IsOperator |= entry.Operator;
            row.BanReason = entry.Reason;
            row.BanCreatedAtUnixMs = entry.CreatedAtUnixMs;
            row.BanExpiresAtUnixMs = entry.ExpiresAtUnixMs;
            // A known whitelist membership takes precedence; a null lookup never erases it.
            if (row.LuckPermsRolesUpdatedUnixMs != now)
                MinecraftRoleMirror.Apply(row, entry.Roles, now);
        }
        await db.SaveChangesAsync(ct);
        LastSuccess = now;
        State = "online";
    }

    private async Task<T> Locked<T>(Func<Task<T>> work, Func<T> failure, CancellationToken ct)
    {
        // Bound time waiting for the only writer. Remote calls have their own deadline.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try { await gate.WaitAsync(limit.Token); }
        catch (OperationCanceledException) { return failure(); }
        try { return await work(); }
        catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or
                                  OperationCanceledException or System.Text.Json.JsonException or
                                  System.Text.DecoderFallbackException or DbUpdateException or System.Data.Common.DbException)
        {
            State = "unavailable";
            return failure();
        }
        finally { gate.Release(); }
    }

    public Task<bool> PullAsync(IbCraftDbContext db, CancellationToken ct) =>
        Locked(async () =>
        {
            var target = await Target(db, ct);
            if (target is null) { State = "disabled"; return false; }
            await Refresh(db, target, ct);
            return true;
        }, () => false, ct);

    private static IResult Unavailable() => Results.Json(new { message = "Синхронизация Minecraft недоступна. Результат не подтверждён; обновите списки перед повтором." }, statusCode: 503);
    private static IResult Conflict(string message) => Results.Conflict(new { message });

    internal static async Task<bool> IsStaffNameAsync(IbCraftDbContext db, string name, CancellationToken ct)
    {
        var lower = name.ToLowerInvariant();
        return await (from membership in db.UserRoles
                      join user in db.Users on membership.UserId equals user.Id
                      join role in db.Roles on membership.RoleId equals role.Id
                      where user.Nikname != null && user.Nikname.ToLower() == lower &&
                            (role.Name == AdminEndpoints.AdminRole || role.Name == AdminEndpoints.SeniorModeratorRole ||
                             role.Name == AdminEndpoints.ModeratorRole)
                      select membership.UserId).AnyAsync(ct);
    }

    private static async Task<bool> CanManagePlayerAsync(IbCraftDbContext db, UserManager<UserEntity> users,
        AccountActor actor, MinecraftPlayerEntity row, CancellationToken ct)
    {
        if (!actor.CanManageGameAccess || row.IsOperator) return false;
        if (row.UserId is { } id)
        {
            var user = await users.FindByIdAsync(id.ToString());
            return user is not null && actor.For(id, await users.GetRolesAsync(user)).CanModerate;
        }
        // An unlinked identity matching a known staff nickname is ambiguous. Senior
        // moderators must not mutate it; an administrator can investigate independently.
        return !actor.IsSenior || !await IsStaffNameAsync(db, row.Name, ct);
    }

    // A previous game identity can only be bound after independent ownership verification
    // by a permitted staff member. This never grants a role or changes a game UUID.
    public Task<IResult> WhitelistAsync(IbCraftDbContext db, UserManager<UserEntity> users, HttpContext http,
        Guid? uuid, string? name, bool restore, CancellationToken ct) =>
        Locked<IResult>(async () =>
        {
            var actor = await AccountActor.Resolve(http.User, users);
            if (actor is not { CanManageGameAccess: true }) return Results.Forbid();
            var target = await Target(db, ct);
            if (target is null) return Unavailable();
            await Refresh(db, target, ct);
            actor = await AccountActor.Resolve(http.User, users);
            if (actor is not { CanManageGameAccess: true }) return Results.Forbid();
            if (uuid is null)
            {
                if (!RconCheck.ValidName(name)) return Results.BadRequest();
                if (actor.IsSenior && await IsStaffNameAsync(db, name!, ct)) return Results.Forbid();
                var result = await rcon.WhitelistAddAsync(target, name!, ct);
                if (!result.Ok) return Conflict("Сервер отклонил добавление.");
                await Refresh(db, target, ct);
                return result.Uuid is { } addedId && await db.MinecraftPlayers.AnyAsync(x => x.Uuid == addedId && x.Whitelisted, ct)
                    ? Results.NoContent() : Conflict("Сервер не подтвердил добавление.");
            }
            var row = await db.MinecraftPlayers.FindAsync([uuid.Value], ct);
            if (row is null) return Results.NotFound();
            actor = await AccountActor.Resolve(http.User, users);
            if (actor is null || !await CanManagePlayerAsync(db, users, actor, row, ct)) return Results.Forbid();
            if (restore)
            {
                if (row.Whitelisted) return Results.NoContent();
                var added = await rcon.WhitelistRestoreAsync(target, row.Uuid, row.Name, ct);
                if (!added.Ok) return Conflict("Сервер отклонил восстановление UUID.");
                await Refresh(db, target, ct);
                return row.Whitelisted ? Results.NoContent() : Conflict("Сервер не подтвердил восстановление UUID.");
            }
            if (!row.Whitelisted) return Results.NoContent();
            var remove = await rcon.WhitelistRemoveAsync(target, row.Uuid, row.Name, ct);
            if (!remove.Ok) return Conflict("Сервер отклонил удаление.");
            await Refresh(db, target, ct);
            return !row.Whitelisted ? Results.NoContent() : Conflict("Сервер не подтвердил удаление.");
        }, Unavailable, ct);

    public Task<IResult> BindPlayerAsync(IbCraftDbContext db, Guid uuid, Guid userId,
        CancellationToken ct, Func<Task<bool>>? authorize = null,
        Func<MinecraftPlayerEntity, Task<bool>>? authorizePlayer = null) => Locked<IResult>(async () =>
    {
        if (authorize is not null && !await authorize()) return Results.Forbid();
        var target = await Target(db, ct);
        if (target is null) return Unavailable();
        await Refresh(db, target, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var player = await db.MinecraftPlayers.FindAsync([uuid], ct);
        var user = await db.Users.FindAsync([userId], ct);
        if (player is null || user is null) return Results.NotFound();
        if (authorizePlayer is not null && !await authorizePlayer(player)) return Results.Forbid();
        if (!string.Equals(player.Name, user.Nikname, StringComparison.OrdinalIgnoreCase))
            return Conflict("Никнеймы не совпадают.");
        if (player.UserId != null && player.UserId != userId ||
            await db.MinecraftPlayers.AnyAsync(x => x.UserId == userId && x.Uuid != uuid, ct))
            return Conflict("UUID или аккаунт уже привязан.");
        player.UserId = userId;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(View(player));
    }, Unavailable, ct);

    // Used by new questionnaire approvals. Existing records are preserved and must be
    // manually linked after verification; a nickname alone cannot claim a reserved identity.
    public Task<IResult> ApproveAsync(IbCraftDbContext db, Guid questionId, CancellationToken ct,
        Func<Task<IResult>> legacy, Func<Task<bool>>? authorize = null) => Locked<IResult>(async () =>
    {
        var target = await Target(db, ct);
        if (target is null) return await legacy();
        if (authorize is not null && !await authorize()) return Results.Forbid();
        await Refresh(db, target, ct);
        // A concurrent nickname/account edit cannot turn a fresh game identity into a wrong website binding.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (authorize is not null && !await authorize()) return Results.Forbid();
        var question = await db.Questions.Include(x => x.User).FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null) return Results.NotFound();
        if (question.Age < 13)
        {
            var result = await legacy();
            await tx.CommitAsync(ct);
            return result;
        }
        var user = question.User;
        if (user is null || !RconCheck.ValidName(user.Nikname))
            return Results.BadRequest(new { message = "Нужен корректный игровой ник." });
        var name = user.Nikname!;
        var lower = name.ToLowerInvariant();
        var named = await db.MinecraftPlayers.Where(x => x.Name.ToLower() == lower).ToListAsync(ct);
        var linked = await db.MinecraftPlayers.SingleOrDefaultAsync(x => x.UserId == user.Id, ct);
        if (linked is not null)
        {
            if (!string.Equals(linked.Name, name, StringComparison.OrdinalIgnoreCase))
                return Conflict("Ник связанного игрового UUID не совпадает.");
            if (!linked.Whitelisted)
            {
                if (linked.IsOperator) return Results.Forbid();
                var restored = await rcon.WhitelistRestoreAsync(target, linked.Uuid, linked.Name, ct);
                if (!restored.Ok) return Conflict("Сервер отклонил восстановление связанного UUID в whitelist.");
                await Refresh(db, target, ct);
                if (!linked.Whitelisted) return Conflict("Сервер не подтвердил восстановление whitelist.");
            }
        }
        else
        {
            if (named.Count != 0 || await db.Users.AnyAsync(x => x.Id != user.Id && x.Nikname != null && x.Nikname.ToLower() == lower, ct))
                return Conflict("Ник зарезервирован. Администратор должен отдельно подтвердить владение игровым аккаунтом.");
            var action = await rcon.WhitelistAddAsync(target, name, ct);
            if (!action.Ok || action.Created != true || action.Uuid is null)
                return Conflict("Сервер не создал новый UUID. Нужна проверка владельца.");
            // Creation happens remotely before the website is updated. If persistence fails,
            // the next sync reserves the new row as unbound instead of claiming it by name.
            await Refresh(db, target, ct);
            var row = await db.MinecraftPlayers.FindAsync([action.Uuid.Value], ct);
            if (row is null || !row.Whitelisted || row.UserId != null ||
                !string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))
                return Conflict("Не удалось подтвердить новую запись whitelist.");
            row.UserId = user.Id;
        }
        question.Status = "Approved";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok($"Update status user Approved, for {user.Id}");
    }, Unavailable, ct);

    // Returns null only when an ordinary legacy site-only account has no game binding.
    public Task<IResult> RejectAsync(IbCraftDbContext db, UserManager<UserEntity> users, HttpContext http,
        Guid questionId, CancellationToken ct, Func<Task<IResult>> legacy) => Locked<IResult>(async () =>
    {
        var target = await Target(db, ct);
        if (target is null) return await legacy();
        if (string.IsNullOrEmpty(http.Request.Headers.Origin) || http.Request.Headers["X-IBCraft-Panel"] != "minecraft")
            return Results.Forbid();
        var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null) return Results.NotFound();
        var player = await db.MinecraftPlayers.SingleOrDefaultAsync(x => x.UserId == question.UserId, ct);
        if (player is null) return await legacy();
        var actor = await AccountActor.Resolve(http.User, users);
        var user = await users.FindByIdAsync(question.UserId.ToString());
        if (actor is null || user is null || !actor.For(user.Id, await users.GetRolesAsync(user)).CanModerate)
            return Results.Forbid();
        await Refresh(db, target, ct);
        actor = await AccountActor.Resolve(http.User, users);
        if (actor is null || player.IsOperator || !actor.For(user.Id, await users.GetRolesAsync(user)).CanModerate) return Results.Forbid();
        if (player.Whitelisted)
        {
            var removed = await rcon.WhitelistRemoveAsync(target, player.Uuid, player.Name, ct);
            if (!removed.Ok) return Conflict("Сервер отклонил удаление игрового UUID.");
            await Refresh(db, target, ct);
            if (player.Whitelisted) return Conflict("Сервер не подтвердил удаление UUID из whitelist.");
        }
        question.Status = "Reject";
        await db.SaveChangesAsync(ct);
        return Results.Ok($"Update status user Reject, for {question.UserId}");
    }, Unavailable, ct);

    public Task<IResult?> ModerateAccountAsync(IbCraftDbContext db, UserManager<UserEntity> users,
        HttpContext http, Guid userId, bool banned, CancellationToken ct) => Locked<IResult?>(async () =>
    {
        var player = await db.MinecraftPlayers.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (player is null) return null;
        if (string.IsNullOrEmpty(http.Request.Headers.Origin) || http.Request.Headers["X-IBCraft-Panel"] != "minecraft")
            return Results.Forbid();
        var target = await Target(db, ct);
        if (target is null) return Unavailable();
        var actor = await AccountActor.Resolve(http.User, users);
        var user = await users.FindByIdAsync(userId.ToString());
        if (actor is null || user is null) return Results.Forbid();
        var roles = await users.GetRolesAsync(user);
        if (!actor.For(userId, roles).CanModerate) return Results.Forbid();
        await Refresh(db, target, ct);
        actor = await AccountActor.Resolve(http.User, users);
        roles = await users.GetRolesAsync(user);
        if (actor is null || player.IsOperator || !actor.For(userId, roles).CanModerate) return Results.Forbid();
        if (!await ApplyBan(db, target, player, banned, WebBanReason, null, ct))
            return Conflict("Сервер не подтвердил изменение бана.");
        // Explicit web-account unban may also clear a pre-integration website lockout;
        // a game-side unban alone never changes independent site account policy.
        if (!banned && await users.IsLockedOutAsync(user))
        {
            var unlocked = await users.SetLockoutEndDateAsync(user, null);
            if (!unlocked.Succeeded) return Conflict("Игровой бан снят, но блокировка аккаунта сайта не подтверждена.");
        }
        return Results.Ok(AdminEndpoints.ToAdminUserResponse(user, roles, actor, player));
    }, () => Unavailable(), ct);

    // Direct operations on ordinary ghost rows are available to Admin and SeniorModerator.
    public Task<IResult> ModeratePlayerAsync(IbCraftDbContext db, UserManager<UserEntity> users,
        HttpContext http, Guid uuid, bool banned, string? reason, long? expiry, CancellationToken ct) =>
        Locked<IResult>(async () =>
        {
            var target = await Target(db, ct);
            if (target is null) return Unavailable();
            var actor = await AccountActor.Resolve(http.User, users);
            if (actor is not { CanManageGameAccess: true }) return Results.Forbid();
            await Refresh(db, target, ct);
            var player = await db.MinecraftPlayers.FindAsync([uuid], ct);
            if (player is null) return Results.NotFound();
            actor = await AccountActor.Resolve(http.User, users);
            if (actor is null || !await CanManagePlayerAsync(db, users, actor, player, ct)) return Results.Forbid();
            if (banned && (expiry is not null && (expiry <= Now || expiry > Now + 315360000000L) ||
                reason is not null && (string.IsNullOrWhiteSpace(reason) || reason.Length > 100 || reason.Contains('\'') || reason.Any(char.IsControl))))
                return Results.BadRequest(new { message = "Недопустимая причина или срок." });
            // A permanent web ban uses the operator-specified standard reason.
            var message = expiry is null ? WebBanReason : reason ?? "Временный бан через веб-панель.";
            return await ApplyBan(db, target, player, banned, message, expiry, ct)
                ? Results.Ok(View(player)) : Conflict("Сервер не подтвердил изменение бана.");
        }, Unavailable, ct);

    private async Task<bool> ApplyBan(IbCraftDbContext db, string target, MinecraftPlayerEntity player,
        bool banned, string reason, long? expiry, CancellationToken ct)
    {
        if (player.IsBanned(Now) == banned) return true;
        var reply = banned ? await rcon.BanAsync(target, player.Uuid, player.Name, expiry, reason, ct)
            : await rcon.UnbanAsync(target, player.Uuid, player.Name, ct);
        if (!reply.Ok) return false;
        await Refresh(db, target, ct);
        return player.IsBanned(Now) == banned;
    }
}

public sealed class MinecraftSyncWorker(IServiceScopeFactory scopes, MinecraftSync sync, ILogger<MinecraftSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Start after migrations; refresh every 30 seconds. Errors retain the last known
        // snapshot and never mutate server lists.
        while (!stoppingToken.IsCancellationRequested)
        {
            using var scope = scopes.CreateScope();
            try { await sync.PullAsync(scope.ServiceProvider.GetRequiredService<IbCraftDbContext>(), stoppingToken); }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            { logger.LogWarning("Minecraft synchronization failed ({ErrorType})", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
