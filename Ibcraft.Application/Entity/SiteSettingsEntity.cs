namespace Ibcraft.Application.Entity;

public class SiteSettingsEntity
{
    public const string DefaultMinecraftVersion = "26.2";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string MinecraftVersion { get; set; } = DefaultMinecraftVersion;
    public string TelegramUrl { get; set; } = "/telegram";
    public string DiscordUrl { get; set; } = "/discord";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
