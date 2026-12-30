
using System.Security.Claims;
using Ibcraft.Core.Requests;
using Ibcraft.Application.Entity;

namespace Ibcraft.Application.Abstracts.Auth;

public interface IAccountService
{
    Task RegisterAsync(RegisterRequest registerRequest);
    Task LoginAsync(LoginRequest loginRequest);
    Task<IList<string>> StartSessionAsync(UserEntity authenticatedUser);
    Task RefreshTokenAsync(string? refreshToken);
    Task LoginWithGoogleAsync(ClaimsPrincipal? claimsPrincipal);
    Task LoginWithExternalAsync(
        string provider,
        string providerKey,
        string? email,
        string? displayName,
        string? avatarUrl,
        long? telegramAuthDate = null);
}
    
