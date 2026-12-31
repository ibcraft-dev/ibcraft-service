using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Serialization;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;

namespace ibcraft.API.Endpoints;

public static class MinecraftAdmin
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ConnectionRequest([property: JsonRequired] bool Enabled, string? Target);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record BindRequest(Guid UserId, [property: JsonRequired] bool OwnershipVerified);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record WhitelistRequest(string Name);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record BanRequest([property: JsonRequired] bool Banned, string? Reason, long? ExpiresAtUnixMs);

    public static void MapMinecraftAdmin(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/minecraft").RequireAuthorization("AdministratorOnly");
        group.MapGet("", async (IbCraftDbContext db, MinecraftStatus status, RconCheck rcon, CancellationToken ct) =>
        {
            var target = await db.CurrentSiteSettings.Select(s => s.RconTarget).FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                server = await status.GetAsync(ct),
                enabled = target != null,
                target = rcon.Allowed(target) ? target : null,
                targets = rcon.Targets,
                configured = rcon.Configured
            });
        });
        group.MapPut("", async (ConnectionRequest input, IbCraftDbContext db, RconCheck rcon, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            if (input.Enabled && (!rcon.Allowed(input.Target) || !rcon.Configured))
                return Results.BadRequest();
            var row = await db.CurrentSiteSettings.FirstOrDefaultAsync();
            if (row == null)
            {
                row = new SiteSettingsEntity();
                db.SiteSettings.Add(row);
            }
            row.RconTarget = input.Enabled ? input.Target : null;
            row.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        group.MapGet("players", async (IbCraftDbContext db, MinecraftSync sync, CancellationToken ct) =>
        {
            // Avatar is selected only through the verified UserId FK, never a nickname match.
            var rows = await db.MinecraftPlayers.AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new { Player = x, Avatar = x.User == null ? null : x.User.UserAvatar }).ToListAsync(ct);
            return Results.Ok(new { state = sync.State, lastSuccess = sync.LastSuccess, players = rows.Select(x => MinecraftSync.View(x.Player, x.Avatar)) });
        });
        group.MapPost("sync", async (IbCraftDbContext db, MinecraftSync sync, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            return await sync.PullAsync(db, http.RequestAborted)
                ? Results.NoContent() : Results.StatusCode(503);
        });
        group.MapPost("whitelist", async (WhitelistRequest input, IbCraftDbContext db, MinecraftSync sync, UserManager<UserEntity> users, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            return await sync.WhitelistAsync(db, users, http, null, input.Name, false, http.RequestAborted);
        });
        group.MapDelete("whitelist/{uuid:guid}", async (Guid uuid, IbCraftDbContext db, MinecraftSync sync, UserManager<UserEntity> users, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            return await sync.WhitelistAsync(db, users, http, uuid, null, false, http.RequestAborted);
        });
        group.MapPost("whitelist/{uuid:guid}/restore", async (Guid uuid, IbCraftDbContext db, MinecraftSync sync, UserManager<UserEntity> users, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            return await sync.WhitelistAsync(db, users, http, uuid, null, true, http.RequestAborted);
        });
        group.MapPost("players/{uuid:guid}/bind", async (Guid uuid, BindRequest input, IbCraftDbContext db, MinecraftSync sync, UserManager<UserEntity> users, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            if (!input.OwnershipVerified || input.UserId == Guid.Empty) return Results.BadRequest();
            return await sync.BindPlayerAsync(db, uuid, input.UserId, http.RequestAborted,
                async () => await AccountActor.Resolve(http.User, users) is { IsAdmin: true });
        });
        group.MapPost("players/{uuid:guid}/ban", async (Guid uuid, BanRequest input, IbCraftDbContext db,
            MinecraftSync sync, UserManager<UserEntity> users, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            return await sync.ModeratePlayerAsync(db, users, http, uuid, input.Banned, input.Reason, input.ExpiresAtUnixMs, http.RequestAborted);
        });
        group.MapPost("test", async (IbCraftDbContext db, RconCheck rcon, HttpContext http) =>
        {
            if (!FromPanel(http)) return Results.Forbid();
            var target = await db.CurrentSiteSettings.Select(s => s.RconTarget).FirstOrDefaultAsync();
            return Results.Ok(new { result = await rcon.VerifyAsync(target, http.RequestAborted) });
        });
    }

    // The Origin allowlist is enforced by UseApiSafety before these endpoints.
    private static bool FromPanel(HttpContext http) =>
        !string.IsNullOrEmpty(http.Request.Headers.Origin) && http.Request.Headers["X-IBCraft-Panel"] == "minecraft";
}

// One password, one explicitly configured private destination. No command API.
public sealed partial class RconCheck(IConfiguration config)
{
    private readonly object gate = new();
    private long? last;
    private string? Password => config["MinecraftRcon:Password"];
    public bool Configured => Password is { Length: > 0 and <= 256 } p && p.All(c => c is >= ' ' and <= '~') &&
                              !string.IsNullOrWhiteSpace(p);

    private IPEndPoint? Endpoint()
    {
        if (!IPAddress.TryParse(config["MinecraftRcon:Host"], out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork ||
            !int.TryParse(config["MinecraftRcon:Port"], out var port) || port is < 1 or > 65535)
            return null;
        var b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
               IPAddress.IsLoopback(address) ? new IPEndPoint(address, port) : null;
    }

    public string[] Targets => Endpoint() is { } endpoint ? [endpoint.ToString()] : [];
    public bool Allowed(string? value) => value != null && Endpoint()?.ToString() == value;

    public async Task<string> VerifyAsync(string? target, CancellationToken ct)
    {
        var endpoint = Endpoint();
        if (endpoint == null || endpoint.ToString() != target || !Configured) return "disabled";
        lock (gate)
        {
            if (last.HasValue && Environment.TickCount64 - last.Value < 30_000) return "wait";
            last = Environment.TickCount64;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var token = timeout.Token;
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(endpoint, token);
            using var stream = client.GetStream();
            var password = Password!;
            var packet = new byte[14 + password.Length];
            BinaryPrimitives.WriteInt32LittleEndian(packet, packet.Length - 4);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), 1);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(8), 3); // SERVERDATA_AUTH
            Encoding.ASCII.GetBytes(password, packet.AsSpan(12));
            try { await stream.WriteAsync(packet, token); }
            finally { Array.Clear(packet); }

            var header = new byte[4];
            await stream.ReadExactlyAsync(header, token);
            var size = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (size is < 10 or > 4096) return "error";
            var reply = new byte[size];
            await stream.ReadExactlyAsync(reply, token);
            if (BinaryPrimitives.ReadInt32LittleEndian(reply.AsSpan(4)) != 2 ||
                reply[^2] != 0 || reply[^1] != 0) return "error";
            return BinaryPrimitives.ReadInt32LittleEndian(reply) switch
            {
                1 => "authorized",
                -1 => "rejected",
                _ => "error"
            };
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException ||
                                  e is IOException and not EndOfStreamException) { return "offline"; }
        catch (Exception) { return "error"; }
    }
}
