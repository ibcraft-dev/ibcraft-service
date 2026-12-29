using Ibcraft.DataAccess;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ibcraft.DataAccess.Migrations
{
    [DbContext(typeof(IbCraftDbContext))]
    [Migration("20261229032200_site_modpack_url")]
    public partial class site_modpack_url : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ModpackUrl",
                table: "SiteSettings",
                type: "text",
                nullable: false,
                defaultValue: "https://ibifs.ddns.net/Игры/IB-Craft/IB-Craft%20IV.zip?dl");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ModpackUrl", table: "SiteSettings");
        }
    }
}
