using Ibcraft.Core.Exceptions;

namespace ibcraft.API.Extensions;

public static class ApiSafety
{
    public static IApplicationBuilder UseApiSafety(this IApplicationBuilder app, ISet<string> allowedOrigins)
    {
        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (request.Path.StartsWithSegments("/api"))
            {
                context.Response.Headers.CacheControl = "no-store";
                var origin = request.Headers.Origin.ToString();
                if (!(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) ||
                      HttpMethods.IsOptions(request.Method)) &&
                    origin.Length != 0 && !allowedOrigins.Contains(origin) &&
                    !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }

            try
            {
                await next(context);
            }
            catch (ExternalLoginProviderException) when (!context.Response.HasStarted)
            {
                context.Response.Redirect("/auth/login?error=external_login_failed");
            }
            catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                var (status, message) = error switch
                {
                    LoginFailedException or RefreshTokenException or UnauthorizedAccessException =>
                        (401, "Войдите в аккаунт заново."),
                    RegistrationFailedException or AgeUserFailedException => (400, "Проверьте введённые данные."),
                    UserAlreadyExistsExceptionEmail or UserAlreadyExistsExceptionNikname or QuestionnaireExistsExpression =>
                        (409, "Запись уже существует."),
                    BadHttpRequestException bad => (bad.StatusCode, "Проверьте формат запроса."),
                    _ => (500, "Не удалось выполнить запрос.")
                };
                if (status >= 500)
                    context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("API")
                        .LogError("Request {TraceId} failed ({Type})", context.TraceIdentifier, error.GetType().Name);
                context.Response.StatusCode = status;
                await context.Response.WriteAsJsonAsync(new { message });
            }
        });
    }
}
