using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class MessageType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Items_Type",
                table: "Items");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Items_Type",
                table: "Items",
                sql: "[Type] IN (N'Document', N'Rule', N'Decision', N'Note', N'Context', N'Message')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Items_Type",
                table: "Items");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Items_Type",
                table: "Items",
                sql: "[Type] IN (N'Document', N'Rule', N'Decision', N'Note', N'Context')");
        }
    }
}
