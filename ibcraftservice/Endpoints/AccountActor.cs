using System.Security.Claims;
using Ibcraft.Application.Entity;
using Microsoft.AspNetCore.Identity;
using static ibcraft.API.Endpoints.AdminEndpoints;

namespace ibcraft.API.Endpoints;

internal sealed record AccountPermissions(bool CanEdit, bool CanChangeRole, bool CanModerate, bool CanDelete);

internal sealed record AccountActor(Guid Id, bool IsAdmin)
{
    public static async Task<AccountActor?> Resolve(ClaimsPrincipal principal, UserManager<UserEntity> users)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        var actor = await users.FindByIdAsync(id.ToString());
        if (actor is null || await users.IsLockedOutAsync(actor)) return null;

        var roles = await users.GetRolesAsync(actor);
        return HighestRole(roles) switch
        {
            AdminRole => new AccountActor(id, true),
            ModeratorRole => new AccountActor(id, false),
            _ => null
        };
    }

    public static string HighestRole(IList<string> roles) =>
        roles.Contains(AdminRole) ? AdminRole : roles.Contains(ModeratorRole) ? ModeratorRole : UserRole;

    public AccountPermissions For(Guid targetId, IList<string> targetRoles)
    {
        var self = Id == targetId;
        var target = HighestRole(targetRoles);
        var canModerate = !self && (target == UserRole || (IsAdmin && target == ModeratorRole));
        return new AccountPermissions(
            CanEdit: IsAdmin,
            CanChangeRole: !self && IsAdmin,
            CanModerate: canModerate,
            CanDelete: IsAdmin && canModerate);
    }
}
