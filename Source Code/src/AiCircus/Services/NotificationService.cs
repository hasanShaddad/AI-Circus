using AiCircus.Data;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

public record Notification(string Key, string Project, string Type, string Title, IReadOnlyList<string> Roles,
    string Change, string By, DateTime At, string? ForAgent);
public record NotificationList(string Role, IReadOnlyList<Notification> Items, bool HasMore);

public class NotificationService(IDbContextFactory<CircusDbContext> factory)
{
    /// <summary>
    /// What was added or changed for this agent's role since the same name last asked. MCP cannot push,
    /// so the agent pulls. Each call moves the marker past what it returned.
    /// </summary>
    public async Task<NotificationList> PullAsync(AgentSession agent, string? project, CancellationToken ct = default)
    {
        if (agent.Role.Length == 0) throw CircusException.Validation("The agent has no role. Call set_role first.");
        var scope = Text.Cut((project ?? "").Trim(), Limits.ProjectKey);

        await using var db = await factory.CreateDbContextAsync(ct);
        var cursor = await db.NotificationCursors
            .FirstOrDefaultAsync(c => c.Name == agent.Name && c.Role == agent.Role && c.Project == scope, ct);
        var since = cursor?.SeenUntil ?? DateTime.MinValue;

        // Own changes are not news.
        var query = ForRole(db, agent.Role, scope)
            .Where(i => i.UpdatedAt > since && i.IsActive && i.RepliedAt == null
                        && (i.IdentityId == null || i.IdentityId == agent.IdentityId)
                        && !i.Versions.Any(v => v.Version == i.Version && v.ChangedBy == agent.Name));
        var rows = await Project(db, query.OrderBy(i => i.UpdatedAt).ThenBy(i => i.Key).Take(Limits.Notifications + 1))
            .ToListAsync(ct);
        var page = rows.Take(Limits.Notifications).ToList();

        if (page.Count > 0)
        {
            if (cursor is null)
                db.NotificationCursors.Add(cursor = new NotificationCursor
                    { Name = agent.Name, Role = agent.Role, Project = scope });
            cursor.SeenUntil = page[^1].At;

            // The same version can be delivered again under another role or project scope.
            var keys = page.Select(r => r.Key).ToList();
            var known = await db.NotificationDeliveries.Where(d => d.Name == agent.Name && keys.Contains(d.ItemKey))
                .Select(d => new { d.ItemKey, d.Version }).ToListAsync(ct);
            db.NotificationDeliveries.AddRange(page
                .Where(r => !known.Any(k => k.ItemKey == r.Key && k.Version == r.Version))
                .Select(r => new NotificationDelivery
                    { Name = agent.Name, ItemKey = r.Key, Version = r.Version, DeliveredAt = DateTime.UtcNow }));
            await db.SaveChangesAsync(ct);
        }
        return new NotificationList(agent.Role, page.Select(ToNotification).ToList(), rows.Count > page.Count);
    }

    /// <summary>Names that received the headline of each item.</summary>
    public async Task<ILookup<string, string>> NotifiedNamesAsync(IReadOnlyList<string> keys,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.NotificationDeliveries.Where(d => keys.Contains(d.ItemKey))
            .Select(d => new { d.ItemKey, d.Name }).Distinct().ToListAsync(ct);
        return rows.OrderBy(r => r.Name).ToLookup(r => r.ItemKey, r => r.Name);
    }

    /// <summary>The portal's page: newest first, nothing is marked.</summary>
    public async Task<IReadOnlyList<Notification>> LatestAsync(string? role, string? project,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = ForRole(db, role, project?.Trim()).Where(i => i.RepliedAt == null);
        // An item for one agent has no roles; under a role filter it shows only if that agent works in the role:
        // the role of its latest registration, or its own for a never registered "default/<role>".
        if (!string.IsNullOrEmpty(role))
        {
            var defaultName = "default/" + role;
            query = query.Where(i => i.IdentityId == null || i.Roles != "" || db.Identities.Any(a => a.Id == i.IdentityId
                && ((db.AgentSessions.Where(s => s.IdentityId == a.Id).OrderByDescending(s => s.CreatedAt)
                        .Select(s => s.Role).FirstOrDefault() ?? (a.Name == defaultName ? role : "")) == role)));
        }
        query = query.OrderByDescending(i => i.UpdatedAt).ThenBy(i => i.Key).Take(100);
        return (await Project(db, query).ToListAsync(ct)).Select(ToNotification).ToList();
    }

    private static IQueryable<Item> ForRole(CircusDbContext db, string? role, string? project)
    {
        var query = db.Items.AsNoTracking();
        if (!string.IsNullOrEmpty(project))
            query = query.Where(i => i.ProjectKey == project || i.ProjectKey == Scope.AllProjects);
        return SearchService.ForRole(query, role);
    }

    private sealed record Row(string Key, string Project, string Type, string Title, string Roles, int Version,
        string? By, DateTime At, string? ForAgent);

    private static IQueryable<Row> Project(CircusDbContext db, IQueryable<Item> query) => query.Select(i => new Row(
        i.Key, i.ProjectKey, i.Type, i.Title, i.Roles, i.Version,
        i.Versions.Where(v => v.Version == i.Version).Select(v => v.ChangedBy).FirstOrDefault(), i.UpdatedAt,
        db.Identities.Where(a => a.Id == i.IdentityId).Select(a => a.Name).FirstOrDefault()));

    private static Notification ToNotification(Row r) => new(r.Key, r.Project, r.Type, r.Title,
        Text.SplitTags(r.Roles), r.Version == 1 ? "new" : "updated", r.By ?? "",
        DateTime.SpecifyKind(r.At, DateTimeKind.Utc), r.ForAgent);
}
