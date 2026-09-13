using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260913180000_AddPublicLivePollResults")]
    public partial class AddPublicLivePollResults : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsLiveResultsEnabled",
                table: "Polls",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LiveResultsToken",
                table: "Polls",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Polls_LiveResultsToken",
                table: "Polls",
                column: "LiveResultsToken",
                unique: true,
                filter: "LiveResultsToken IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Polls_LiveResultsToken", table: "Polls");
            migrationBuilder.DropColumn(name: "IsLiveResultsEnabled", table: "Polls");
            migrationBuilder.DropColumn(name: "LiveResultsToken", table: "Polls");
        }
    }
}
