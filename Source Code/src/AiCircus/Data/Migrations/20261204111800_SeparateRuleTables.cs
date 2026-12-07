using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeparateRuleTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AgentRules",
                columns: table => new
                {
                    ItemKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    IdentityId = table.Column<int>(type: "int", nullable: false),
                    ProjectKey = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentRules", x => x.ItemKey);
                    table.ForeignKey(
                        name: "FK_AgentRules_Identities_IdentityId",
                        column: x => x.IdentityId,
                        principalTable: "Identities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AgentRules_Items_ItemKey",
                        column: x => x.ItemKey,
                        principalTable: "Items",
                        principalColumn: "Key");
                });

            migrationBuilder.CreateTable(
                name: "ProjectRules",
                columns: table => new
                {
                    ItemKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ProjectKey = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectRules", x => x.ItemKey);
                    table.ForeignKey(
                        name: "FK_ProjectRules_Items_ItemKey",
                        column: x => x.ItemKey,
                        principalTable: "Items",
                        principalColumn: "Key");
                    table.ForeignKey(
                        name: "FK_ProjectRules_Projects_ProjectKey",
                        column: x => x.ProjectKey,
                        principalTable: "Projects",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoleRules",
                columns: table => new
                {
                    ItemKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ProjectKey = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleRules", x => new { x.ItemKey, x.Role });
                    table.ForeignKey(
                        name: "FK_RoleRules_Items_ItemKey",
                        column: x => x.ItemKey,
                        principalTable: "Items",
                        principalColumn: "Key");
                    table.ForeignKey(
                        name: "FK_RoleRules_Roles_Role",
                        column: x => x.Role,
                        principalTable: "Roles",
                        principalColumn: "Name",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgentRules_IdentityId",
                table: "AgentRules",
                column: "IdentityId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectRules_ProjectKey",
                table: "ProjectRules",
                column: "ProjectKey");

            migrationBuilder.CreateIndex(
                name: "IX_RoleRules_Role",
                table: "RoleRules",
                column: "Role");

            migrationBuilder.Sql("""
                CREATE TRIGGER TR_Items_RuleTables ON Items AFTER INSERT, UPDATE AS
                BEGIN
                SET NOCOUNT ON;
                DELETE FROM AgentRules WHERE ItemKey IN (SELECT [Key] FROM inserted);
                DELETE FROM RoleRules WHERE ItemKey IN (SELECT [Key] FROM inserted);
                DELETE FROM ProjectRules WHERE ItemKey IN (SELECT [Key] FROM inserted);
                INSERT INTO AgentRules (ItemKey, IdentityId, ProjectKey)
                    SELECT [Key], IdentityId, ProjectKey FROM inserted
                    WHERE [Type] = N'Rule' AND IsDeleted = 0 AND IdentityId IS NOT NULL;
                INSERT INTO RoleRules (ItemKey, Role, ProjectKey)
                    SELECT i.[Key], r.Name, i.ProjectKey FROM inserted i
                    JOIN Roles r ON CHARINDEX(N';' + r.Name + N';', i.Roles) > 0
                    WHERE i.[Type] = N'Rule' AND i.IsDeleted = 0 AND i.IdentityId IS NULL;
                INSERT INTO ProjectRules (ItemKey, ProjectKey)
                    SELECT [Key], ProjectKey FROM inserted
                    WHERE [Type] = N'Rule' AND IsDeleted = 0 AND IdentityId IS NULL AND Roles = N'';
                END
                """);

            migrationBuilder.Sql("""
                DELETE FROM AgentRules WHERE ItemKey IN (SELECT [Key] FROM Items);
                DELETE FROM RoleRules WHERE ItemKey IN (SELECT [Key] FROM Items);
                DELETE FROM ProjectRules WHERE ItemKey IN (SELECT [Key] FROM Items);
                INSERT INTO AgentRules (ItemKey, IdentityId, ProjectKey)
                    SELECT [Key], IdentityId, ProjectKey FROM Items
                    WHERE [Type] = N'Rule' AND IsDeleted = 0 AND IdentityId IS NOT NULL;
                INSERT INTO RoleRules (ItemKey, Role, ProjectKey)
                    SELECT i.[Key], r.Name, i.ProjectKey FROM Items i
                    JOIN Roles r ON CHARINDEX(N';' + r.Name + N';', i.Roles) > 0
                    WHERE i.[Type] = N'Rule' AND i.IsDeleted = 0 AND i.IdentityId IS NULL;
                INSERT INTO ProjectRules (ItemKey, ProjectKey)
                    SELECT [Key], ProjectKey FROM Items
                    WHERE [Type] = N'Rule' AND IsDeleted = 0 AND IdentityId IS NULL AND Roles = N'';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER TR_Items_RuleTables;");

            migrationBuilder.DropTable(
                name: "AgentRules");

            migrationBuilder.DropTable(
                name: "ProjectRules");

            migrationBuilder.DropTable(
                name: "RoleRules");
        }
    }
}
