using System.Security.Claims;
using Ibcraft.Application.Entity;
using Microsoft.AspNetCore.Identity;
using static ibcraft.API.Endpoints.AdminEndpoints;

namespace ibcraft.API.Endpoints;

internal sealed record AccountPermissions(bool CanEdit, bool CanChangeRole, bool CanModerate, bool CanDelete, bool CanResetPassword, bool CanEditEmail);

internal sealed record AccountActor(Guid Id, string Role)
{
    public bool IsAdmin => Role == AdminRole;
    public bool IsSenior => Role == SeniorModeratorRole;
    public bool CanManageGameAccess => IsAdmin || IsSenior;

    public static async Task<AccountActor?> Resolve(ClaimsPrincipal principal, UserManager<UserEntity> users)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        var actor = await users.FindByIdAsync(id.ToString());
        if (actor is null || await users.IsLockedOutAsync(actor)) return null;
        var role = HighestRole(await users.GetRolesAsync(actor));
        return role is AdminRole or SeniorModeratorRole or ModeratorRole ? new AccountActor(id, role) : null;
    }

    public static string HighestRole(IList<string> roles) =>
        roles.Contains(AdminRole) ? AdminRole : roles.Contains(SeniorModeratorRole) ? SeniorModeratorRole :
        roles.Contains(ModeratorRole) ? ModeratorRole : UserRole;

    public AccountPermissions For(Guid targetId, IList<string> targetRoles)
    {
        var self = Id == targetId;
        var target = HighestRole(targetRoles);
        var canModerate = !self && (target == UserRole || (IsAdmin && target is ModeratorRole or SeniorModeratorRole));
        return new AccountPermissions(
            CanEdit: IsAdmin || (IsSenior && canModerate),
            CanChangeRole: !self && IsAdmin,
            CanModerate: canModerate,
            CanDelete: IsAdmin && canModerate,
            CanResetPassword: IsAdmin,
            CanEditEmail: IsAdmin);
    }
}
