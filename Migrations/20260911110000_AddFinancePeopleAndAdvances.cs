using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260911110000_AddFinancePeopleAndAdvances")]
    public partial class AddFinancePeopleAndAdvances : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceContacts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    JobTitle = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    GroupName = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceContacts", x => x.Id);
                });

            migrationBuilder.AddColumn<int>(
                name: "RelatedContactId",
                table: "FinanceTransactions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTransactions_RelatedContactId",
                table: "FinanceTransactions",
                column: "RelatedContactId");

            migrationBuilder.CreateIndex(name: "IX_FinanceContacts_IsActive", table: "FinanceContacts", column: "IsActive");
            migrationBuilder.CreateIndex(name: "IX_FinanceContacts_Name", table: "FinanceContacts", column: "Name");

        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "FinanceContacts");

            migrationBuilder.DropIndex(
                name: "IX_FinanceTransactions_RelatedContactId",
                table: "FinanceTransactions");

            migrationBuilder.DropColumn(
                name: "RelatedContactId",
                table: "FinanceTransactions");

        }
    }
}
