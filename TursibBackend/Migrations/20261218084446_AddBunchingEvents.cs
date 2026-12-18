using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TursibBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddBunchingEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BunchingEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RouteId = table.Column<int>(type: "integer", nullable: false),
                    DirectionId = table.Column<int>(type: "integer", nullable: false),
                    LeaderVehicleId = table.Column<string>(type: "text", nullable: false),
                    FollowerVehicleId = table.Column<string>(type: "text", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MinRatio = table.Column<double>(type: "double precision", nullable: false),
                    MinDistanceM = table.Column<double>(type: "double precision", nullable: false),
                    MaxSeverity = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BunchingEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BunchingEvents_RouteId_StartedAt",
                table: "BunchingEvents",
                columns: new[] { "RouteId", "StartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BunchingEvents");
        }
    }
}
