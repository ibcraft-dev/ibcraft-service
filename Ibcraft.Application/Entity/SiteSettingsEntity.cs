namespace Ibcraft.Application.Entity;

public class SiteSettingsEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TelegramUrl { get; set; } = "/telegram";
    public string DiscordUrl { get; set; } = "/discord";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
