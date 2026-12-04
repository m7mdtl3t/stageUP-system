using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VivuqeQRSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddFoodTruck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FoodTruckMealQuestionId",
                table: "Events",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FoodTruckDeliveries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    SeniorId = table.Column<int>(type: "INTEGER", nullable: false),
                    SeniorName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    RequestedMeal = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    DeliveredMeal = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    DeliveredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DeliveredBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    VoidedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    VoidedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    VoidReason = table.Column<string>(type: "TEXT", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodTruckDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FoodTruckDeliveries_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FoodTruckMenuItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    PricePiasters = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodTruckMenuItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FoodTruckMenuItems_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FoodTruckOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CustomerName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PaymentMethod = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ItemsJson = table.Column<string>(type: "TEXT", nullable: false),
                    TotalPiasters = table.Column<int>(type: "INTEGER", nullable: false),
                    OrderedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    OrderedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ReadyAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DeliveredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DeliveredBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodTruckOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FoodTruckOrders_Events_EventId",
                        column: x => x.EventId,
                        principalTable: "Events",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FoodTruckDeliveries_EventId_SeniorId",
                table: "FoodTruckDeliveries",
                columns: new[] { "EventId", "SeniorId" },
                unique: true,
                filter: "VoidedAtUtc IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FoodTruckMenuItems_EventId",
                table: "FoodTruckMenuItems",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_FoodTruckOrders_EventId_Number",
                table: "FoodTruckOrders",
                columns: new[] { "EventId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FoodTruckOrders_EventId_RequestId",
                table: "FoodTruckOrders",
                columns: new[] { "EventId", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FoodTruckDeliveries");

            migrationBuilder.DropTable(
                name: "FoodTruckMenuItems");

            migrationBuilder.DropTable(
                name: "FoodTruckOrders");

            migrationBuilder.DropColumn(
                name: "FoodTruckMealQuestionId",
                table: "Events");
        }
    }
}
