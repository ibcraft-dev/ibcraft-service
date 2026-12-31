using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ibcraft.DataAccess.Migrations;

[DbContext(typeof(IbCraftDbContext))]
[Migration("20261231174100_minecraft_players")]
public partial class MinecraftPlayers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MinecraftPlayers",
            columns: table => new
            {
                Uuid = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: true),
                Whitelisted = table.Column<bool>(type: "boolean", nullable: false),
                IsOperator = table.Column<bool>(type: "boolean", nullable: false),
                BanReason = table.Column<string>(type: "text", nullable: true),
                BanExpiresAtUnixMs = table.Column<long>(type: "bigint", nullable: true),
                BanCreatedAtUnixMs = table.Column<long>(type: "bigint", nullable: true),
                LastSyncedUnixMs = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MinecraftPlayers", x => x.Uuid);
                table.ForeignKey("FK_MinecraftPlayers_AspNetUsers_UserId", x => x.UserId,
                    "AspNetUsers", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_MinecraftPlayers_UserId", "MinecraftPlayers", "UserId", unique: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("MinecraftPlayers");
}
