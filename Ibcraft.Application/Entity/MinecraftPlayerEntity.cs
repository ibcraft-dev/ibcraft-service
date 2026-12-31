namespace Ibcraft.Application.Entity;

// A server identity is not a website login. Unbound rows reserve game identities.
public sealed class MinecraftPlayerEntity
{
    public Guid Uuid { get; set; }
    public string Name { get; set; } = "";
    public Guid? UserId { get; set; }
    public UserEntity? User { get; set; }
    public bool Whitelisted { get; set; }
    public bool IsOperator { get; set; }
    public string? BanReason { get; set; }
    public long? BanExpiresAtUnixMs { get; set; }
    public long? BanCreatedAtUnixMs { get; set; }
    public long LastSyncedUnixMs { get; set; }
    // Null means unknown; "[]" means known no elevated LuckPerms groups.
    public string? LuckPermsRolesJson { get; set; }
    public long? LuckPermsRolesUpdatedUnixMs { get; set; }

    public bool IsBanned(long now) => BanReason is not null &&
        (BanExpiresAtUnixMs is null || BanExpiresAtUnixMs > now);
}
