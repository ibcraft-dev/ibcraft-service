using System.Net;
using System.Net.Sockets;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Ibcraft.Application.Abstracts;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Interfaces.Repositories;
using Ibcraft.Infrastructure;
using Ibcraft.Application.Entity;
using Ibcraft.Application.Service;
using Ibcraft.Core.Requests;
using Ibcraft.Core.Exceptions;
using Microsoft.Extensions.Configuration;
using Ibcraft.DataAccess;
using Ibcraft.DataAccess.Repositories;
using ibcraft.API.Endpoints;
using ibcraft.API.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using static ibcraft.API.Endpoints.AdminEndpoints;

namespace Ibcraft.Tests;

// Never run Program, migrations, external OAuth or production configuration.
public sealed class AdminApiTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly WebApplication app;
    private readonly string password = Guid.NewGuid().ToString("N") + "aA1!";
    private HttpClient client = null!;
    private const string Api = "/api/admin/";

    public AdminApiTests()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var services = builder.Services;
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddDbContext<IbCraftDbContext>(o => o.UseSqlite(connection));
        services.AddIdentityCore<UserEntity>(o => o.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<IbCraftDbContext>().AddDefaultTokenProviders();
        services.AddSingleton<IAuthProvider, TestTokens>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IQuestionnaireRepository, QuestionnaireRepository>();
        services.AddScoped<IQuestionnaireService, QuestionnaireService>();
        services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuth>("Test", _ => { });
        services.AddAdminAuthorization();
        builder.Configuration["MinecraftStatus:Host"] = "127.0.0.1";
        builder.Configuration["MinecraftStatus:Port"] = "0";
        builder.Configuration["MinecraftRcon:Host"] = "127.0.0.1";
        builder.Configuration["MinecraftRcon:Port"] = "0";
        builder.Configuration["MinecraftRcon:Password"] = password;
        services.AddSingleton<MinecraftStatus>();
        services.AddSingleton<RconCheck>();
        services.AddSingleton<MinecraftSync>();
        app = builder.Build();
        app.UseApiSafety(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "https://app.example.test" });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("/api").MapAdminEndpoints();
        app.MapGroup("/api").MapAuthUserEndpoints();
        app.MapGroup("/api").MapQuestionnaireEndpoints();
        app.MapMinecraftStatus();
        app.MapMinecraftAdmin();
    }

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IbCraftDbContext>().Database.EnsureCreatedAsync();
        await app.StartAsync();
        client = app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task MinecraftPlayerAvatarsRequireVerifiedForeignKeyNotMatchingNickname()
    {
        await Create(AdminRole, true);
        var account = await Create(UserRole);
        var linked = Guid.NewGuid();
        var ghost = Guid.NewGuid();
        const string image = "/static/avatars/test-game-avatar.png";
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
            var user = await db.Users.FindAsync(account.Id);
            user!.UserAvatar = image;
            // Deliberately use the same name for two game identities. Only the FK is proof.
            db.MinecraftPlayers.AddRange(
                new MinecraftPlayerEntity { Uuid = linked, Name = account.Nikname!, UserId = account.Id, Whitelisted = true },
                new MinecraftPlayerEntity { Uuid = ghost, Name = account.Nikname!, Whitelisted = true });
            await db.SaveChangesAsync();
        }
        var result = await client.GetFromJsonAsync<JsonElement>(Api + "minecraft/players");
        var rows = result.GetProperty("players").EnumerateArray().ToArray();
        Assert.Equal(image, rows.Single(x => x.GetProperty("uuid").GetGuid() == linked).GetProperty("avatarIco").GetString());
        Assert.Equal(JsonValueKind.Null, rows.Single(x => x.GetProperty("uuid").GetGuid() == ghost).GetProperty("avatarIco").ValueKind);
    }


    [Theory]
    [InlineData(AdminRole, 200, 200, 200, 200)]
    [InlineData(SeniorModeratorRole, 200, 403, 403, 403)]
    [InlineData(ModeratorRole, 403, 403, 403, 403)]
    [InlineData(UserRole, 403, 403, 403, 403)]
    public async Task GameAccessRoleMatrix(string role, int read, int configure, int probe, int settings)
    {
        await Create(role, true);
        client.DefaultRequestHeaders.Add("Origin", "https://app.example.test");
        client.DefaultRequestHeaders.Add("X-IBCraft-Panel", "minecraft");
        var url = Api + "minecraft";
        var response = await client.GetAsync(url);
        Assert.Equal(read, (int)response.StatusCode);
        if (read == 200)
        {
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(role == AdminRole, json.GetProperty("canConfigure").GetBoolean());
            if (role == SeniorModeratorRole)
            {
                Assert.Equal(JsonValueKind.Null, json.GetProperty("target").ValueKind);
                Assert.Empty(json.GetProperty("targets").EnumerateArray());
            }
        }
        Assert.Equal(read, (int)(await client.GetAsync(url + "/players")).StatusCode);
        Assert.Equal(configure == 200 ? 204 : configure, (int)(await client.PutAsJsonAsync(url, new { enabled = false })).StatusCode);
        Assert.Equal(probe, (int)(await client.PostAsync(url + "/test", null)).StatusCode);
        Assert.Equal(settings, (int)(await client.GetAsync(Api + "settings/social")).StatusCode);
        Assert.Equal(read == 200 ? 503 : 403, (int)(await client.PostAsJsonAsync(url + "/whitelist", new { name = "SyntheticUser" })).StatusCode);
    }

    [Theory]
    [InlineData(AdminRole, 200, 200, 200, 200, 200)]
    [InlineData(SeniorModeratorRole, 200, 403, 403, 200, 403)]
    [InlineData(ModeratorRole, 403, 403, 403, 200, 403)]
    [InlineData(UserRole, 403, 403, 403, 403, 403)]
    public async Task OrdinaryAccountRoleMatrix(string role, int edit, int email, int reset, int ban, int delete)
    {
        await Create(role, true);
        var user = await Create(UserRole);
        var url = Api + "users/" + user.Id;
        Assert.Equal(edit, (int)(await client.PutAsJsonAsync(url, new { nickname = "FreshValidNick", user.Email })).StatusCode);
        Assert.Equal(email, (int)(await client.PutAsJsonAsync(url, new { nickname = "FreshValidNick", email = "changed@example.test" })).StatusCode);
        Assert.Equal(reset, (int)(await client.PatchAsJsonAsync(url + "/password", new { password, confirmPassword = password })).StatusCode);
        Assert.Equal(ban, (int)(await client.PatchAsJsonAsync(url + "/ban", new { isBanned = true })).StatusCode);
        Assert.Equal(ban, (int)(await client.PatchAsJsonAsync(url + "/ban", new { isBanned = false })).StatusCode);
        Assert.Equal(delete, (int)(await client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task SeniorCannotEscalateOrChangeStaffSelfOrOperatorAccount()
    {
        var senior = await Create(SeniorModeratorRole, true);
        var admin = await Create(AdminRole);
        var moderator = await Create(ModeratorRole);
        var otherSenior = await Create(SeniorModeratorRole);
        var op = await Create(UserRole);
        var regular = await Create(UserRole);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
            db.MinecraftPlayers.Add(new MinecraftPlayerEntity { Uuid = Guid.NewGuid(), Name = op.Nikname!, UserId = op.Id, IsOperator = true, Whitelisted = true });
            await db.SaveChangesAsync();
        }
        foreach (var target in new[] { senior, admin, moderator, otherSenior, op })
        {
            var url = Api + "users/" + target.Id;
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, new { nickname = "DeniedNick", target.Email })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(url + "/ban", new { isBanned = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url)).StatusCode);
        }
        foreach (var role in new[] { AdminRole, SeniorModeratorRole, ModeratorRole })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(Api + "users/" + regular.Id,
                new { nickname = regular.Nikname, regular.Email, role })).StatusCode);
        var roles = await client.GetFromJsonAsync<JsonElement[]>(Api + "users?role=SeniorModerator");
        Assert.All(roles!, x => Assert.Equal(SeniorModeratorRole, x.GetProperty("role").GetString()));
        Assert.Contains(roles!, x => x.GetProperty("id").GetGuid() == senior.Id);
    }

    [Fact]
    public async Task AdminCanAssignSeniorAndSeniorCannotRenameBoundGameIdentity()
    {
        await Create(AdminRole, true);
        var senior = await Create(UserRole);
        var ordinary = await Create(UserRole);
        var promoted = await client.PutAsJsonAsync(Api + "users/" + senior.Id,
            new { nickname = senior.Nikname, senior.Email, role = SeniorModeratorRole });
        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
        Assert.Equal(SeniorModeratorRole, (await promoted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("role").GetString());
        client.DefaultRequestHeaders.Remove("TestActor");
        client.DefaultRequestHeaders.Add("TestActor", senior.Id.ToString());
        var q = new QuestionnairePlayerEntity { Id = Guid.NewGuid(), UserId = ordinary.Id, Age = 20, Status = "Approved" };
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
            db.Questions.Add(q); await db.SaveChangesAsync();
        }
        var url = Api + "users/" + ordinary.Id;
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(url, new { nickname = "ApprovedNewNick", ordinary.Email })).StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
            db.MinecraftPlayers.Add(new MinecraftPlayerEntity { Uuid = Guid.NewGuid(), Name = "ApprovedNewNick", UserId = ordinary.Id, Whitelisted = true });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, new { nickname = "WouldLoseUuid", ordinary.Email })).StatusCode);
    }


    [Fact]
    public async Task SeniorCanModerateOrdinaryGhostButNotOperatorOrStaff()
    {
        await Create(SeniorModeratorRole, true);
        var ordinary = await Create(UserRole);
        var staff = await Create(ModeratorRole);
        var ghost = Guid.NewGuid(); var op = Guid.NewGuid(); var privileged = Guid.NewGuid();
        var rows = new List<MinecraftEntry> { new(ghost, ordinary.Nikname!), new(op, "SyntheticOp", true), new(privileged, staff.Nikname!) };
        var bans = new List<MinecraftBan>();
        var requests = new List<string>();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        app.Configuration["MinecraftRcon:Port"] = port.ToString();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
            db.SiteSettings.Add(new SiteSettingsEntity { RconTarget = $"127.0.0.1:{port}" });
            await db.SaveChangesAsync();
        }
        var fake = Task.Run(async () =>
        {
            async Task<(int Id, int Type, string Text)> Read(NetworkStream stream)
            {
                var size = new byte[4]; await stream.ReadExactlyAsync(size, stop.Token);
                var body = new byte[System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(size)];
                await stream.ReadExactlyAsync(body, stop.Token);
                return (System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(body),
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(4)),
                    System.Text.Encoding.UTF8.GetString(body[8..^2]));
            }
            async Task Write(NetworkStream stream, int id, int type, string text)
            {
                var data = new byte[14 + System.Text.Encoding.UTF8.GetByteCount(text)];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data, data.Length - 4);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), id);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), type);
                System.Text.Encoding.UTF8.GetBytes(text, data.AsSpan(12));
                await stream.WriteAsync(data, stop.Token);
            }
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var socket = await listener.AcceptTcpClientAsync(stop.Token);
                    using var stream = socket.GetStream();
                    var auth = await Read(stream);
                    Assert.Equal(password, auth.Text); await Write(stream, auth.Id, 2, "");
                    var command = await Read(stream); requests.Add(command.Text);
                    var args = command.Text.Split(' ');
                    object response = new MinecraftAction(true);
                    switch (args[1])
                    {
                        case "snapshot": response = new MinecraftSnapshot(rows.ToArray(), bans.ToArray()); break;
                        case "whitelist-remove": rows.RemoveAll(x => x.Uuid == Guid.Parse(args[2])); break;
                        case "whitelist-restore": rows.Add(new(Guid.Parse(args[2]), args[3])); break;
                        case "ban": bans.Add(new(Guid.Parse(args[2]), args[3], "Synthetic test", null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())); break;
                        case "unban": bans.RemoveAll(x => x.Uuid == Guid.Parse(args[2])); break;
                        default: Assert.Fail("Unexpected bridge command"); break;
                    }
                    var text = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    await Write(stream, command.Id, 0, "IBCRAFTSYNC1 " + text);
                    var marker = await Read(stream); Assert.Equal("ibcraftsync marker", marker.Text);
                    await Write(stream, marker.Id, 0, "IBCRAFTSYNC1 {\"marker\":true}");
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (SocketException) when (stop.IsCancellationRequested) { }
        });
        try
        {
            client.DefaultRequestHeaders.Add("Origin", "https://app.example.test");
            client.DefaultRequestHeaders.Add("X-IBCraft-Panel", "minecraft");
            var url = Api + "minecraft";
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(url + "/sync", null)).StatusCode);
            var view = await client.GetFromJsonAsync<JsonElement>(url + "/players");
            var players = view.GetProperty("players").EnumerateArray().ToArray();
            Assert.True(players.Single(x => x.GetProperty("uuid").GetGuid() == ghost).GetProperty("canManage").GetBoolean());
            Assert.False(players.Single(x => x.GetProperty("uuid").GetGuid() == op).GetProperty("canManage").GetBoolean());
            Assert.False(players.Single(x => x.GetProperty("uuid").GetGuid() == privileged).GetProperty("canManage").GetBoolean());
            foreach (var denied in new[] { op, privileged })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url + "/whitelist/" + denied)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/players/" + denied + "/ban", new { banned = true })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/players/" + denied + "/bind", new { userId = staff.Id, ownershipVerified = true })).StatusCode);
            }
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url + "/whitelist/" + ghost)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(url + "/whitelist/" + ghost + "/restore", null)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(url + "/players/" + ghost + "/ban", new { banned = true })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(url + "/players/" + ghost + "/ban", new { banned = false })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(url + "/players/" + ghost + "/bind", new { userId = ordinary.Id, ownershipVerified = true })).StatusCode);
            Assert.DoesNotContain(requests, x => !x.EndsWith("snapshot") && (x.Contains(op.ToString()) || x.Contains(privileged.ToString())));
        }
        finally { stop.Cancel(); listener.Stop(); await fake; }
    }


    private async Task<UserEntity> Create(string role, bool signIn = false, DateTime? created = null)
    {
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var id = Guid.NewGuid().ToString("N");
        var user = UserEntityFactory.Create("Player" + id[..5], id + "@example.test");
        if (created.HasValue) user.Created_at = created.Value;
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        foreach (var name in role.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!await roles.RoleExistsAsync(name)) Assert.True((await roles.CreateAsync(new(name))).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, name)).Succeeded);
        }
        if (signIn)
        {
            client.DefaultRequestHeaders.Add("TestActor", user.Id.ToString());
            // The token may still claim Admin after demotion. DB roles take precedence.
            client.DefaultRequestHeaders.Add("TestRole", AdminRole);
        }
        return user;
    }

    private async Task<string> Snapshot(Guid id)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
        return JsonSerializer.Serialize(new
        {
            user, Roles = await db.Roles.OrderBy(r => r.Name).ToListAsync(),
            Members = await db.UserRoles.OrderBy(r => r.UserId).ThenBy(r => r.RoleId).ToListAsync()
        });
    }

    [Theory]
    [InlineData("Admin","self","User",403)]
    [InlineData("Admin","self","Moderator",403)]
    [InlineData("Moderator","self","Admin",403)]
    [InlineData("Moderator","self","User",403)]
    [InlineData("Admin","Admin","Moderator",200)]
    [InlineData("Admin","Moderator","User",200)]
    [InlineData("Admin","User","Admin",200)]
    [InlineData("Admin","","Moderator",200)]
    [InlineData("Admin","User","Other",400)]
    [InlineData("Moderator","Moderator","User",403)]
    [InlineData("Moderator","Admin","User",403)]
    [InlineData("Moderator","User,Admin","User",403)]
    [InlineData("Moderator","User","Moderator",403)]
    [InlineData("Moderator","","Admin",403)]
    [InlineData("Moderator","User"," admin ",403)]
    [InlineData("Moderator","User",null,403)]
    [InlineData("Moderator","self",null,403)]
    [InlineData("Admin","self",null,200)]
    [InlineData("User","User","Admin",403)]
    public async Task RoleMatrix(string actorRole, string targetRole, string? role, int expected)
    {
        var actor = await Create(actorRole, true);
        var target = targetRole == "self" ? actor : await Create(targetRole);
        var original = await Snapshot(target.Id);
        var response = await client.PutAsJsonAsync(Api + "users/" + target.Id, new
        {
            nickname = "NewName", email = "changed@example.test", role, roles = new[] { AdminRole }
        });
        Assert.Equal(expected, (int)response.StatusCode);
        if (!response.IsSuccessStatusCode)
        {
            Assert.True(original == await Snapshot(target.Id), "Denied action changed stored account data");
            return;
        }

        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(role ?? (targetRole == "self" ? actorRole : targetRole), saved.GetProperty("role").GetString());
        Assert.Equal("NewName", saved.GetProperty("minecraftUsername").GetString());
        Assert.Equal("changed@example.test", saved.GetProperty("email").GetString());
        Assert.False(saved.TryGetProperty("emailVerified", out _));
    }

    [Theory]
    [InlineData("Moderator")]
    [InlineData("Admin")]
    [InlineData("User,Moderator")]
    public async Task ModeratorCannotEditPrivilegedAccountsViaOtherRoutes(string role)
    {
        await Create(ModeratorRole, true);
        var target = await Create(role);
        var before = await Snapshot(target.Id);
        var url = Api + "users/" + target.Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(url + "/password",
            new { password, confirmPassword = password })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(url + "/ban", new { isBanned = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, new { nickname = "Changed", email = "changed@example.test" })).StatusCode);
        Assert.True(before == await Snapshot(target.Id));
    }

    [Fact]
    public async Task ModeratorWithStaleUserClaimCanEnterModerateAndProcessApplicationsButCannotManageAccountsOrSettings()
    {
        var moderator = await Create(ModeratorRole, true);
        client.DefaultRequestHeaders.Remove("TestRole");
        client.DefaultRequestHeaders.Add("TestRole", UserRole); // Role assignment happened after login.
        var me = await client.GetFromJsonAsync<JsonElement>(Api + "me");
        Assert.Contains(me.GetProperty("roles").EnumerateArray(), role => role.GetString() == ModeratorRole);

        var target = await Create(UserRole);
        var otherModerator = await Create(ModeratorRole);
        var administrator = await Create(AdminRole);
        var before = await Snapshot(target.Id);
        var url = Api + "users/" + target.Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, new { nickname = "Changed", email = "changed@example.invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, new { nickname = "Changed", email = "changed@example.invalid", role = ModeratorRole })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(url + "/password", new { password, confirmPassword = password })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(before, await Snapshot(target.Id));

        var people = await client.GetFromJsonAsync<JsonElement[]>(Api + "users");
        var permissions = people!.Single(u => u.GetProperty("id").GetGuid() == target.Id).GetProperty("permissions");
        Assert.False(permissions.GetProperty("canEdit").GetBoolean());
        Assert.False(permissions.GetProperty("canChangeRole").GetBoolean());
        Assert.False(permissions.GetProperty("canDelete").GetBoolean());
        Assert.True(permissions.GetProperty("canModerate").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(url + "/ban", new { isBanned = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(url + "/ban", new { isBanned = false })).StatusCode);
        foreach (var privileged in new[] { moderator, otherModerator, administrator })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(Api + "users/" + privileged.Id + "/ban", new { isBanned = true })).StatusCode);

        var settings = Api + "settings/social";
        var publicBefore = await client.GetFromJsonAsync<JsonElement>("/api/site/settings");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(settings)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(settings, new { telegramUrl = "/new", discordUrl = "/new", minecraftVersion = "26.2" })).StatusCode);
        Assert.Equal(publicBefore.ToString(), (await client.GetFromJsonAsync<JsonElement>("/api/site/settings")).ToString());

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var application = new QuestionnairePlayerEntity { Id = Guid.NewGuid(), UserId = target.Id, Age = 19, Status = "Pending", Description = "Synthetic application" };
        db.Questions.Add(application);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/questionnaire/getall")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/questionnaire/" + application.Id + "/approved", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/questionnaire/" + application.Id + "/reject", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Api + "stats")).StatusCode);
    }

    [Fact]
    public async Task ExternalAccountCanReceiveRoleBeforeChoosingNickname()
    {
        await Create(AdminRole, true);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
        var service = new AccountService(new UserRepository(db), new TestTokens(), users);
        var id = Guid.NewGuid().ToString("N");
        await service.LoginWithExternalAsync("Discord", id, null, "Display", null);
        var target = await users.FindByLoginAsync("Discord", id);
        Assert.NotNull(target);
        var response = await client.PutAsJsonAsync(Api + "users/" + target.Id,
            new { nickname = "", target.Email, role = ModeratorRole });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var people = await client.GetFromJsonAsync<JsonElement[]>(Api + "users");
        var saved = people!.Single(u => u.GetProperty("id").GetGuid() == target.Id);
        Assert.Equal(ModeratorRole, saved.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("minecraftUsername").ValueKind);
    }

    [Fact]
    public async Task IdentityFailureRollsBackEarlierWrites()
    {
        await Create(AdminRole, true);
        var target = await Create(ModeratorRole);
        var before = await Snapshot(target.Id);
        // The email is valid, but the default Identity username validator rejects plus-addresses with a space.
        var response = await client.PutAsJsonAsync(Api + "users/" + target.Id,
            new { nickname = "Changed", email = "user!name@example.test", role = AdminRole });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(before == await Snapshot(target.Id));
    }

    [Fact]
    public async Task AdminCliAndPasswordResetPreserveAccountDate()
    {
        var start = DateTime.UtcNow;
        const string email = "cli@example.test";
        Assert.True(await app.TryCreateAdminFromArgsAsync(new[] {
            "--create-admin", "--email", email, "--nickname", "Example", "--password", password
        }));
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
        var admin = await users.FindByEmailAsync(email);
        Assert.NotNull(admin);
        Assert.InRange(admin.Created_at, start, DateTime.UtcNow);
        Assert.True(await users.IsInRoleAsync(admin, AdminRole));

        await Create(AdminRole, true);
        var next = Guid.NewGuid().ToString("N") + "aA1!";
        var result = await client.PatchAsJsonAsync(Api + "users/" + admin.Id + "/password",
            new { password = next, confirmPassword = next });
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Api + "login", new { email, password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Api + "login", new { email, password = next })).StatusCode);
        var people = await client.GetFromJsonAsync<JsonElement[]>(Api + "users");
        var current = people!.Single(u => u.GetProperty("id").GetGuid() == admin.Id);
        Assert.Equal(admin.Created_at, current.GetProperty("createdAt").GetDateTime());
    }

    [Theory]
    [InlineData(2024, 2, 29)]
    [InlineData(2025, 2, 28)]
    [InlineData(2025, 4, 30)]
    [InlineData(2025, 12, 31)]
    public async Task MonthlyStatsUseHalfOpenUtcRange(int year, int month, int length)
    {
        await Create(AdminRole, true);
        var url = Api + $"stats?year={year}&month={month}";
        var empty = await client.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(length, empty.GetProperty("days").GetArrayLength());
        Assert.All(empty.GetProperty("days").EnumerateArray(), d => Assert.Equal(0, d.GetProperty("newRequests").GetInt32()));
        var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddMonths(1);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        foreach (var (time, status) in new[]
        {
            (start.AddSeconds(-1), "Approved"), (start, "Pending"),
            (end.AddSeconds(-2), "Approved"), (end.AddSeconds(-1), "Reject"), (end, "Pending")
        })
        {
            var player = await Create(UserRole);
            db.Questions.Add(new QuestionnairePlayerEntity { UserId = player.Id, CreatedAtUtc = time, Status = status });
        }
        await db.SaveChangesAsync();
        var stats = await client.GetFromJsonAsync<JsonElement>(url);
        var days = stats.GetProperty("days");
        Assert.Equal(1, days[0].GetProperty("newRequests").GetInt32());
        Assert.Equal(2, days[length - 1].GetProperty("newRequests").GetInt32());
        Assert.Equal(1, days[length - 1].GetProperty("approved").GetInt32());
        Assert.Equal(1, days[length - 1].GetProperty("rejected").GetInt32());
        Assert.Equal(3, stats.GetProperty("totals").GetProperty("newRequests").GetInt32());
        Assert.Equal(1, stats.GetProperty("totals").GetProperty("pending").GetInt32());
    }

    [Theory]
    [InlineData(UserRole, false, 403)]
    [InlineData(UserRole, true, 200)]
    [InlineData(ModeratorRole, false, 200)]
    [InlineData(AdminRole, false, 200)]
    public async Task PrivateQuestionnaireReadsRequireOwnerOrActualStaffRole(string role, bool own, int expected)
    {
        var actor = await Create(role, true);
        var target = own ? actor : await Create(UserRole);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        db.Questions.Add(new QuestionnairePlayerEntity
        {
            UserId = target.Id, Age = 19, PlayingTime = "1 year", Status = "Pending",
            Description = "Synthetic private questionnaire", CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var endpoint = "/api/questionnaire/" + target.Id;
        foreach (var suffix in new[] { "/view", "/status" })
        {
            var response = await client.GetAsync(endpoint + suffix);
            Assert.Equal(expected, (int)response.StatusCode);
            if (expected == 403)
                Assert.DoesNotContain("Synthetic private questionnaire", await response.Content.ReadAsStringAsync());
        }
        client.DefaultRequestHeaders.Remove("TestActor");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(endpoint + "/view")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(endpoint + "/status")).StatusCode);
    }

    [Fact]
    public async Task SettingsRoundTripAndValidation()
    {
        var settings = Api + "settings/social";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(settings)).StatusCode);
        await Create(AdminRole, true);
        var valid = new { telegramUrl = "https://example.test/tg", discordUrl = "/discord", minecraftVersion = "26.2" };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(settings, valid)).StatusCode);
        var saved = await client.GetFromJsonAsync<JsonElement>(settings);
        Assert.Equal(valid.telegramUrl, saved.GetProperty("telegramUrl").GetString());
        Assert.Equal(valid.discordUrl, saved.GetProperty("discordUrl").GetString());
        Assert.Equal(valid.minecraftVersion, saved.GetProperty("minecraftVersion").GetString());
        foreach (var invalid in new[] {valid with {minecraftVersion = "bad"}, valid with {telegramUrl = "x"}, valid with {discordUrl = "javascript:void(0)"}})
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(settings, invalid)).StatusCode);
            Assert.Equal(saved.ToString(), (await client.GetFromJsonAsync<JsonElement>(settings)).ToString());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(settings, valid with { minecraftVersion = "1.21.8" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(settings, new { valid.telegramUrl, valid.discordUrl })).StatusCode);
        var publicSettings = await client.GetFromJsonAsync<JsonElement>("/api/site/settings");
        Assert.Equal("1.21.8", publicSettings.GetProperty("minecraftVersion").GetString());
    }

    [Fact]
    public async Task ModpackUrlDefaultsPersistsAndRejectsUnsafeInput()
    {
        var settings = Api + "settings/social";
        var defaultSettings = await client.GetFromJsonAsync<JsonElement>("/api/site/settings");
        Assert.Equal(SiteSettingsEntity.DefaultModpackUrl, defaultSettings.GetProperty("modpackUrl").GetString());
        var valid = new { telegramUrl = "/telegram", discordUrl = "/discord", minecraftVersion = "26.2", modpackUrl = "https://example.test/Игры/IB-Craft%20IV.zip?dl" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(settings, valid)).StatusCode);
        await Create(AdminRole, true);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(settings, valid)).StatusCode);
        var saved = await client.GetFromJsonAsync<JsonElement>(settings);
        Assert.Equal(valid.modpackUrl, saved.GetProperty("modpackUrl").GetString());
        var rejected = new[] { "", "/modpack", "//example.test/file.zip", "javascript:alert(1)", "data:text/html,test", "https://user:pass@example.test/mod.zip", "https://example.test/\\mod.zip", "https://example.test/" + new string('a', 2050) };
        foreach (var url in rejected)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(settings, valid with { modpackUrl = url })).StatusCode);
            Assert.Equal(saved.ToString(), (await client.GetFromJsonAsync<JsonElement>(settings)).ToString());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(settings, new { valid.telegramUrl, valid.discordUrl, valid.minecraftVersion })).StatusCode);
        var publicSettings = await client.GetFromJsonAsync<JsonElement>("/api/site/settings");
        Assert.Equal(valid.modpackUrl, publicSettings.GetProperty("modpackUrl").GetString());
    }

    [Fact]
    public void AdminJsonContractsHaveExplicitConstructors()
    {
        T Read<T>(object body) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(body),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("26.2", Read<SocialSettingsRequest>(new { telegramUrl = "/tg", discordUrl = "/chat", minecraftVersion = "26.2" }).MinecraftVersion);
        Assert.Null(Read<SocialSettingsRequest>(new {telegramUrl = "/tg",discordUrl = "/chat"}).MinecraftVersion);
        Assert.Equal(password, Read<AdminLoginRequest>(new { email = "a@example.test", password }).Password);
        Assert.Equal(password, Read<AdminUpdatePasswordRequest>(new { password, confirmPassword = password }).ConfirmPassword);
        Assert.True(Read<AdminBanUserRequest>(new { isBanned = true }).IsBanned);
        Assert.Null(Read<AdminUpdateUserRequest>(new { nickname = "Player", email = "a@example.test" }).Role);
    }

    [Fact]
    public async Task MissingDatesStayUnknownAndUnconfirmedEmailCanLogIn()
    {
        var admin = await Create(AdminRole, true);
        Assert.False(admin.EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Api + "login", new { admin.Email, password })).StatusCode);
        var missing = await Create(UserRole, created: DateTime.MinValue);
        var people = await client.GetFromJsonAsync<JsonElement[]>(Api + "users");
        var current = people!.Single(p => p.GetProperty("id").GetGuid() == admin.Id);
        Assert.Equal(DateTimeKind.Utc, current.GetProperty("createdAt").GetDateTime().Kind);
        Assert.Equal(admin.Created_at, current.GetProperty("createdAt").GetDateTime());
        Assert.False(current.GetProperty("permissions").GetProperty("canChangeRole").GetBoolean());
        Assert.Equal(JsonValueKind.Null, people!.Single(p => p.GetProperty("id").GetGuid() == missing.Id).GetProperty("createdAt").ValueKind);
    }

    [Fact]
    public async Task RegistrationAndOAuthUseRealUtcTimestamps()
    {
        var start = DateTime.UtcNow;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
        var service = new AccountService(new UserRepository(db), new TestTokens(), users);
        await service.RegisterAsync(new RegisterRequest("Player", password, password, "player@example.test"));
        foreach (var provider in new[] { "Google", "Discord", "Telegram" })
        {
            await service.LoginWithExternalAsync(provider, Guid.NewGuid().ToString("N"), null, "Display", null);
        }
        var records = await db.Users.ToListAsync();
        Assert.Equal(4, records.Count);
        Assert.All(records, u => Assert.InRange(u.Created_at, start, DateTime.UtcNow));
        Assert.All(records.Where(u => u.Nikname != "Player"), u => Assert.Null(u.Nikname));
    }

    [Theory]
    [InlineData("/profile/nickname?returnUrl=%2Fprofile%2Fget-pass", "/profile/nickname?returnUrl=%2Fprofile%2Fget-pass")]
    [InlineData("https://app.example.test/admin/home", "https://app.example.test/admin/home")]
    [InlineData("https://app.example.test.other.test/admin/home", "/admin/home")]
    [InlineData("https://other.test/", "/")]
    [InlineData("//other.test", "/profile")]
    [InlineData("/profile/nickname?returnUrl=https://other.test", "/profile")]
    [InlineData("data:text/plain,test", "/profile")]
    public void ReturnsOnlyAppDestinations(string target, string expected)
    {
        var config = new ConfigurationManager { ["Clientaddress"] = "https://app.example.test/" };
        Assert.Equal(expected, LoginDestination.Resolve(target, config));
    }

    [Fact]
    public async Task ExternalLoginRequiresExistingBindingAndHonorsBan()
    {
        var existing = await Create(AdminRole);
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var accounts = services.GetRequiredService<IAccountService>();
        var users = services.GetRequiredService<UserManager<UserEntity>>();
        var key = Guid.NewGuid().ToString("N");
        Task Login() => accounts.LoginWithExternalAsync("Discord", key, existing.Email, "Test", null);
        await Assert.ThrowsAsync<ExternalLoginProviderException>(Login);
        Assert.Null(await users.FindByLoginAsync("Discord", key));
        var user = (await users.FindByIdAsync(existing.Id.ToString()))!;
        Assert.True((await users.AddLoginAsync(user, new UserLoginInfo("Discord", key, "Discord"))).Succeeded);
        await Login();
        Assert.NotEmpty(user.RefreshToken);
        Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddDays(1))).Succeeded);
        await Assert.ThrowsAsync<ExternalLoginProviderException>(Login);
        await Assert.ThrowsAsync<RefreshTokenException>(() => accounts.RefreshTokenAsync(user.RefreshToken));
        await Assert.ThrowsAsync<LoginFailedException>(() => accounts.LoginAsync(new(user.Nikname!, password)));
    }

    [Fact]
    public async Task RegistrationEnforcesPasswordAndSafeErrors()
    {
        const string email = "fixture@example.test";
        foreach (var input in new[] { new RegisterRequest("Player", "abc", "abc", email),
            new RegisterRequest("Player", password, "mismatch", email) })
        {
            var response = await client.PostAsJsonAsync("/api/auth/register", input);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.DoesNotContain(email, await response.Content.ReadAsStringAsync());
        }
        var ok = new RegisterRequest("Player", password, password, email);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/register", ok)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", ok)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://other.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
    }

    [Fact]
    public void PostgreSqlAvatarMigrationOnlyAddsDefaultedFlag()
    {
        // Generate Npgsql SQL offline. Never connect to PostgreSQL.
        using var db = new IbCraftDbContext(new DbContextOptionsBuilder<IbCraftDbContext>()
            .UseNpgsql().Options);
        var sql = db.GetService<IMigrator>().GenerateScript(
            "20261229032200_site_modpack_url", "20261229090600_site_avatar_mode");
        Assert.Contains("ALTER TABLE \"SiteSettings\" ADD \"UseSkinHeads\" boolean NOT NULL DEFAULT TRUE", sql);
        Assert.DoesNotContain("DROP ", sql);
        Assert.DoesNotContain("AspNetUsers", sql);
    }

    [Fact]
    public async Task AvatarModeIsPublicAndSurvivesOlderSettingsClients()
    {
        const string url = Api + "settings/social";
        const string publicUrl = "/api/site/settings";
        var defaults = await client.GetFromJsonAsync<JsonElement>(publicUrl);
        Assert.True(defaults.GetProperty("useSkinHeads").GetBoolean());
        var custom = new { telegramUrl = "/tg", discordUrl = "/chat", useSkinHeads = false };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(url, custom)).StatusCode);
        await Create(AdminRole, true);
        var changed = await client.PutAsJsonAsync(url, custom);
        changed.EnsureSuccessStatusCode();
        Assert.False((await changed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("useSkinHeads").GetBoolean());
        var legacy = new { custom.telegramUrl, custom.discordUrl, minecraftVersion = "26.2" };
        (await client.PutAsJsonAsync(url, legacy)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url,
            custom with { useSkinHeads = true, telegramUrl = "bad" })).StatusCode);
        foreach (var path in new[] { url, publicUrl })
            Assert.False((await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("useSkinHeads").GetBoolean());
        (await client.PutAsJsonAsync(url, custom with { useSkinHeads = true })).EnsureSuccessStatusCode();
        Assert.True((await client.GetFromJsonAsync<JsonElement>(publicUrl)).GetProperty("useSkinHeads").GetBoolean());
    }

    [Theory]
    [InlineData(ModeratorRole)]
    [InlineData(UserRole)]
    public async Task OnlyAdminCanSetAvatarMode(string role)
    {
        await Create(role, true);
        var response = await client.PutAsJsonAsync(Api + "settings/social",
            new { telegramUrl = "/tg", discordUrl = "/chat", useSkinHeads = false });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/site/settings")).GetProperty("useSkinHeads").GetBoolean());
    }

    private static MultipartFormDataContent AvatarForm()
    {
        var form = new MultipartFormDataContent();
        var gif = new ByteArrayContent(Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw=="));
        gif.Headers.ContentType = new("image/gif");
        form.Add(gif, "file", "pixel.gif");
        return form;
    }

    [Fact]
    public async Task HeadsBlockUploadBeforeBindingAndKeepSavedAvatarAcrossModes()
    {
        var actor = await Create(AdminRole, true);
        const string path = "/static/avatars/previous.png";
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        (await db.Users.FindAsync(actor.Id))!.UserAvatar = path;
        db.Questions.Add(new QuestionnairePlayerEntity
        {
            UserId = actor.Id, Age = 19, PlayingTime = "1 year", Status = "Pending",
            Description = "Test", CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        using var initial = AvatarForm();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/auth/update-avatar", initial)).StatusCode);
        Assert.False(await db.SiteSettings.AnyAsync());

        foreach (var useSkinHeads in new[] { false, true, false })
        {
            (await client.PutAsJsonAsync(Api + "settings/social",
                new { telegramUrl = "/tg", discordUrl = "/chat", useSkinHeads })).EnsureSuccessStatusCode();
            if (useSkinHeads)
            {
                using var denied = AvatarForm();
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/auth/update-avatar", denied)).StatusCode);
            }
            foreach (var endpoint in new[] { "/api/auth/get-me", Api + "me", Api + "users",
                         "/api/questionnaire/getall", "/api/questionnaire/" + actor.Id + "/view" })
            {
                var result = await client.GetFromJsonAsync<JsonElement>(endpoint);
                var item = result.ValueKind == JsonValueKind.Array ? result[0] : result;
                Assert.Equal(actor.Nikname, item.GetProperty("minecraftUsername").GetString());
                Assert.Equal(path, item.GetProperty("avatarIco").GetString());
            }
        }
    }

    [Fact]
    public async Task CustomAvatarUploadStoresOnlyInIsolatedTestFolder()
    {
        await Create(UserRole, true);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        db.SiteSettings.Add(new SiteSettingsEntity { UseSkinHeads = false });
        await db.SaveChangesAsync();
        var env = app.Services.GetRequiredService<IWebHostEnvironment>();
        var original = env.ContentRootPath;
        var folder = Directory.CreateTempSubdirectory("ibcraft-avatar-");
        try
        {
            env.ContentRootPath = folder.FullName;
            using var data = AvatarForm();
            var response = await client.PutAsync("/api/auth/update-avatar", data);
            response.EnsureSuccessStatusCode();
            var path = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarIco").GetString();
            Assert.StartsWith("/static/avatars/", path);
            Assert.Equal(path, (await db.Users.AsNoTracking().SingleAsync()).UserAvatar);
            Assert.Equal(Path.GetFileName(path), Assert.Single(folder.GetFiles("*", SearchOption.AllDirectories)).Name);
        }
        finally
        {
            env.ContentRootPath = original;
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task AvatarRejectsUnexpectedBytesBeforeWriting()
    {
        await Create(UserRole, true);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        db.SiteSettings.Add(new SiteSettingsEntity { UseSkinHeads = false });
        await db.SaveChangesAsync();
        using var data = new MultipartFormDataContent();
        using var body = new ByteArrayContent("invalid image data"u8.ToArray());
        body.Headers.ContentType = new("image/png");
        data.Add(body, "file", "image.png");
        var response = await client.PutAsync("/api/auth/update-avatar", data);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(AvatarFile.TryGetExtension("GIF89a"u8, "image/gif", out var ext));
        Assert.Equal(".gif", ext);
        Assert.False(AvatarFile.TryGetExtension("GIF89a"u8, "image/jpeg", out _));
    }

    [Theory]
    [InlineData("ban")]
    [InlineData("password")]
    public async Task StaffActionsRevokeExistingSessions(string action)
    {
        await Create(AdminRole, true);
        var user = await Create(UserRole);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var target = await db.Users.FindAsync(user.Id);
        target!.RefreshToken = Guid.NewGuid().ToString();
        target.TokenExpiration = DateTime.UtcNow.AddDays(1);
        await db.SaveChangesAsync();
        var previous = AuthProvider.SessionVersion(target);
        var url = Api + "users/" + user.Id + "/" + action;
        var response = action == "ban"
            ? await client.PatchAsJsonAsync(url, new { isBanned = true })
            : await client.PatchAsJsonAsync(url, new { password, confirmPassword = password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await db.Entry(target).ReloadAsync();
        Assert.Empty(target.RefreshToken);
        Assert.Null(target.TokenExpiration);
        Assert.NotEqual(previous, AuthProvider.SessionVersion(target));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealJwtStopsWorkingAfterPasswordResetOrLogout(bool logout)
    {
        var admin = await Create(AdminRole, true);
        var cfg = new ConfigurationManager
        {
            ["AuthOption:SecretKey"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ["AuthOption:Issuer"] = "https://api.example.test",
            ["AuthOption:Audience"] = "https://app.example.test",
            ["AuthOption:ExpiresHours"] = "10"
        };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        var services = builder.Services;
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddDbContext<IbCraftDbContext>(o => o.UseSqlite(connection));
        services.AddIdentityCore<UserEntity>().AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IbCraftDbContext>().AddDefaultTokenProviders();
        services.AddApiAuthentication(cfg);
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthProvider, AuthProvider>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAccountService, AccountService>();
        await using var jwtApp = builder.Build();
        jwtApp.UseAuthentication();
        jwtApp.UseAuthorization();
        jwtApp.MapGroup("/api").MapAdminEndpoints();
        await jwtApp.StartAsync();
        using var http = jwtApp.GetTestClient();
        var login = await http.PostAsJsonAsync(Api + "login", new { admin.Email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookies = login.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]).ToArray();
        Assert.Contains(cookies, c => c.StartsWith("REFRESH_TOKEN="));
        http.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookies));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(Api + "me")).StatusCode);
        var changed = logout
            ? await http.PostAsync(Api + "logout", null)
            : await client.PatchAsJsonAsync(Api + "users/" + admin.Id + "/password",
                new { password, confirmPassword = password });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(Api + "me")).StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesRefreshAndRejectsReplay()
    {
        var user = await Create(UserRole);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Nikname!, password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
        var token = await db.Users.Where(u => u.Id == user.Id).Select(u => u.RefreshToken).SingleAsync();
        Assert.NotEmpty(token);
        client.DefaultRequestHeaders.Add("Cookie", "REFRESH_TOKEN=" + token);
        client.DefaultRequestHeaders.Add("Origin", "https://app.example.test");
        client.DefaultRequestHeaders.Add("X-IBCraft-Refresh", "1");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Theory]
    [InlineData("//host.example.test")]
    [InlineData("/\\host.example.test")]
    [InlineData("https://user@host.example.test")]
    public async Task SocialLinkRejectsAmbiguousAddresses(string telegramUrl)
    {
        await Create(AdminRole, true);
        var response = await client.PutAsJsonAsync(Api + "settings/social",
            new { telegramUrl, discordUrl = "/discord", minecraftVersion = "26.2" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("valid", "online")]
    [InlineData("malformed", "error")]
    [InlineData("oversize", "error")]
    [InlineData("timeout", "offline")]
    [InlineData("refused", "offline")]
    public async Task MinecraftStatusUsesOneBoundedProbe(string sample, string expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        app.Configuration["MinecraftStatus:Port"] = port.ToString();
        if (sample == "refused") listener.Stop();
        var requests = Enumerable.Range(0, 6)
            .Select(_ => client.GetFromJsonAsync<JsonElement>("/api/site/status?host=ignored&port=1")).ToArray();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        if (sample != "refused")
        {
            using var peer = await listener.AcceptTcpClientAsync(limit.Token);
            var stream = peer.GetStream();
            var request = new byte[26];
            await stream.ReadExactlyAsync(request, limit.Token);
            Assert.Equal(23, request[0]);
            Assert.Equal("mc.ibcraft.ru", System.Text.Encoding.ASCII.GetString(request, 8, 13));
            Assert.Equal(new byte[] { 1, 1, 0 }, request[^3..]);
            if (sample == "timeout") await Task.WhenAll(requests).WaitAsync(limit.Token);
            else
            {
                var json = "{\"version\":{\"name\":\"Paper\"},\"players\":{\"online\":0,\"max\":24,\"sample\":[\"hidden\"]}}"u8.ToArray();
                byte[] reply = sample switch
                {
                    "valid" => [(byte)(json.Length + 2), 0, (byte)json.Length, ..json],
                    "oversize" => [255, 255, 127],
                    _ => [4, 0, 2, 91, 93]
                };
                await stream.WriteAsync(reply, limit.Token);
            }
        }
        var results = await Task.WhenAll(requests).WaitAsync(limit.Token);
        var cached = await client.GetFromJsonAsync<JsonElement>("/api/site/status");
        Assert.Equal(expected, cached.GetProperty("status").GetString());
        Assert.Equal(4, cached.EnumerateObject().Count());
        Assert.DoesNotContain("hidden", cached.ToString());
        Assert.All(results, x => Assert.Equal(cached.ToString(), x.ToString()));
        if (sample == "valid")
        {
            Assert.Equal(0, cached.GetProperty("online").GetInt32());
            Assert.Equal(24, cached.GetProperty("max").GetInt32());
            Assert.False(listener.Pending());
        }
        else Assert.Equal(JsonValueKind.Null, cached.GetProperty("online").ValueKind);
    }

    [Theory]
    [InlineData("ok", "authorized")]
    [InlineData("reject", "rejected")]
    [InlineData("invalid", "error")]
    [InlineData("timeout", "offline")]
    public async Task MinecraftAdminOnlyAllowsConfiguredAuthProbe(string scenario, string result)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var target = listener.LocalEndpoint.ToString();
        app.Configuration["MinecraftRcon:Port"] = ((IPEndPoint)listener.LocalEndpoint).Port.ToString();
        const string url = Api + "minecraft";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
        await Create(ModeratorRole, true);
        client.DefaultRequestHeaders.Add("Origin", "https://app.example.test");
        client.DefaultRequestHeaders.Add("X-IBCraft-Panel", "minecraft");
        var settings = new { enabled = true, target };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, settings)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(url + "/test", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url + "/players")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(url + "/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/whitelist", new { name = "Synthetic" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/players/" + Guid.NewGuid() + "/ban", new { banned = true })).StatusCode);
        client.DefaultRequestHeaders.Remove("TestActor");
        client.DefaultRequestHeaders.Remove("TestRole");
        await Create(AdminRole, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, settings with { target = "other:1" })).StatusCode);
        Assert.Equal("disabled", (await (await client.PostAsync(url + "/test", null)).Content
            .ReadFromJsonAsync<JsonElement>()).GetProperty("result").GetString());
        Assert.False(listener.Pending());
        (await client.PutAsJsonAsync(url, settings)).EnsureSuccessStatusCode();
        Assert.DoesNotContain(password, await client.GetStringAsync(url));
        var check = client.PostAsync(url + "/test", null);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var peer = await listener.AcceptTcpClientAsync(limit.Token);
        var request = new byte[14 + password.Length];
        await peer.GetStream().ReadExactlyAsync(request, limit.Token);
        Assert.Equal(3, request[8]);
        Assert.True(request.AsSpan(12, password.Length).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(password)));
        if (scenario != "timeout")
        {
            var response = new byte[14];
            response[0] = scenario == "invalid" ? (byte)1 : (byte)10;
            response[8] = 2;
            BitConverter.GetBytes(scenario == "ok" ? 1 : -1).CopyTo(response, 4);
            await peer.GetStream().WriteAsync(response, limit.Token);
        }
        var body = await (await check.WaitAsync(limit.Token)).Content.ReadAsStringAsync();
        Assert.DoesNotContain(password, body);
        Assert.Equal(result, JsonDocument.Parse(body).RootElement.GetProperty("result").GetString());
        Assert.Contains("wait", await (await client.PostAsync(url + "/test", null)).Content.ReadAsStringAsync());
    }

    private sealed class TestTokens : IAuthProvider
    {
        public (string, DateTime) GenerateToken(UserEntity userEntity, IEnumerable<string>? roles = null) => ("", DateTime.UtcNow);
        public string GenerateRefreshToken() => Guid.NewGuid().ToString();
        public void WriteAuthTokenAsHttpOnlyCookie(string cookieName, string token, DateTime expiration) { }
    }

    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("TestActor", out var actor)) return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity(new[] {
                new Claim(ClaimTypes.NameIdentifier, actor.ToString()),
                new Claim(ClaimTypes.Role, Request.Headers["TestRole"].ToString())
            }, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
