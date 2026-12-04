using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    /// <inheritdoc />
    public partial class FoodTruckEditableMenu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "FoodTruckMenuItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "StandardName",
                table: "FoodTruckMenuItems",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE FoodTruckMenuItems AS item
                SET StandardName = CASE LOWER(item.Name)
                    WHEN 'hot dog' THEN 'Hot Dog'
                    WHEN 'burger (beef)' THEN 'Burger (Beef)'
                    WHEN 'burger (fried chicken)' THEN 'Burger (Fried Chicken)'
                END
                WHERE LOWER(item.Name) IN ('hot dog', 'burger (beef)', 'burger (fried chicken)')
                  AND item.Id = (
                    SELECT MIN(existing.Id) FROM FoodTruckMenuItems AS existing
                    WHERE existing.EventId = item.EventId AND LOWER(existing.Name) = LOWER(item.Name)
                  );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "FoodTruckMenuItems");

            migrationBuilder.DropColumn(
                name: "StandardName",
                table: "FoodTruckMenuItems");
        }
    }
}
