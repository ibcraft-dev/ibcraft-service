
using System.Security.Claims;
using Ibcraft.Application.Abstracts.Auth;
using Ibcraft.Application.Interfaces.Repositories;
using Ibcraft.Application.Entity;
using Microsoft.AspNetCore.Identity;
using Ibcraft.Core.Requests;
using Ibcraft.Core.Exceptions;

namespace Ibcraft.Application.Service
{
    public class AccountService : IAccountService
    {
        private readonly IUserRepository _userRepository;
        private readonly UserManager<UserEntity> _userManager;
        private readonly IAuthProvider _authProvider;


        private readonly TimeProvider _clock;

        public AccountService(IUserRepository userRepository, IAuthProvider authProvider,
            UserManager<UserEntity> userManager, TimeProvider? clock = null)
        {
            _clock = clock ?? TimeProvider.System;
            _userRepository = userRepository;
            _authProvider = authProvider;
            _userManager = userManager;
        }


        public async Task RegisterAsync(RegisterRequest registerRequest)
        {
            if (string.IsNullOrWhiteSpace(registerRequest.Nikname) ||
                !System.Text.RegularExpressions.Regex.IsMatch(registerRequest.Nikname, @"\A[A-Za-z0-9_]{3,16}\z") ||
                string.IsNullOrWhiteSpace(registerRequest.Email) || registerRequest.Email.Length > 254 ||
                string.IsNullOrWhiteSpace(registerRequest.Password) || registerRequest.Password.Length > 256 ||
                registerRequest.Password != registerRequest.ConfirmPassword)
                throw new RegistrationFailedException(["Invalid registration data."]);

            var userNiknameExists = await _userRepository.GetByNikname(registerRequest.Nikname) != null;
            var userEmailExists = await _userManager.FindByEmailAsync(registerRequest.Email) != null;

            if (userNiknameExists)
                throw new UserAlreadyExistsExceptionNikname(registerRequest.Nikname);
            if (userEmailExists)
                throw new UserAlreadyExistsExceptionEmail(registerRequest.Email);

            var user = UserEntityFactory.Create(registerRequest.Nikname, registerRequest.Email);
            var result = await _userManager.CreateAsync(user, registerRequest.Password);
            if (!result.Succeeded)
            {
                 throw new RegistrationFailedException(result.Errors.Select(e => e.Description));
            }
        }

        public async Task LoginAsync(LoginRequest loginRequest)
        {
            var user = await _userRepository.GetByNikname(loginRequest.Nikname);
            if (user == null || await _userManager.IsLockedOutAsync(user) ||
                !await _userManager.CheckPasswordAsync(user, loginRequest.Password))
            {
                throw new LoginFailedException(loginRequest.Nikname);
            }

            await StartSessionAsync(user);
        }

        public async Task RefreshTokenAsync(string? refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken))
            {
                throw new RefreshTokenException("Refresh token is missing.");
            }

            var user = await _userRepository.GetUserByRefreshTokenAsync(refreshToken);

            if (user == null)
            {
                throw new RefreshTokenException("Unable to retrieve user for refresh token");
            }

            if (user.TokenExpiration is not DateTime end || end <= _clock.GetUtcNow().UtcDateTime ||
                await _userManager.IsLockedOutAsync(user))
                throw new RefreshTokenException("Session expired.");

