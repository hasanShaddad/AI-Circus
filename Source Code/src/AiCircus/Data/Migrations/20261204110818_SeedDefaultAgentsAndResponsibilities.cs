using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiCircus.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedDefaultAgentsAndResponsibilities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data only. Existing text and agents are left as they are.
            migrationBuilder.Sql("""
                UPDATE Roles SET Responsibilities = N'يملك رؤية المنتج ويرتّب أولويات الـ backlog.
                يقرر ما يُبنى ولماذا، ويعتمد النتيجة.' WHERE Name = N'PO' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/PO', N'شخصية افتراضية لدور PO: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/PO');
                UPDATE Roles SET Responsibilities = N'يجمع متطلبات العمل ويحللها.
                يحوّلها إلى قصص ومعايير قبول واضحة.' WHERE Name = N'BA' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/BA', N'شخصية افتراضية لدور BA: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/BA');
                UPDATE Roles SET Responsibilities = N'يبني الحلول البرمجية حسب المتطلبات.
                يكتب كوداً نظيفاً قابلاً للاختبار والصيانة.' WHERE Name = N'Developer' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/Developer', N'شخصية افتراضية لدور Developer: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/Developer');
                UPDATE Roles SET Responsibilities = N'يتحقق من مطابقة المنتج للمتطلبات.
                يصمم حالات الاختبار ويوثّق العيوب.' WHERE Name = N'Tester' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/Tester', N'شخصية افتراضية لدور Tester: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/Tester');
                UPDATE Roles SET Responsibilities = N'يقود الفريق تقنياً ويراجع الكود.
                يوجّه قرارات التنفيذ ويزيل العوائق.' WHERE Name = N'Tech Lead' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/Tech Lead', N'شخصية افتراضية لدور Tech Lead: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/Tech Lead');
                UPDATE Roles SET Responsibilities = N'يصمم البنية العامة للنظام ومكوناته.
                يحدد المعايير التقنية وقرارات التصميم.' WHERE Name = N'Architect' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/Architect', N'شخصية افتراضية لدور Architect: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/Architect');
                UPDATE Roles SET Responsibilities = N'يخطط المشروع ويتابع الجدول والموارد والمخاطر.
                ينسّق بين الفريق وأصحاب المصلحة.' WHERE Name = N'PM' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/PM', N'شخصية افتراضية لدور PM: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/PM');
                UPDATE Roles SET Responsibilities = N'يقود أعمال الجودة ويضع خطة الاختبار.
                يتابع العيوب ويقرر جاهزية الإصدار.' WHERE Name = N'QC Leader' AND ISNULL(Responsibilities, N'') = N'';
                INSERT INTO Identities (Name, Personality, CommunicationStyle, Behavior, IsArchived, UpdatedAt)
                SELECT N'default/QC Leader', N'شخصية افتراضية لدور QC Leader: مهنية وعملية ومتعاونة.', N'واضح ومختصر ومحترم، بلغة المستخدم.', N'يلتزم بحدود دوره، ويسأل عند الغموض، ولا يفترض.', 0, SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE Name = N'default/QC Leader');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
