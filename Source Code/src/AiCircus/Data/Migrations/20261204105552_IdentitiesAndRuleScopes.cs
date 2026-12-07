using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class IdentitiesAndRuleScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Responsibilities",
                table: "Roles",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "IdentityId",
                table: "Items",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Items",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Items",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ContextJson",
                table: "AgentSessions",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "IdentityId",
                table: "AgentSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastSeenAt",
                table: "AgentSessions",
                type: "datetime2(3)",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "ProjectKey",
                table: "AgentSessions",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ReleaseReason",
                table: "AgentSessions",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReleasedAt",
                table: "AgentSessions",
                type: "datetime2(3)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Identities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Personality = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CommunicationStyle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Behavior = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    IsArchived = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Identities", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Projects",
                columns: new[] { "Key", "Name" },
                values: new object[] { "ALL", "All projects" });

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "Architect",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "BA",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "Developer",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "PM",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "PO",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "QC Leader",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "Tech Lead",
                column: "Responsibilities",
                value: "");

            migrationBuilder.UpdateData(
                table: "Roles",
                keyColumn: "Name",
                keyValue: "Tester",
                column: "Responsibilities",
                value: "");

            // Hand written: every name used so far becomes an agent identity (personality still empty),
            // and conversations from before this change hold nothing.
            migrationBuilder.Sql("""
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT MIN(Name), N'', N'', N'', 0, SYSUTCDATETIME() FROM AgentSessions GROUP BY Name;
                """);
            migrationBuilder.Sql("""
                UPDATE s SET IdentityId = i.Id, LastSeenAt = s.CreatedAt, ReleasedAt = s.CreatedAt,
                             ReleaseReason = N'upgrade'
                FROM AgentSessions s JOIN Identities i ON i.Name = s.Name;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Items_IdentityId",
                table: "Items",
                column: "IdentityId");

            migrationBuilder.CreateIndex(
                name: "IX_AgentSessions_IdentityId",
                table: "AgentSessions",
                column: "IdentityId",
                unique: true,
                filter: "[ReleasedAt] IS NULL AND [IdentityId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Identities_Name",
                table: "Identities",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AgentSessions_Identities_IdentityId",
                table: "AgentSessions",
                column: "IdentityId",
                principalTable: "Identities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Items_Identities_IdentityId",
                table: "Items",
                column: "IdentityId",
                principalTable: "Identities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AgentSessions_Identities_IdentityId",
                table: "AgentSessions");

            migrationBuilder.DropForeignKey(
                name: "FK_Items_Identities_IdentityId",
                table: "Items");

            migrationBuilder.DropTable(
                name: "Identities");

            migrationBuilder.DropIndex(
                name: "IX_Items_IdentityId",
                table: "Items");

            migrationBuilder.DropIndex(
                name: "IX_AgentSessions_IdentityId",
                table: "AgentSessions");

            migrationBuilder.DeleteData(
                table: "Projects",
                keyColumn: "Key",
                keyValue: "ALL");

            migrationBuilder.DropColumn(
                name: "Responsibilities",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "IdentityId",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "ContextJson",
                table: "AgentSessions");

            migrationBuilder.DropColumn(
                name: "IdentityId",
                table: "AgentSessions");

            migrationBuilder.DropColumn(
                name: "LastSeenAt",
                table: "AgentSessions");

            migrationBuilder.DropColumn(
                name: "ProjectKey",
                table: "AgentSessions");

            migrationBuilder.DropColumn(
                name: "ReleaseReason",
                table: "AgentSessions");

            migrationBuilder.DropColumn(
                name: "ReleasedAt",
                table: "AgentSessions");
        }
    }
}
