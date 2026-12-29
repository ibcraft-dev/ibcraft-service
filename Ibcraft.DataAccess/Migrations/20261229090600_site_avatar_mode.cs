using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ibcraft.DataAccess.Migrations;

[DbContext(typeof(IbCraftDbContext))]
[Migration("20261229090600_site_avatar_mode")]
public partial class SiteAvatarMode : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "UseSkinHeads",
            table: "SiteSettings",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "UseSkinHeads", table: "SiteSettings");
    }
}
