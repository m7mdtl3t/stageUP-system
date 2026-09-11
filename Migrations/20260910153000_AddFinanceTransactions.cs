using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260910153000_AddFinanceTransactions")]
    public partial class AddFinanceTransactions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Type = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TransactionDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    PartyName = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    AccountName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: true),
                    RelatedUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    ReceiptOriginalName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                    ReceiptStoredName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ReceiptContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedByUsername = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedByUsername = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    IsCancelled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CancelledByUsername = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CancellationReason = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTransactions_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FinanceTransactions_Users_RelatedUserId",
                        column: x => x.RelatedUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_Category", table: "FinanceTransactions", column: "Category");
            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_EventId", table: "FinanceTransactions", column: "EventId");
            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_IsCancelled", table: "FinanceTransactions", column: "IsCancelled");
            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_RelatedUserId", table: "FinanceTransactions", column: "RelatedUserId");
            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_TransactionDate", table: "FinanceTransactions", column: "TransactionDate");
            migrationBuilder.CreateIndex(name: "IX_FinanceTransactions_Type", table: "FinanceTransactions", column: "Type");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "FinanceTransactions");
        }
    }
}
