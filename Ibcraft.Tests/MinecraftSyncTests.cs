using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using ibcraft.API.Endpoints;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Ibcraft.Tests;

// Local fake RCON endpoint and isolated SQLite database.
public sealed class MinecraftSyncTests : IAsyncLifetime
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly List<MinecraftEntry> whitelist = [];
    private readonly List<MinecraftBan> bans = [];
    private readonly List<string> commands = [];
    private readonly Guid ghost = Guid.NewGuid(), fresh = Guid.NewGuid();
    private Task? server;
    private IbCraftDbContext db = null!;
    private MinecraftSync sync = null!;
    private RconCheck rcon = null!;
    private string target = "";
    private bool corrupt;

    public async Task InitializeAsync()
    {
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        target = $"127.0.0.1:{port}";
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MinecraftRcon:Host"] = "127.0.0.1", ["MinecraftRcon:Port"] = port.ToString(),
            ["MinecraftRcon:Password"] = "testSecret012345"
        }).Build();
        rcon = new RconCheck(cfg); sync = new MinecraftSync(rcon);
        whitelist.Add(new(ghost, "ReservedNick"));
        bans.Add(new(ghost, "ReservedNick", "Причина теста", null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        server = Serve();
        await connection.OpenAsync();
        db = new(new DbContextOptionsBuilder<IbCraftDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.SiteSettings.Add(new SiteSettingsEntity { RconTarget = target });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task SnapshotKeepsUnboundIdentityAndRetainsLastGoodOnFailure()
    {
        Assert.True(await sync.PullAsync(db, default));
        var row = await db.MinecraftPlayers.SingleAsync();
        Assert.Null(row.UserId); Assert.True(row.Whitelisted); Assert.Equal("Причина теста", row.BanReason);
        corrupt = true;
        Assert.False(await sync.PullAsync(db, default));
        Assert.True(row.Whitelisted); Assert.Equal("Причина теста", row.BanReason);
        corrupt = false; bans.Clear(); whitelist.Clear();
        Assert.True(await sync.PullAsync(db, default));
        Assert.False(row.Whitelisted); Assert.Null(row.BanReason); Assert.Equal(ghost, row.Uuid);
    }

    [Theory]
    [InlineData("ReservedNick", 409)]
    [InlineData("FreshNick", 200)]
    public async Task ApprovalOnlyBindsNewIdentity(string name, int expected)
    {
        var user = new UserEntity { Id = Guid.NewGuid(), Nikname = name, UserName = "a", Email = "a@example.test" };
        var q = new QuestionnairePlayerEntity { Id = Guid.NewGuid(), UserId = user.Id, Age = 20 };
        db.Users.Add(user); db.Questions.Add(q); await db.SaveChangesAsync();
        var result = await sync.ApproveAsync(db, q.Id, default, () => throw new InvalidOperationException());
        Assert.Equal(expected, ((IStatusCodeHttpResult)result).StatusCode);
        Assert.Null((await db.MinecraftPlayers.FindAsync(ghost))!.UserId);
        if (expected == 200)
        {
            Assert.Equal("Approved", q.Status);
            Assert.Equal(user.Id, (await db.MinecraftPlayers.FindAsync(fresh))!.UserId);
        }
        else
        {
            Assert.Equal("Pending", q.Status);
            Assert.DoesNotContain(commands, c => c.StartsWith("ibcraftsync whitelist-add"));
        }
    }

    [Fact]
    public async Task BindingRequiresMatchingUnclaimedIdentity()
    {
        var user = new UserEntity { Id = Guid.NewGuid(), Nikname = "ReservedNick", UserName = "c", Email = "c@example.test" };
        var stranger = new UserEntity { Id = Guid.NewGuid(), Nikname = "Stranger", UserName = "d", Email = "d@example.test" };
        db.Users.AddRange(user, stranger); await db.SaveChangesAsync();
        Assert.Equal(409, ((IStatusCodeHttpResult)await sync.BindPlayerAsync(db, ghost, stranger.Id, default)).StatusCode);
        Assert.Equal(200, ((IStatusCodeHttpResult)await sync.BindPlayerAsync(db, ghost, user.Id, default)).StatusCode);
        bans.Clear(); Assert.True(await sync.PullAsync(db, default));
        Assert.Equal(user.Id, (await db.MinecraftPlayers.FindAsync(ghost))!.UserId);
        Assert.Null((await db.MinecraftPlayers.FindAsync(ghost))!.BanReason);
    }

    [Fact]
    public async Task TypedBanCommandsRejectInjectionAndEncodeReason()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => rcon.BanAsync(target, ghost, "Nick\nstop", null, "reason", default));
        await Assert.ThrowsAsync<ArgumentException>(() => rcon.BanAsync(target, ghost, "ValidNick", null, "reason\nstop", default));
        var reason = "Бан выдан бессрочно оператором из веб панели. Обратитесь в поддержку.";
        Assert.True((await rcon.BanAsync(target, ghost, "ReservedNick", null, reason, default)).Ok);
        var cmd = commands.Single(x => x.StartsWith("ibcraftsync ban"));
        Assert.Equal(6, cmd.Split(' ').Length);
        var encoded = cmd.Split(' ')[5].Replace('-', '+').Replace('_', '/');
        encoded = encoded.PadRight((encoded.Length + 3) / 4 * 4, '=');
        Assert.Equal(reason, Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        Assert.True((await rcon.UnbanAsync(target, ghost, "ReservedNick", default)).Ok);
    }

    [Fact]
    public async Task LuckPermsRolesPreserveKnownDataOnUnknownAndClearOnlyOnVerifiedEmpty()
    {
        whitelist[0] = new(ghost, "ReservedNick", false,
        [
            new("admin", "§cАдмин", "#000000"),
            new("default", "Player", "#ffffff"),
            new("player", "Default", "#000000"),
            new("VIP", "VIP", "#Ab12Cd"),
            new("vip", "Duplicate", "#FFFFFF"),
            new("helper", "Помощник", "url(https://example.test/)"),
        ]);
        // The same player can be present in both lists; whitelist confirmed roles win.
        bans[0] = bans[0] with { Roles = [new("different", "Wrong", "#FFFFFF")] };
        Assert.True(await sync.PullAsync(db, default));
        var player = await db.MinecraftPlayers.SingleAsync();
        var roles = JsonSerializer.Deserialize<MinecraftGroup[]>(player.LuckPermsRolesJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(3, roles.Length);
        Assert.Equal("Админ", roles[0].Label);
        Assert.Equal("#000000", roles[0].Color);
        Assert.Equal("VIP", roles[1].Name);
        Assert.Equal("#AB12CD", roles[1].Color);
        Assert.Null(roles[2].Color);
        var known = player.LuckPermsRolesJson;
        var knownAt = player.LuckPermsRolesUpdatedUnixMs;
        whitelist[0] = whitelist[0] with { Roles = null };
        bans[0] = bans[0] with { Roles = null };
        Assert.True(await sync.PullAsync(db, default));
        Assert.Equal(known, player.LuckPermsRolesJson);
        Assert.Equal(knownAt, player.LuckPermsRolesUpdatedUnixMs);
        whitelist[0] = whitelist[0] with { Roles = [new("bad name!", "Bad", "#AAAAAA")] };
        Assert.True(await sync.PullAsync(db, default));
        Assert.Equal(known, player.LuckPermsRolesJson);
        whitelist[0] = whitelist[0] with { Roles = [] };
        Assert.True(await sync.PullAsync(db, default));
        Assert.Equal("[]", player.LuckPermsRolesJson);
        Assert.NotNull(player.LuckPermsRolesUpdatedUnixMs);
    }

    [Fact]
    public async Task BanOnlyLuckPermsMembershipIsImportedAndNullDoesNotErase()
    {
        whitelist.Clear();
        bans[0] = bans[0] with { Roles = [new("veteran", "Ветеран", "#112233")] };
        Assert.True(await sync.PullAsync(db, default));
        var player = await db.MinecraftPlayers.SingleAsync();
        Assert.False(player.Whitelisted);
        Assert.Contains("veteran", player.LuckPermsRolesJson!);
        var known = player.LuckPermsRolesJson;
        bans[0] = bans[0] with { Roles = null };
        Assert.True(await sync.PullAsync(db, default));
        Assert.Equal(known, player.LuckPermsRolesJson);
    }


    private async Task Serve()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token);
                using var stream = client.GetStream();
                var auth = await Read(stream);
                Assert.Equal(3, auth.Type); Assert.Equal("testSecret012345", auth.Text);
                await Write(stream, auth.Id, 2, "");
                var command = await Read(stream); commands.Add(command.Text);
                string payload;
                if (command.Text == "ibcraftsync snapshot")
                    payload = corrupt ? "invalid" : JsonSerializer.Serialize(new MinecraftSnapshot(whitelist.ToArray(), bans.ToArray()), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                else if (command.Text == "ibcraftsync whitelist-add FreshNick")
                {
                    whitelist.Add(new(fresh, "FreshNick"));
                    payload = JsonSerializer.Serialize(new MinecraftAction(true, fresh, "FreshNick", true), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                }
                else payload = "{\"ok\":true}";
                var response = "IBCRAFTSYNC1 " + payload; var half = response.Length / 2;
                await Write(stream, command.Id, 0, response[..half]); await Write(stream, command.Id, 0, response[half..]);
                var marker = await Read(stream); Assert.Equal("ibcraftsync marker", marker.Text);
                await Write(stream, marker.Id, 0, "IBCRAFTSYNC1 {\"marker\":true}");
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (SocketException) when (stop.IsCancellationRequested) { }
    }

    private async Task<(int Id, int Type, string Text)> Read(NetworkStream stream)
    {
        var size = new byte[4]; await stream.ReadExactlyAsync(size, stop.Token);
        var data = new byte[BinaryPrimitives.ReadInt32LittleEndian(size)]; await stream.ReadExactlyAsync(data, stop.Token);
        return (BinaryPrimitives.ReadInt32LittleEndian(data), BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)), Encoding.UTF8.GetString(data[8..^2]));
    }
    private async Task Write(NetworkStream stream, int id, int type, string text)
    {
        var data = new byte[14 + Encoding.UTF8.GetByteCount(text)];
        BinaryPrimitives.WriteInt32LittleEndian(data, data.Length - 4); BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), id);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), type); Encoding.UTF8.GetBytes(text, data.AsSpan(12));
        await stream.WriteAsync(data, stop.Token);
    }
    public async Task DisposeAsync()
    {
        stop.Cancel(); listener.Stop(); if (server is not null) await server;
        await db.DisposeAsync(); await connection.DisposeAsync(); stop.Dispose();
    }
}
