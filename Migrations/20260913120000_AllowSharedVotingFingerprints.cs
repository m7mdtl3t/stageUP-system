using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260913120000_AllowSharedVotingFingerprints")]
    public partial class AllowSharedVotingFingerprints : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PollVoters_PollId_VoteFingerprintHash",
                table: "PollVoters");

            migrationBuilder.CreateIndex(
                name: "IX_PollVoters_PollId_VoteFingerprintHash",
                table: "PollVoters",
                columns: new[] { "PollId", "VoteFingerprintHash" },
                filter: "VoteFingerprintHash IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PollVoters_PollId_VoteFingerprintHash",
                table: "PollVoters");

            migrationBuilder.CreateIndex(
                name: "IX_PollVoters_PollId_VoteFingerprintHash",
                table: "PollVoters",
                columns: new[] { "PollId", "VoteFingerprintHash" },
                unique: true,
                filter: "VoteFingerprintHash IS NOT NULL");
        }
    }
}
