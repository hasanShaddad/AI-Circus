using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class LongerProjectKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => Resize(migrationBuilder, 20);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => Resize(migrationBuilder, 10);

        // Written by hand: SQL Server cannot alter a column while a key or index uses it.
        private static void Resize(MigrationBuilder migrationBuilder, int length)
        {
            migrationBuilder.DropForeignKey(name: "FK_Items_Projects_ProjectKey", table: "Items");
            migrationBuilder.DropIndex(name: "IX_Items_ProjectKey_Type_Seq", table: "Items");
            migrationBuilder.DropPrimaryKey(name: "PK_Projects", table: "Projects");
            migrationBuilder.DropPrimaryKey(name: "PK_NotificationCursors", table: "NotificationCursors");

            foreach (var (table, column) in new[] { ("Projects", "Key"), ("Items", "ProjectKey"), ("NotificationCursors", "Project") })
                migrationBuilder.Sql($"ALTER TABLE [{table}] ALTER COLUMN [{column}] nvarchar({length}) NOT NULL;");

            migrationBuilder.AddPrimaryKey(name: "PK_Projects", table: "Projects", column: "Key");
            migrationBuilder.AddPrimaryKey(name: "PK_NotificationCursors", table: "NotificationCursors",
                columns: new[] { "Name", "Role", "Project" });
            migrationBuilder.CreateIndex(name: "IX_Items_ProjectKey_Type_Seq", table: "Items",
                columns: new[] { "ProjectKey", "Type", "Seq" }, unique: true);
            migrationBuilder.AddForeignKey(name: "FK_Items_Projects_ProjectKey", table: "Items", column: "ProjectKey",
                principalTable: "Projects", principalColumn: "Key", onDelete: ReferentialAction.Restrict);
        }
    }
}
