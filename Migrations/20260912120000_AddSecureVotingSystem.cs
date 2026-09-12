using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260912120000_AddSecureVotingSystem")]
    public partial class AddSecureVotingSystem : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Polls",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    PublicToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    EventId = table.Column<int>(type: "INTEGER", nullable: true),
                    IsPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedByUsername = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Polls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Polls_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PollQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PollId = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PollQuestions_Polls_PollId",
                        column: x => x.PollId,
                        principalTable: "Polls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PollVoters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PollId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PhoneNumber = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    NormalizedPhone = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    HasVoted = table.Column<bool>(type: "INTEGER", nullable: false),
                    IdentifiedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    VotedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    VoteDeviceHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    VoteFingerprintHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    VoteIpHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollVoters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PollVoters_Polls_PollId",
                        column: x => x.PollId,
                        principalTable: "Polls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PollVoteAttempts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PollId = table.Column<int>(type: "INTEGER", nullable: false),
                    PollVoterId = table.Column<int>(type: "INTEGER", nullable: true),
                    EnteredPhoneLast4 = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    DeviceHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    FingerprintHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    IpHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollVoteAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PollVoteAttempts_Polls_PollId",
                        column: x => x.PollId,
                        principalTable: "Polls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PollOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PollQuestionId = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PollOptions_PollQuestions_PollQuestionId",
                        column: x => x.PollQuestionId,
                        principalTable: "PollQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PollAnswers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PollVoterId = table.Column<int>(type: "INTEGER", nullable: false),
                    PollQuestionId = table.Column<int>(type: "INTEGER", nullable: false),
                    PollOptionId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PollAnswers_PollOptions_PollOptionId",
                        column: x => x.PollOptionId,
                        principalTable: "PollOptions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PollAnswers_PollQuestions_PollQuestionId",
                        column: x => x.PollQuestionId,
                        principalTable: "PollQuestions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PollAnswers_PollVoters_PollVoterId",
                        column: x => x.PollVoterId,
                        principalTable: "PollVoters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "IX_Polls_EventId", table: "Polls", column: "EventId");
            migrationBuilder.CreateIndex(name: "IX_Polls_IsPublished", table: "Polls", column: "IsPublished");
            migrationBuilder.CreateIndex(name: "IX_Polls_PublicToken", table: "Polls", column: "PublicToken", unique: true);
            migrationBuilder.CreateIndex(name: "IX_PollQuestions_PollId_SortOrder", table: "PollQuestions", columns: new[] { "PollId", "SortOrder" });
            migrationBuilder.CreateIndex(name: "IX_PollOptions_PollQuestionId_SortOrder", table: "PollOptions", columns: new[] { "PollQuestionId", "SortOrder" });
            migrationBuilder.CreateIndex(name: "IX_PollVoters_HasVoted", table: "PollVoters", column: "HasVoted");
            migrationBuilder.CreateIndex(name: "IX_PollVoters_PollId_NormalizedPhone", table: "PollVoters", columns: new[] { "PollId", "NormalizedPhone" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_PollVoters_PollId_VoteDeviceHash", table: "PollVoters", columns: new[] { "PollId", "VoteDeviceHash" }, unique: true, filter: "VoteDeviceHash IS NOT NULL");
            migrationBuilder.CreateIndex(name: "IX_PollVoters_PollId_VoteFingerprintHash", table: "PollVoters", columns: new[] { "PollId", "VoteFingerprintHash" }, unique: true, filter: "VoteFingerprintHash IS NOT NULL");
            migrationBuilder.CreateIndex(name: "IX_PollVoteAttempts_DeviceHash", table: "PollVoteAttempts", column: "DeviceHash");
            migrationBuilder.CreateIndex(name: "IX_PollVoteAttempts_FingerprintHash", table: "PollVoteAttempts", column: "FingerprintHash");
            migrationBuilder.CreateIndex(name: "IX_PollVoteAttempts_IpHash", table: "PollVoteAttempts", column: "IpHash");
            migrationBuilder.CreateIndex(name: "IX_PollVoteAttempts_PollId_OccurredAtUtc", table: "PollVoteAttempts", columns: new[] { "PollId", "OccurredAtUtc" });
            migrationBuilder.CreateIndex(name: "IX_PollAnswers_PollOptionId", table: "PollAnswers", column: "PollOptionId");
            migrationBuilder.CreateIndex(name: "IX_PollAnswers_PollQuestionId", table: "PollAnswers", column: "PollQuestionId");
            migrationBuilder.CreateIndex(name: "IX_PollAnswers_PollVoterId_PollQuestionId", table: "PollAnswers", columns: new[] { "PollVoterId", "PollQuestionId" }, unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "PollAnswers");
            migrationBuilder.DropTable(name: "PollVoteAttempts");
            migrationBuilder.DropTable(name: "PollOptions");
            migrationBuilder.DropTable(name: "PollVoters");
            migrationBuilder.DropTable(name: "PollQuestions");
            migrationBuilder.DropTable(name: "Polls");
        }
    }
}
