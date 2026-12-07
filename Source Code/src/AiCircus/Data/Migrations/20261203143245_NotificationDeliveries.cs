using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class NotificationDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NotificationDeliveries",
                columns: table => new
                {
                    Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ItemKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDeliveries", x => new { x.Name, x.ItemKey, x.Version });
                    table.ForeignKey(
                        name: "FK_NotificationDeliveries_Items_ItemKey",
                        column: x => x.ItemKey,
                        principalTable: "Items",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_ItemKey",
                table: "NotificationDeliveries",
                column: "ItemKey");

            // What earlier notification calls already delivered, rebuilt from how far each user has seen.
            migrationBuilder.Sql(@"
INSERT INTO NotificationDeliveries (Name, ItemKey, Version, DeliveredAt)
SELECT c.Name, i.[Key], i.Version, MAX(c.SeenUntil)
FROM NotificationCursors c
JOIN Items i ON (c.Project = N'' OR i.ProjectKey = c.Project)
    AND (i.Roles = N'' OR CHARINDEX(N';' + c.Role + N';', i.Roles) > 0)
    AND i.UpdatedAt <= c.SeenUntil
WHERE NOT EXISTS (SELECT 1 FROM ItemVersions v
    WHERE v.ItemKey = i.[Key] AND v.Version = i.Version AND v.ChangedBy = c.Name)
GROUP BY c.Name, i.[Key], i.Version;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationDeliveries");
        }
    }
}
