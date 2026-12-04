using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    /// <inheritdoc />
    public partial class FoodTruckProductImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasImage",
                table: "FoodTruckMenuItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "FoodTruckMenuImages",
                columns: table => new
                {
                    FoodTruckMenuItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodTruckMenuImages", x => x.FoodTruckMenuItemId);
                    table.ForeignKey(
                        name: "FK_FoodTruckMenuImages_FoodTruckMenuItems_FoodTruckMenuItemId",
                        column: x => x.FoodTruckMenuItemId,
                        principalTable: "FoodTruckMenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FoodTruckMenuImages");

            migrationBuilder.DropColumn(
                name: "HasImage",
                table: "FoodTruckMenuItems");
        }
    }
}