            // Rotation replaces the credential without moving the original deadline.
            await IssueSessionAsync(user, DateTime.SpecifyKind(end, DateTimeKind.Utc));
        }

        public async Task LoginWithGoogleAsync(ClaimsPrincipal? claimsPrincipal)
        {
            if (claimsPrincipal == null)
                throw new ExternalLoginProviderException("Google", "ClaimsPrincipal is null");

            var providerKey = claimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(providerKey))
                throw new ExternalLoginProviderException("Google", "NameIdentifier is null");

            var email = claimsPrincipal.FindFirstValue(ClaimTypes.Email);
            var displayName = claimsPrincipal.FindFirstValue(ClaimTypes.Name);

            await LoginWithExternalAsync("Google", providerKey, email, displayName, null);
        }

        public async Task LoginWithExternalAsync(
            string provider,
            string providerKey,
            string? email,
            string? displayName,
            string? avatarUrl,
            long? telegramAuthDate = null)
        {
            if (string.IsNullOrWhiteSpace(provider))
                throw new ExternalLoginProviderException("External", "Provider is null");

            if (string.IsNullOrWhiteSpace(providerKey))
                throw new ExternalLoginProviderException(provider, "ProviderKey is null");

            var user = await _userManager.FindByLoginAsync(provider, providerKey);

            if (user == null)
            {
                var normalizedEmail = string.IsNullOrWhiteSpace(email)
                    ? $"{provider.ToLowerInvariant()}_{providerKey}@external.ibcraft.local"
                    : email.Trim();

                // Only a stored provider/key pair proves ownership of an existing account.
                if (await _userManager.FindByEmailAsync(normalizedEmail) != null)
                    throw new ExternalLoginProviderException(provider, "Use the original sign-in method.");

                user = new UserEntity
                {
                    Nikname = null,
                    UserName = CreateExternalUserName(provider, providerKey),
                    Email = normalizedEmail
                };
                if (!(await _userManager.CreateAsync(user)).Succeeded)
                    throw new ExternalLoginProviderException(provider, "Unable to create user.");

                var info = new UserLoginInfo(provider, providerKey, provider);

                var addLoginResult = await _userManager.AddLoginAsync(user, info);

                if (!addLoginResult.Succeeded)
                {
                    throw new ExternalLoginProviderException(
                        provider,
                        $"Unable to add external login: {string.Join(", ",
                            addLoginResult.Errors.Select(x => x.Description))}");
                }
            }
            if (await _userManager.IsLockedOutAsync(user))
                throw new ExternalLoginProviderException(provider, "Account unavailable.");

            // Only the signed Telegram widget supplies this timestamp. Identity persists the
            // watermark with its user concurrency check, including across restarts.
            if (provider == "Telegram" && telegramAuthDate is long signedAt)
            {
                const string token = "last-auth-date";
                var previous = await _userManager.GetAuthenticationTokenAsync(user, provider, token);
                if ((long.TryParse(previous, out var last) && signedAt <= last) ||
                    !(await _userManager.SetAuthenticationTokenAsync(user, provider, token,
                        signedAt.ToString(System.Globalization.CultureInfo.InvariantCulture))).Succeeded)
                    throw new ExternalLoginProviderException(provider, "Please sign in again.");
            }

            if (string.IsNullOrWhiteSpace(user.UserAvatar) && !string.IsNullOrWhiteSpace(avatarUrl))
                user.UserAvatar = avatarUrl;

            await StartSessionAsync(user);
        }

        private static string CreateExternalUserName(string provider, string providerKey)
        {
            var safeProvider = new string(provider.Where(char.IsLetterOrDigit).ToArray());
            var safeProviderKey = new string(providerKey.Where(char.IsLetterOrDigit).ToArray());
            var userName = $"{safeProvider}{safeProviderKey}";

            return userName.Length <= UserEntityFactory.MAX_NIKNAME_LENGTH
                ? userName
                : userName[..UserEntityFactory.MAX_NIKNAME_LENGTH];
        }
        
        public Task<IList<string>> StartSessionAsync(UserEntity authenticatedUser) =>
            IssueSessionAsync(authenticatedUser, _clock.GetUtcNow().UtcDateTime.AddDays(7));

        private async Task<IList<string>> IssueSessionAsync(UserEntity user, DateTime end)
        {
            var roles = await _userManager.GetRolesAsync(user);
            user.RefreshToken = _authProvider.GenerateRefreshToken();
            user.TokenExpiration = end;
            var (jwtToken, expirationDateInUtc) = _authProvider.GenerateToken(user, roles);

            // Never send a new cookie if another request won the refresh race.
            if (!(await _userManager.UpdateAsync(user)).Succeeded)
                throw new RefreshTokenException("Session changed.");

            _authProvider.WriteAuthTokenAsHttpOnlyCookie("ACCESS_TOKEN", jwtToken, expirationDateInUtc);
            _authProvider.WriteAuthTokenAsHttpOnlyCookie("REFRESH_TOKEN", user.RefreshToken, end);
            return roles;
        }
    }
}  
