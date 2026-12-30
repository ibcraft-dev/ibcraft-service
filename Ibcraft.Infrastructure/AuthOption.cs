

namespace Ibcraft.Infrastructure
{
    public class AuthOption
    {
        public const string JwtOptionsKey = "AuthOption";
        public string Issuer { get; set; } = string.Empty;
        public string Audience {  get; set; } = string.Empty;
        public string SecretKey {  get; set; } = string.Empty;
        public int? AccessTokenMinutes { get; set; }
        // Older deployments called this ExpiresHours but always used minutes.
        public int? ExpiresHours { get; set; }
        public int AccessLifetimeMinutes => Math.Clamp(AccessTokenMinutes ?? ExpiresHours ?? 30, 1, 60);
    }
}
