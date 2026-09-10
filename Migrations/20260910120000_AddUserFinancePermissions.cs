using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260910120000_AddUserFinancePermissions")]
    public partial class AddUserFinancePermissions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CanAddFinance",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CanManageFinance",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CanViewFinance",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "FullName",
                table: "Users",
                type: "TEXT",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("UPDATE Users SET FullName = Username WHERE FullName = '';");
            migrationBuilder.Sql("UPDATE Users SET CanAddFinance = 1, CanViewFinance = 1, CanManageFinance = 1 WHERE Role = 'Admin';");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "CanAddFinance", table: "Users");
            migrationBuilder.DropColumn(name: "CanManageFinance", table: "Users");
            migrationBuilder.DropColumn(name: "CanViewFinance", table: "Users");
            migrationBuilder.DropColumn(name: "FullName", table: "Users");
            migrationBuilder.DropColumn(name: "IsActive", table: "Users");
        }
    }
}
