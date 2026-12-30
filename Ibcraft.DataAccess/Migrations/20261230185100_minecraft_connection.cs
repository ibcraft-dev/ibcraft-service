using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ibcraft.DataAccess.Migrations;

[DbContext(typeof(IbCraftDbContext))]
[Migration("20261230185100_minecraft_connection")]
public partial class MinecraftConnection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("RconTarget", "SiteSettings", type: "text", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("RconTarget", "SiteSettings");
}
