using System.Net.Sockets;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ibcraft.API.Endpoints;

public sealed record ServerSnapshot(string Status, int? Online, int? Max, DateTimeOffset CheckedAt,
    string? Version = null, long? LatencyMs = null);

public static class MinecraftStatusEndpoint
{
    public static void MapMinecraftStatus(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/site/status", async (MinecraftStatus status, CancellationToken ct) =>
        {
            var s = await status.GetAsync(ct);
            return new { s.Status, s.Online, s.Max, s.CheckedAt };
        }).AllowAnonymous();
}

// One observation from the backend, shared by all visitors. No caller supplies a host.
public sealed class MinecraftStatus(IConfiguration config, IHostApplicationLifetime lifetime)
{
    private readonly object gate = new();
    private Task<ServerSnapshot>? current;
    private long started;

    public Task<ServerSnapshot> GetAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = Environment.TickCount64;
            if (current is null || current.IsCompleted && now - started >= 120_000)
            {
                started = now;
                current = CheckAsync();
            }
            // Leaving the page cancels only this waiter, never another visitor's check.
            return current.WaitAsync(ct);
        }
    }

    private async Task<ServerSnapshot> CheckAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var host = config["MinecraftStatus:Host"] ?? "mc.ibcraft.ru";
            var port = config.GetValue("MinecraftStatus:Port", 25565);
            if (port is < 1 or > 65535 || Uri.CheckHostName(host) == UriHostNameType.Unknown)
                throw new InvalidDataException();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            using var stream = client.GetStream();
            var (online, max, version) = await ReadStatusAsync(stream, port, timeout.Token);
            return new("online", online, max, DateTimeOffset.UtcNow, version, elapsed.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or TimeoutException ||
                                   ex is IOException and not EndOfStreamException)
        {
            return new("offline", null, null, DateTimeOffset.UtcNow);
        }
        catch (Exception)
        {
            // Never include the network address, server message or sample player list.
            return new("error", null, null, DateTimeOffset.UtcNow);
        }
    }

    // Java Server List Ping: protocol -1, fixed public virtual host, next state 1,
    // followed by the two-byte status request. No login or gameplay packets.
    private static async Task<(int, int, string?)> ReadStatusAsync(Stream stream, int port, CancellationToken ct)
    {
        var address = Encoding.ASCII.GetBytes("mc.ibcraft.ru");
        byte[] request = [
            (byte)(10 + address.Length), 0, 255, 255, 255, 255, 15, (byte)address.Length,
            .. address, (byte)(port >> 8), (byte)port, 1, 1, 0
        ];
        await stream.WriteAsync(request, ct);
        const int maxText = 32767 * 4;
        var length = await ReadLengthAsync(stream, ct);
        if (length < 4 || length > maxText + 4) throw new InvalidDataException();
        var packet = new byte[length];
        await stream.ReadExactlyAsync(packet, ct);
        using var frame = new MemoryStream(packet, writable: false);
        if (frame.ReadByte() != 0) throw new InvalidDataException();
        var size = await ReadLengthAsync(frame, ct);
        if (size > maxText || size != length - frame.Position) throw new InvalidDataException();
        var json = new UTF8Encoding(false, true).GetString(packet, (int)frame.Position, size);
        if (json.Length > 32767) throw new InvalidDataException();
        using var result = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var players = result.RootElement.GetProperty("players");
        var online = players.GetProperty("online").GetInt32();
        var max = players.GetProperty("max").GetInt32();
        if (online < 0 || max < 0) throw new InvalidDataException();
        var version = result.RootElement.TryGetProperty("version", out var v) &&
            v.ValueKind == JsonValueKind.Object && v.TryGetProperty("name", out var name) &&
            name.ValueKind == JsonValueKind.String ? name.GetString() : null;
        return (online, max, version is { Length: > 0 and <= 80 } && !version.Any(char.IsControl) ? version : null);
    }

    private static async Task<int> ReadLengthAsync(Stream stream, CancellationToken ct)
    {
        var single = new byte[1];
        var value = 0;
        // The largest allowed frame fits in three VarInt bytes.
        for (var shift = 0; shift <= 14; shift += 7)
        {
            await stream.ReadExactlyAsync(single, ct);
            value |= (single[0] & 127) << shift;
            if (single[0] < 128) return value;
        }
        throw new InvalidDataException();
    }
}
