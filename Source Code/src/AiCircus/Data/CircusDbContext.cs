using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AiCircus.Data;

public class CircusDbContext(DbContextOptions<CircusDbContext> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemVersion> ItemVersions => Set<ItemVersion>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Activity> Activity => Set<Activity>();
    public DbSet<AgentSession> AgentSessions => Set<AgentSession>();
    public DbSet<AgentRead> AgentReads => Set<AgentRead>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Identity> Identities => Set<Identity>();
    public DbSet<AgentRule> AgentRules => Set<AgentRule>();
    public DbSet<RoleRule> RoleRules => Set<RoleRule>();
    public DbSet<ProjectRule> ProjectRules => Set<ProjectRule>();
    public DbSet<NotificationCursor> NotificationCursors => Set<NotificationCursor>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.UseCollation("Latin1_General_100_CI_AS_SC");

        model.Entity<Project>(e =>
        {
            e.ToTable("Projects");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            // "ALL" holds the rules of every project. It is not a project anyone can pick.
            e.HasData(new Project { Key = "DEMO", Name = "Demo" }, new Project { Key = "ALL", Name = "All projects" });
        });

        model.Entity<Item>(e =>
        {
            e.ToTable("Items", t =>
            {
                t.HasCheckConstraint("CK_Items_Type", "[Type] IN (N'Document', N'Rule', N'Decision', N'Note', N'Context', N'Message')");
                // Tells EF not to use OUTPUT on this table.
                t.HasTrigger("TR_Items_RuleTables");
            });
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(32);
            e.Property(x => x.ProjectKey).HasMaxLength(20);
            e.Property(x => x.Type).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Tags).HasMaxLength(400);
            e.Property(x => x.Roles).HasMaxLength(520);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.Property(x => x.CreatedWith).HasMaxLength(64);
            e.Property(x => x.RepliedBy).HasMaxLength(64);
            e.Property(x => x.RepliedAt).HasColumnType("datetime2(3)");
            e.Property(x => x.UpdatedAt).HasColumnType("datetime2(3)");
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasOne<Identity>().WithMany().HasForeignKey(x => x.IdentityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectKey).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Versions).WithOne().HasForeignKey(x => x.ItemKey);
            e.HasMany(x => x.Sections).WithOne().HasForeignKey(x => x.ItemKey);
            e.HasIndex(x => new { x.ProjectKey, x.Type, x.Seq }).IsUnique();
            e.HasIndex(x => x.UpdatedAt).IsDescending();
            e.HasIndex(x => x.CreatedBy);
        });

        model.Entity<AgentRule>(e =>
        {
            e.ToTable("AgentRules");
            e.HasKey(x => x.ItemKey);
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.ProjectKey).HasMaxLength(20);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemKey).IsRequired(false);
            e.HasOne<Identity>().WithMany().HasForeignKey(x => x.IdentityId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<RoleRule>(e =>
        {
            e.ToTable("RoleRules");
            e.HasKey(x => new { x.ItemKey, x.Role });
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.Role).HasMaxLength(50);
            e.Property(x => x.ProjectKey).HasMaxLength(20);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemKey).IsRequired(false);
            e.HasOne<Role>().WithMany().HasForeignKey(x => x.Role).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ProjectRule>(e =>
        {
            e.ToTable("ProjectRules");
            e.HasKey(x => x.ItemKey);
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.ProjectKey).HasMaxLength(20);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemKey).IsRequired(false);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectKey).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ItemVersion>(e =>
        {
            e.ToTable("ItemVersions");
            e.HasKey(x => new { x.ItemKey, x.Version });
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.ChangedBy).HasMaxLength(64);
            e.Property(x => x.ChangedWith).HasMaxLength(64);
            e.Property(x => x.ChangedAt).HasColumnType("datetime2(3)");
        });

        model.Entity<Section>(e =>
        {
            e.ToTable("Sections");
            e.HasKey(x => new { x.ItemKey, x.Order });
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.HeadingPath).HasMaxLength(320);
        });

        model.Entity<AgentSession>(e =>
        {
            e.ToTable("AgentSessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Tool).HasMaxLength(64);
            e.Property(x => x.Role).HasMaxLength(50);
            e.Property(x => x.CreatedAt).HasColumnType("datetime2(3)");
            e.Property(x => x.ProjectKey).HasMaxLength(20);
            e.Property(x => x.LastSeenAt).HasColumnType("datetime2(3)");
            e.Property(x => x.ReleasedAt).HasColumnType("datetime2(3)");
            e.Property(x => x.ReleaseReason).HasMaxLength(20);
            e.HasOne<Identity>().WithMany().HasForeignKey(x => x.IdentityId).OnDelete(DeleteBehavior.Restrict);
            // The database itself keeps two active conversations from holding one identity.
            e.HasIndex(x => x.IdentityId).IsUnique().HasFilter("[ReleasedAt] IS NULL AND [IdentityId] IS NOT NULL");
        });

        model.Entity<Identity>(e =>
        {
            e.ToTable("Identities");
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Personality).HasMaxLength(2000);
            e.Property(x => x.CommunicationStyle).HasMaxLength(1000);
            e.Property(x => x.Behavior).HasMaxLength(2000);
            e.Property(x => x.UpdatedAt).HasColumnType("datetime2(3)");
            e.HasIndex(x => x.Name).IsUnique();
        });

        model.Entity<Role>(e =>
        {
            e.ToTable("Roles");
            e.HasKey(x => x.Name);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.Responsibilities).HasMaxLength(2000);
            e.HasData(new[] { "PO", "BA", "Developer", "Tester", "Tech Lead", "Architect", "PM", "QC Leader" }
                .Select((name, i) => new Role { Name = name, Order = i + 1 }));
        });

        model.Entity<NotificationCursor>(e =>
        {
            e.ToTable("NotificationCursors");
            e.HasKey(x => new { x.Name, x.Role, x.Project });
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Role).HasMaxLength(50);
            e.Property(x => x.Project).HasMaxLength(20);
            e.Property(x => x.SeenUntil).HasColumnType("datetime2(3)");
        });

        model.Entity<NotificationDelivery>(e =>
        {
            e.ToTable("NotificationDeliveries");
            e.HasKey(x => new { x.Name, x.ItemKey, x.Version });
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.DeliveredAt).HasColumnType("datetime2(3)");
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemKey);
            e.HasIndex(x => x.ItemKey);
        });

        model.Entity<AgentRead>(e =>
        {
            e.ToTable("AgentReads");
            e.HasKey(x => new { x.AgentId, x.ItemKey, x.Version, x.Order });
            e.Property(x => x.AgentId).HasMaxLength(64);
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.ReadAt).HasColumnType("datetime2(3)");
            e.HasOne<AgentSession>().WithMany().HasForeignKey(x => x.AgentId);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemKey);
            e.HasIndex(x => x.ItemKey);
        });

        model.Entity<Activity>(e =>
        {
            e.ToTable("Activity");
            e.HasKey(x => x.Id);
            e.Property(x => x.Time).HasColumnType("datetime2(3)");
            e.Property(x => x.User).HasMaxLength(64);
            e.Property(x => x.Agent).HasMaxLength(64);
            e.Property(x => x.Tool).HasMaxLength(32);
            e.Property(x => x.ItemKey).HasMaxLength(32);
            e.Property(x => x.Query).HasMaxLength(500);
            e.Property(x => x.Outcome).HasMaxLength(32);
            e.HasIndex(x => new { x.ItemKey, x.Time });
        });
    }
}

/// <summary>Used by `dotnet ef` only.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CircusDbContext>
{
    public CircusDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<CircusDbContext>()
        .UseSqlServer(@"Server=.\SQLEXPRESS;Database=AiCircus;Integrated Security=True;TrustServerCertificate=True")
        .Options);
}
