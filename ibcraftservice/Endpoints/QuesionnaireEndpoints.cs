
using Ibcraft.Application.Abstracts;
using Ibcraft.Application.Entity;
using Ibcraft.DataAccess;
using ibcraftservice.Core.Quesionnaire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ibcraft.API.Endpoints
{
    public static class QuesionnaireEndpoints
    {
        public static IEndpointRouteBuilder MapQuestionnaireEndpoints(this IEndpointRouteBuilder builder)
        {
            var endpoints = builder.MapGroup("/questionnaire/").RequireAuthorization();

            endpoints.MapPost("create", AddQuesionnaire);
            endpoints.MapGet("getall", GetAll).RequireAuthorization("AdminOnly");
            endpoints.MapGet("{id:guid}/status", Status);
            endpoints.MapGet("{id:guid}/view", GetView);
            endpoints.MapPut("{id:guid}/approved", ApprovedUpdate).RequireAuthorization("AdminOnly");
            endpoints.MapPut("{id:guid}/reject", RejectUpdate).RequireAuthorization("AdminOnly");
            endpoints.MapDelete("{id:guid}/delete", Delete).RequireAuthorization("AdminOnly");

            return builder;
        }

        private static async Task<IResult> AddQuesionnaire(
            [FromBody] QuesionnaireRequest request,
            IQuestionnaireService service,
            HttpContext context,
            UserManager<UserEntity> userManager,
            IbCraftDbContext db)
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var user = string.IsNullOrWhiteSpace(userId) ? null : await userManager.FindByIdAsync(userId);

            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(user.Nikname))
            {
                return Results.BadRequest("Введите Minecraft никнейм перед подачей заявки.");
            }

            await service.AddQuestionnaire(request);

            var applicantName = user.Nikname ?? user.UserName ?? user.Email ?? "Неизвестный игрок";
            var isAutomaticallyRejected = request.Age < 13;
            db.AdminNotifications.Add(new AdminNotificationEntity
            {
                Title = isAutomaticallyRejected ? "Автоматический отказ заявки" : "Новая заявка на проходку",
                Message = isAutomaticallyRejected
                    ? $"Заявка игрока {applicantName} автоматически отклонена: указан возраст {request.Age} лет. Пользователь младше разрешённого возраста."
                    : $"Игрок {applicantName} отправил новую заявку на проходку.",
                Type = isAutomaticallyRejected ? "warning" : "request",
                Link = isAutomaticallyRejected ? "/admin/request#rejected" : "/admin/request#new",
                CreatedAtUtc = DateTime.UtcNow,
                IsRead = false
            });
            await db.SaveChangesAsync();

            return Results.Ok(new { autoRejected = isAutomaticallyRejected });
        }

        // Route id is the applicant's user ID, not an authorization credential.
        private static async Task<bool> CanReadQuestionnaire(Guid id, HttpContext context, UserManager<UserEntity> userManager)
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
                return false;

            if (callerId == id)
                return await userManager.FindByIdAsync(callerId.ToString()) is not null;

            // Read the current role from the database, not a stale or spoofed role claim.
            return await AccountActor.Resolve(context.User, userManager) is not null;
        }

        private static async Task<IResult> GetView(
            [FromRoute] Guid id,
            IQuestionnaireService service,
            HttpContext context,
            UserManager<UserEntity> userManager)
        {
            if (!await CanReadQuestionnaire(id, context, userManager))
                return Results.Forbid();

            var data = await service.GetUserQuestionnaire(id);
            if (data == null) {
                return Results.Ok("Unfiled");
            }

            var user = await userManager.FindByIdAsync(data.UserId.ToString());

            var response = new QuesionnaireResponse(
                data.Id,
                data.UserId,
                user?.Nikname,
                data.Age,
                data.PlayingTime,
                data.AcceptRule,
                data.PlayingServer,
                data.LicenseMinecraft,
                data.BuildingLevel,
                data.AdequacyLevel,
                data.Description,
                data.Status
            ) { MinecraftUsername = user?.Nikname, AvatarIco = user?.UserAvatar };
            return Results.Ok(response);
        }

        private static async Task<IResult> Status(
            [FromRoute] Guid id,
            IQuestionnaireService service,
            HttpContext context,
            UserManager<UserEntity> userManager)
        {
            if (!await CanReadQuestionnaire(id, context, userManager))
                return Results.Forbid();

            var data = await service.GetUserQuestionnaire(id);
            if (data == null) {
                return Results.Ok("Unfiled");
            }

            return Results.Ok(data.Status);
        }

        private static async Task<bool> MayModifyLegacyQuestionnaire(Guid id, IbCraftDbContext db,
            UserManager<UserEntity> users, HttpContext http)
        {
            var actor = await AccountActor.Resolve(http.User, users);
            if (actor is null) return false;
            if (!actor.IsSenior) return true; // Preserve ordinary moderator legacy behavior.
            var targetId = await db.Questions.Where(q => q.Id == id).Select(q => (Guid?)q.UserId).FirstOrDefaultAsync();
            var target = targetId is null ? null : await users.FindByIdAsync(targetId.Value.ToString());
            return target is not null && actor.For(target.Id, await users.GetRolesAsync(target)).CanModerate &&
                !await db.MinecraftPlayers.AnyAsync(p => p.UserId == target.Id && p.IsOperator);
        }

        private static async Task<IResult> Delete([FromRoute] Guid id, IQuestionnaireService service,
            IbCraftDbContext db, UserManager<UserEntity> users, HttpContext http)
        {
            if (!await MayModifyLegacyQuestionnaire(id, db, users, http)) return Results.Forbid();
            await service.Delete(id);
            return Results.Ok();
        }

        private static async Task<IResult> ApprovedUpdate([FromRoute] Guid id, IQuestionnaireService service,
            IbCraftDbContext db, UserManager<UserEntity> users, HttpContext http)
        {
            async Task<IResult> Legacy() => await MayModifyLegacyQuestionnaire(id, db, users, http)
                ? Results.Ok(await service.Approve(id)) : Results.Forbid();
            var sync = http.RequestServices.GetService<MinecraftSync>();
            async Task<bool> Authorize()
            {
                if (string.IsNullOrEmpty(http.Request.Headers.Origin) || http.Request.Headers["X-IBCraft-Panel"] != "minecraft")
                    return false;
                var actor = await AccountActor.Resolve(http.User, users);
                var targetId = await db.Questions.Where(q => q.Id == id).Select(q => (Guid?)q.UserId).FirstOrDefaultAsync();
                var target = targetId is null ? null : await users.FindByIdAsync(targetId.Value.ToString());
                return actor is not null && target is not null &&
                    actor.For(target.Id, await users.GetRolesAsync(target)).CanModerate &&
                    (!actor.IsSenior || !await db.MinecraftPlayers.AnyAsync(p => p.UserId == target.Id && p.IsOperator));
            }
            return sync is null ? await Legacy() : await sync.ApproveAsync(db, id, http.RequestAborted, Legacy, Authorize);
        }

        private static async Task<IResult> RejectUpdate([FromRoute] Guid id, IQuestionnaireService service,
            IbCraftDbContext db, UserManager<UserEntity> users, HttpContext http)
        {
            async Task<IResult> Legacy() => await MayModifyLegacyQuestionnaire(id, db, users, http)
                ? Results.Ok(await service.Reject(id)) : Results.Forbid();
            var sync = http.RequestServices.GetService<MinecraftSync>();
            return sync is null ? await Legacy() : await sync.RejectAsync(db, users, http, id, http.RequestAborted, Legacy);
        }

        private static async Task<IResult> GetAll(
            HttpContext context,
            IQuestionnaireService service,
            UserManager<UserEntity> userManager)
        {
            var quer = await service.GetAllQuestionnaire();
            var userIds = quer.Select(q => q.UserId).ToHashSet();
            var users = await userManager.Users
                .Where(user => userIds.Contains(user.Id))
                .Select(user => new { user.Id, user.Nikname, user.UserAvatar })
                .ToDictionaryAsync(user => user.Id);

            var response = quer.Select(q => new QuesionnaireResponse(
                q.Id, 
                q.UserId,
                users.GetValueOrDefault(q.UserId)?.Nikname,
                q.Age, 
                q.PlayingTime, 
                q.AcceptRule, 
                q.PlayingServer, 
                q.LicenseMinecraft, 
                q.BuildingLevel, 
                q.AdequacyLevel, 
                q.Description, 
                q.Status)
            {
                MinecraftUsername = users.GetValueOrDefault(q.UserId)?.Nikname,
                AvatarIco = users.GetValueOrDefault(q.UserId)?.UserAvatar
            });

            return Results.Ok(response);
        }



    }
}
