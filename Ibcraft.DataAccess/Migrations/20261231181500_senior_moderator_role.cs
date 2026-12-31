using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ibcraft.DataAccess.Migrations;

[DbContext(typeof(IbCraftDbContext))]
[Migration("20261231181500_senior_moderator_role")]
public partial class SeniorModeratorRole : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
            VALUES ('f7ab8c5a-535f-4709-94e3-35ad67816729','SeniorModerator','SENIORMODERATOR','5e295798-d770-47c6-9aa4-68f43553f478')
            ON CONFLICT ("NormalizedName") DO NOTHING;
            """);

    // Never delete a populated staff role and silently revoke or alter account memberships.
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM "AspNetRoles"
            WHERE "Id" = 'f7ab8c5a-535f-4709-94e3-35ad67816729'
              AND NOT EXISTS (SELECT 1 FROM "AspNetUserRoles" WHERE "RoleId" = 'f7ab8c5a-535f-4709-94e3-35ad67816729');
            """);
}
