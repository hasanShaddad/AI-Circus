using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class MessageReplied : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "RepliedAt",
                table: "Items",
                type: "datetime2(3)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RepliedBy",
                table: "Items",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RepliedAt",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "RepliedBy",
                table: "Items");
        }
    }
}
