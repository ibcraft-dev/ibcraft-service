namespace Ibcraft.Application.Entity;

public class SiteSettingsEntity
{
    public const string DefaultMinecraftVersion = "26.2";
    public const string DefaultModpackUrl = "https://ibifs.ddns.net/Игры/IB-Craft/IB-Craft%20IV.zip?dl";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string MinecraftVersion { get; set; } = DefaultMinecraftVersion;
    public string ModpackUrl { get; set; } = DefaultModpackUrl;
    public string TelegramUrl { get; set; } = "/telegram";
    public string DiscordUrl { get; set; } = "/discord";
    public string? RconTarget { get; set; }
    public bool UseSkinHeads { get; set; } = true;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
