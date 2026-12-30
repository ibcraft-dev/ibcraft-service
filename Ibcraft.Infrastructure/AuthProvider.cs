
using Ibcraft.Application.Entity;
using Ibcraft.Application.Abstracts.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Ibcraft.Infrastructure
{
    public class AuthProvider : IAuthProvider
    {
        private readonly AuthOption _authOption;
        private readonly IHttpContextAccessor _httpContextAccessor;

        private readonly TimeProvider _clock;

        public AuthProvider(IOptions<AuthOption> authOption, IHttpContextAccessor httpContextAccessor, TimeProvider? clock = null)
        {
            _clock = clock ?? TimeProvider.System;
            _authOption = authOption.Value;
            _httpContextAccessor = httpContextAccessor;
        }

        public (string jwtToken, DateTime expiresAtUtc) GenerateToken(UserEntity user, IEnumerable<string>? roles = null)
        {
            var signingKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_authOption.SecretKey));

            var credentials = new SigningCredentials(
                signingKey,
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.Nikname ?? ""),
                new Claim("session_version", SessionVersion(user)),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email ?? ""),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())
            };

            foreach (var role in roles ?? [])
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var expires = _clock.GetUtcNow().UtcDateTime.AddMinutes(_authOption.AccessLifetimeMinutes);
            if (user.TokenExpiration is DateTime end && end < expires)
                expires = DateTime.SpecifyKind(end, DateTimeKind.Utc);

            var token = new JwtSecurityToken(
                issuer: _authOption.Issuer,
                audience: _authOption.Audience,
                claims: claims,
                expires: expires,
                signingCredentials: credentials);

            var jwtToken = new JwtSecurityTokenHandler().WriteToken(token);

            return (jwtToken, expires);
        }

        public static string SessionVersion(UserEntity user) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty)));

        public string GenerateRefreshToken()
        {
            var randomNumber = new byte[64];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);
            return Convert.ToBase64String(randomNumber);
        }

        public void WriteAuthTokenAsHttpOnlyCookie(string cookieName, string token, DateTime expiration)
        {
            var httpContext = _httpContextAccessor.HttpContext;

            if (httpContext != null)
            {
                var isHttps = httpContext.Request.IsHttps;

                httpContext.Response.Cookies.Append(cookieName,
                    token, new CookieOptions
                    {
                        HttpOnly = true,
                        Expires = expiration,
                        IsEssential = true,
                        Path = "/",
                        Secure = isHttps,
                        SameSite = isHttps ? SameSiteMode.None : SameSiteMode.Lax
                    });
            } else
            {
                throw new InvalidOperationException("HTTP context is not available.");
            }
        }


    }
}
