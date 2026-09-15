using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260915120000_EnforceOneEntryPerPhonePerEvent")]
    public partial class EnforceOneEntryPerPhonePerEvent : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedPhone",
                table: "Guests",
                type: "TEXT",
                maxLength: 30,
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE Guests
                SET NormalizedPhone =
                    replace(replace(replace(replace(replace(replace(replace(replace(replace(replace(
                    replace(replace(replace(replace(replace(replace(PhoneNumber,
                    '٠','0'),'١','1'),'٢','2'),'٣','3'),'٤','4'),'٥','5'),'٦','6'),'٧','7'),'٨','8'),'٩','9'),
                    ' ',''),'+',''),'-',''),'(',''),')',''),'.','')
                WHERE PhoneNumber IS NOT NULL;

                UPDATE Guests
                SET NormalizedPhone = substr(NormalizedPhone, 3)
                WHERE substr(NormalizedPhone, 1, 2) = '00';

                UPDATE Guests
                SET NormalizedPhone = '2' || NormalizedPhone
                WHERE substr(NormalizedPhone, 1, 1) = '0';

                UPDATE Guests
                SET NormalizedPhone = NULL
                WHERE NormalizedPhone = '';");

            migrationBuilder.CreateIndex(
                name: "IX_Guests_NormalizedPhone",
                table: "Guests",
                column: "NormalizedPhone");

            migrationBuilder.CreateTable(
                name: "GuestPhoneCheckIns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    NormalizedPhone = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    GuestId = table.Column<int>(type: "INTEGER", nullable: false),
                    GuestName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    SeniorId = table.Column<int>(type: "INTEGER", nullable: false),
                    SeniorName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    CheckedInAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestPhoneCheckIns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GuestPhoneCheckIns_EventId_NormalizedPhone",
                table: "GuestPhoneCheckIns",
                columns: new[] { "EventId", "NormalizedPhone" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestPhoneCheckIns_GuestId",
                table: "GuestPhoneCheckIns",
                column: "GuestId");

            // Preserve check-ins made before this update. If the same phone was
            // already checked in more than once, the earliest record owns the claim.
            migrationBuilder.Sql(@"
                INSERT OR IGNORE INTO GuestPhoneCheckIns
                    (EventId, NormalizedPhone, GuestId, GuestName, SeniorId, SeniorName, CheckedInAtUtc)
                SELECT s.EventId, g.NormalizedPhone, g.GuestId, g.Name, g.SeniorId, s.Name,
                       COALESCE(g.AttendanceTime, CURRENT_TIMESTAMP)
                FROM Guests g
                INNER JOIN Seniors s ON s.SeniorId = g.SeniorId
                WHERE g.IsAttended = 1
                  AND s.EventId IS NOT NULL
                  AND g.NormalizedPhone IS NOT NULL
                ORDER BY g.AttendanceTime, g.GuestId;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "GuestPhoneCheckIns");
            migrationBuilder.DropIndex(name: "IX_Guests_NormalizedPhone", table: "Guests");
            migrationBuilder.DropColumn(name: "NormalizedPhone", table: "Guests");
        }
    }
}
