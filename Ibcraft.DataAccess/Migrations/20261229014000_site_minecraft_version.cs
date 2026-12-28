using Ibcraft.DataAccess;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ibcraft.DataAccess.Migrations
{
    [DbContext(typeof(IbCraftDbContext))]
    [Migration("20261229014000_site_minecraft_version")]
    public partial class site_minecraft_version : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MinecraftVersion",
                table: "SiteSettings",
                type: "text",
                nullable: false,
                defaultValue: "26.2");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MinecraftVersion",
                table: "SiteSettings");
        }
    }
}
