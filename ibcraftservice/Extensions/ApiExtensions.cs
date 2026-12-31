using Ibcraft.Application.Entity;
using Microsoft.AspNetCore.Identity;
using Ibcraft.DataAccess;
using Ibcraft.Infrastructure;
using ibcraft.API.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace ibcraft.API.Extensions
{
    public static class ApiExtensions
    {

        public static void AddMappedEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGroup("api").MapAuthUserEndpoints();
            app.MapGroup("api").MapAdminEndpoints();
            app.MapGroup("api").MapQuestionnaireEndpoints();
        }

        public static void ApplyMigrations(this WebApplication app)
        {
          using var scope = app.Services.CreateScope();
          var db = scope.ServiceProvider.GetRequiredService<IbCraftDbContext>();
          db.Database.Migrate();        
        }

        public static void AddApiAuthentication(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<AuthOption>(configuration.GetSection(nameof(AuthOption)));

            var jwtOptions = configuration.GetSection(nameof(AuthOption)).Get<AuthOption>();
            var isDevelopment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == Environments.Development;
            var secureCookiePolicy = isDevelopment
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            var oauthSameSite = isDevelopment
                ? SameSiteMode.Lax
                : SameSiteMode.None;

            var authentication = services.AddAuthentication(opt =>
                {
                opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                opt.DefaultSignInScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddCookie("External", options =>
            {
                options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
                options.SlidingExpiration = false;
                options.Cookie.SameSite = oauthSameSite;
                options.Cookie.SecurePolicy = secureCookiePolicy;
            });

            // A disabled external provider must not break authentication for other routes.
            {
                var clientId = configuration["Authentication:Google:ClientId"];
                var clientSecret = configuration["Authentication:Google:ClientSecret"];

                if (!string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret))
                {
                    authentication.AddGoogle(options =>
                    {
                        options.ClientId = clientId;
                        options.ClientSecret = clientSecret;
                        options.SignInScheme = "External";
                        ProfileConnections.Configure(options);

                        options.CorrelationCookie.SameSite = oauthSameSite;
                        options.CorrelationCookie.SecurePolicy = secureCookiePolicy;

                    });
                }
            }

            // A disabled external provider must not break authentication for other routes.
            {
                var clientId = configuration["Authentication:Discord:ClientId"];
                var clientSecret = configuration["Authentication:Discord:ClientSecret"];

                if (!string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret))
                {
                    authentication.AddOAuth("Discord", options =>
                    {
                        options.ClientId = clientId;
                        options.ClientSecret = clientSecret;
                        options.SignInScheme = "External";
                        options.CallbackPath = "/signin-discord";
                        options.AuthorizationEndpoint = "https://discord.com/api/oauth2/authorize";
                        options.TokenEndpoint = "https://discord.com/api/oauth2/token";
                        options.UserInformationEndpoint = "https://discord.com/api/users/@me";
                        options.Scope.Add("identify");
                        options.Scope.Add("email");

                        options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
                        options.ClaimActions.MapJsonKey(ClaimTypes.Name, "username");
                        options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
                        options.ClaimActions.MapJsonKey("urn:discord:avatar", "avatar");
                        options.ClaimActions.MapJsonKey("urn:discord:verified", "verified");

                        options.CorrelationCookie.SameSite = oauthSameSite;
                        options.CorrelationCookie.SecurePolicy = secureCookiePolicy;

                        options.Events = new OAuthEvents
                        {
                            OnCreatingTicket = async context =>
                            {
                                using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", context.AccessToken);

                                using var response = await context.Backchannel.SendAsync(
                                    request,
                                    HttpCompletionOption.ResponseHeadersRead,
                                    context.HttpContext.RequestAborted);

                                response.EnsureSuccessStatusCode();

                                using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(context.HttpContext.RequestAborted));
                                context.RunClaimActions(payload.RootElement);
                            }
                        };
                        ProfileConnections.Configure(options);
                    });
                }
            }

            authentication.AddJwtBearer(options =>
            {
                var jwtOptions = configuration.GetSection(AuthOption.JwtOptionsKey)
                    .Get<AuthOption>() ?? throw new ArgumentException(nameof(AuthOption));

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidAudience = jwtOptions.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey))
                };

                options.Events = new JwtBearerEvents
                {
                    OnChallenge = context =>
                    {
                        // An anonymous header probe should not trigger another request.
                        if (!context.Request.Cookies.ContainsKey("REFRESH_TOKEN"))
                            context.Response.Headers["X-IBCraft-Refresh"] = "none";
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<UserEntity>>();
                        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        var user = Guid.TryParse(id, out var key) ? await users.FindByIdAsync(key.ToString()) : null;
                        if (user == null || await users.IsLockedOutAsync(user) ||
                            context.Principal?.FindFirstValue("session_version") != AuthProvider.SessionVersion(user))
                            context.Fail("Invalid session.");
                    },
                    OnMessageReceived = context =>
                    {
                        context.Token = context.Request.Cookies["ACCESS_TOKEN"];
                        return Task.CompletedTask;
                    }
                };
            });

            
            services.AddAdminAuthorization();
        }

        public static void AddAdminAuthorization(this IServiceCollection services)
        {
            services.AddMemoryCache();
            services.AddAntiforgery();
            services.AddAuthorization(options =>
            {
                // Authorize before the multipart body is buffered. No settings row means heads.
                options.AddPolicy("CustomAvatar", policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(async context =>
                    {
                        if (context.Resource is not HttpContext http || context.User.Identity?.IsAuthenticated != true)
                            return false;
                        var db = http.RequestServices.GetRequiredService<IbCraftDbContext>();
                        var heads = await db.CurrentSiteSettings.Select(s => (bool?)s.UseSkinHeads)
                            .FirstOrDefaultAsync(http.RequestAborted);
                        return heads == false;
                    }));
                options.AddPolicy("AdminOnly", policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(async context =>
                    {
                        if (context.Resource is not HttpContext http) return false;
                        var users = http.RequestServices.GetRequiredService<UserManager<UserEntity>>();
                        return await AccountActor.Resolve(context.User, users) != null;
                    }));
                options.AddPolicy("GameAccessModeration", policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(async context =>
                    {
                        if (context.Resource is not HttpContext http) return false;
                        var users = http.RequestServices.GetRequiredService<UserManager<UserEntity>>();
                        return await AccountActor.Resolve(context.User, users) is { CanManageGameAccess: true };
                    }));
                options.AddPolicy("AdministratorOnly", policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(async context =>
                    {
                        if (context.Resource is not HttpContext http) return false;
                        var users = http.RequestServices.GetRequiredService<UserManager<UserEntity>>();
                        return await AccountActor.Resolve(context.User, users) is { IsAdmin: true };
                    }));
            });
        }
    }
}
