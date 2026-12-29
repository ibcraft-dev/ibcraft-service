namespace ibcraft.API.Endpoints;

public static class LoginDestination
{
    public static string Resolve(string? target, IConfiguration config)
    {
        const string fallback = "/profile";
        if (string.IsNullOrWhiteSpace(target) || target.Length > 2048 ||
            target.Any(char.IsControl) || target.Contains('\\')) return fallback;

        var origin = "";
        var path = target;
        if (!target.StartsWith('/'))
        {
            if (!Uri.TryCreate(target, UriKind.Absolute, out var url) ||
                url.Scheme is not ("https" or "http") || url.UserInfo.Length != 0 ||
                url.Fragment.Length != 0) return fallback;

            var allowed = config.GetSection("Cors:Origins").Get<string[]>() ?? [];
            var requestedOrigin = url.GetLeftPart(UriPartial.Authority);
            if (allowed.Append(config["Clientaddress"]).Any(x =>
                    string.Equals(x?.Trim().TrimEnd('/'), requestedOrigin, StringComparison.OrdinalIgnoreCase)))
                origin = requestedOrigin;
            // With a same-origin reverse proxy we can always return a local app path.
            path = url.PathAndQuery;
        }

        return path switch
        {
            "/" or "/admin/home" or "/profile" or "/profile/nickname" or "/profile/get-pass" or
            "/profile/nickname?returnUrl=%2Fprofile" or
            "/profile/nickname?returnUrl=%2Fprofile%2Fget-pass" => origin + path,
            _ => fallback
        };
    }
}
