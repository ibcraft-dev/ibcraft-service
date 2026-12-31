using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ibcraft.API.Endpoints;

public record MinecraftGroup(string Name, string? Label, string? Color);
public record MinecraftEntry(Guid Uuid, string Name, bool Operator = false, MinecraftGroup[]? Roles = null);
public record MinecraftBan(Guid Uuid, string Name, string Reason, long? ExpiresAtUnixMs, long CreatedAtUnixMs, bool Operator = false, MinecraftGroup[]? Roles = null);
public record MinecraftSnapshot(MinecraftEntry[] Whitelist, MinecraftBan[] Bans);
public record MinecraftAction(bool Ok, Guid? Uuid = null, string? Name = null, bool? Created = null);

public sealed partial class RconCheck
{
    // Bounded, allowlisted typed commands, never arbitrary browser-supplied commands.
    public static bool ValidName(string? value) => value is not null &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9_]{3,16}\z", RegexOptions.CultureInvariant);

    public Task<MinecraftSnapshot> SnapshotAsync(string target, CancellationToken ct) =>
        BridgeAsync<MinecraftSnapshot>(target, "ibcraftsync snapshot", ct);
    public Task<MinecraftAction> WhitelistAddAsync(string target, string name, CancellationToken ct) =>
        BridgeAsync<MinecraftAction>(target, $"ibcraftsync whitelist-add {SafeName(name)}", ct);
    public Task<MinecraftAction> WhitelistRestoreAsync(string target, Guid uuid, string name, CancellationToken ct) =>
        BridgeAsync<MinecraftAction>(target, $"ibcraftsync whitelist-restore {uuid:D} {SafeName(name)}", ct);
    public Task<MinecraftAction> WhitelistRemoveAsync(string target, Guid uuid, string name, CancellationToken ct) =>
        BridgeAsync<MinecraftAction>(target, $"ibcraftsync whitelist-remove {uuid:D} {SafeName(name)}", ct);
    public Task<MinecraftAction> BanAsync(string target, Guid uuid, string name, long? expiry, string reason, CancellationToken ct)
    {
        if (uuid == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Length > 100 || reason.Contains('\'') || reason.Any(char.IsControl))
            throw new ArgumentException("Invalid ban request");
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(reason)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return BridgeAsync<MinecraftAction>(target, $"ibcraftsync ban {uuid:D} {SafeName(name)} {(expiry ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)} {encoded}", ct);
    }
    public Task<MinecraftAction> UnbanAsync(string target, Guid uuid, string name, CancellationToken ct)
    {
        if (uuid == Guid.Empty) throw new ArgumentException("Invalid UUID");
        return BridgeAsync<MinecraftAction>(target, $"ibcraftsync unban {uuid:D} {SafeName(name)}", ct);
    }
    private static string SafeName(string name) => ValidName(name) ? name : throw new ArgumentException("Invalid game nickname");

    private static readonly JsonSerializerOptions BridgeJson = new(JsonSerializerDefaults.Web);
    private async Task<T> BridgeAsync<T>(string target, string command, CancellationToken ct)
    {
        var endpoint = Endpoint();
        if (endpoint == null || !Allowed(target) || !Configured) throw new IOException("RCON disabled");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var client = new TcpClient();
        await client.ConnectAsync(endpoint, timeout.Token);
        using var stream = client.GetStream();
        await WriteAsync(stream, 1, 3, Password!, timeout.Token);
        var auth = await ReadAsync(stream, timeout.Token);
        if (auth.Id != 1 || auth.Type != 2) throw new IOException("RCON authentication failed");
        await WriteAsync(stream, 2, 2, command, timeout.Token);
        await WriteAsync(stream, 3, 2, "ibcraftsync marker", timeout.Token);
        using var result = new MemoryStream();
        for (var i = 0; i < 512; i++)
        {
            var packet = await ReadAsync(stream, timeout.Token);
            if (packet.Type != 0) throw new IOException("Unexpected RCON response");
            if (packet.Id == 3)
            {
                var marker = Encoding.UTF8.GetString(packet.Data).Trim();
                if (marker != "IBCRAFTSYNC1 {\"marker\":true}") throw new IOException("Bridge marker unavailable");
                var text = new UTF8Encoding(false, true).GetString(result.ToArray()).Trim();
                const string prefix = "IBCRAFTSYNC1 ";
                if (!text.StartsWith(prefix, StringComparison.Ordinal)) throw new IOException("Bridge unavailable");
                return JsonSerializer.Deserialize<T>(text[prefix.Length..], BridgeJson)
                    ?? throw new IOException("Invalid bridge response");
            }
            if (packet.Id != 2 || result.Length + packet.Data.Length > 512 * 1024)
                throw new IOException("Invalid or oversized RCON response");
            result.Write(packet.Data);
        }
        throw new IOException("Too many RCON packets");
    }

    private static async Task WriteAsync(NetworkStream stream, int id, int type, string value, CancellationToken ct)
    {
        var length = Encoding.UTF8.GetByteCount(value);
        if (length > 4096) throw new IOException("RCON request too large");
        var data = new byte[14 + length];
        BinaryPrimitives.WriteInt32LittleEndian(data, data.Length - 4);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), id);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), type);
        Encoding.UTF8.GetBytes(value, data.AsSpan(12));
        try { await stream.WriteAsync(data, ct); }
        finally { Array.Clear(data); }
    }

    private static async Task<(int Id, int Type, byte[] Data)> ReadAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, ct);
        var len = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (len is < 10 or > 16384) throw new IOException("Invalid RCON packet length");
        var data = new byte[len];
        await stream.ReadExactlyAsync(data, ct);
        if (data[^2] != 0 || data[^1] != 0) throw new IOException("Invalid RCON terminator");
        return (BinaryPrimitives.ReadInt32LittleEndian(data), BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)), data[8..^2]);
    }
}
