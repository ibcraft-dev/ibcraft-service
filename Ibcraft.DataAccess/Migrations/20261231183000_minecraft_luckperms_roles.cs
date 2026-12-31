using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ibcraft.DataAccess.Migrations;

[DbContext(typeof(IbCraftDbContext))]
[Migration("20261231183000_minecraft_luckperms_roles")]
public partial class MinecraftLuckPermsRoles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("LuckPermsRolesJson", "MinecraftPlayers", type: "text", nullable: true);
        migrationBuilder.AddColumn<long>("LuckPermsRolesUpdatedUnixMs", "MinecraftPlayers", type: "bigint", nullable: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("LuckPermsRolesJson", "MinecraftPlayers");
        migrationBuilder.DropColumn("LuckPermsRolesUpdatedUnixMs", "MinecraftPlayers");
    }
}
