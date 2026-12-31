using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ibcraft.Application.Entity;

namespace ibcraft.API.Endpoints;

// LuckPerms game memberships are display metadata, not website authorization.
internal static class MinecraftRoleMirror
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Regex NamePattern = new(@"\A[A-Za-z0-9_.-]{1,64}\z", RegexOptions.CultureInvariant);
    private static readonly Regex ColorPattern = new(@"\A#[0-9a-fA-F]{6}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Formatting = new("§[0-9a-fk-orx]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static MinecraftGroup[]? Normalize(MinecraftGroup[]? roles)
    {
        // Missing/null from old or temporarily unavailable bridge is not a confirmed empty list.
        if (roles == null || roles.Length > 32) return null;
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<MinecraftGroup>(roles.Length);
        foreach (var role in roles)
        {
            if (role == null || string.IsNullOrEmpty(role.Name) || !NamePattern.IsMatch(role.Name))
                return null; // Reject ambiguous partial role metadata, not the whole game snapshot.
            if (string.Equals(role.Name, "default", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(role.Name, "player", StringComparison.OrdinalIgnoreCase)) continue;
            if (!found.Add(role.Name)) continue;
            var label = role.Label is { Length: <= 256 }
                ? new string(Formatting.Replace(role.Label, "").Where(c =>
                    !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim()
                : "";
            if (label.Length == 0 || label.EnumerateRunes().Count() > 64) label = role.Name;
            var color = role.Color != null && ColorPattern.IsMatch(role.Color) ? role.Color.ToUpperInvariant() : null;
            clean.Add(new MinecraftGroup(role.Name, label, color));
        }
        // Preserve bridge ordering (LuckPerms group weight order).
        return clean.ToArray();
    }

    public static void Apply(MinecraftPlayerEntity player, MinecraftGroup[]? roles, long now)
    {
        var normalized = Normalize(roles);
        if (normalized is null) return;
        player.LuckPermsRolesJson = JsonSerializer.Serialize(normalized, Json);
        player.LuckPermsRolesUpdatedUnixMs = now;
    }

    public static MinecraftGroup[]? Read(MinecraftPlayerEntity player)
    {
        if (player.LuckPermsRolesJson is not { Length: > 0 and <= 32768 } json) return null;
        try { return Normalize(JsonSerializer.Deserialize<MinecraftGroup[]>(json, Json)); }
        catch (JsonException) { return null; }
    }
}
