using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VivuqeQRSystem.Data;

namespace VivuqeQRSystem.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261202130000_AddPollBrowserRestriction")]
public class AddPollBrowserRestriction : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "RestrictToOneVoterPerBrowser",
            table: "Polls",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RestrictToOneVoterPerBrowser", table: "Polls");
    }
}
