using System.Security.Cryptography;
using System.Text.Json;
using AiCircus.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

public record IdentityProfile(string Id, string Name, string Personality, string CommunicationStyle, string Behavior);
public record RoleProfile(string Name, string Responsibilities);
public record ProjectProfile(string Key, string Name);

/// <summary>Content is null when the rules did not all fit; the agent reads those with 'get'.</summary>
public record ContextRule(string Key, string Title, string Project, IReadOnlyList<string> Roles, string? ForAgent,
    int Version, int Sections, string? Content);

public record AgentContext(IdentityProfile Identity, RoleProfile Role, ProjectProfile Project,
    IReadOnlyList<ContextRule> Rules, DateTime TakenAt);

public record Registration(string AgentId, string Name, string Role, string Project, AgentContext Context);

/// <summary>
/// One session per conversation: it holds an identity until released, keeps the instructions it was given,
/// and remembers what it has received. It is a tracking label, not authentication.
/// </summary>
public class AgentService(IDbContextFactory<CircusDbContext> factory, RoleService roles, IdentityService identities)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Registration> RegisterAsync(string? name, string? role, string? project, string tool,
        CancellationToken ct = default)
    {
        var identity = await identities.FindAsync(name, ct)
            ?? throw CircusException.Validation("name is required: the name of an agent. Call list_identities.");
        var ownRole = await RequiredRoleAsync(role, ct);
        var ownProject = await RequiredProjectAsync(project, ct);

        var now = DateTime.UtcNow;
        var session = new AgentSession
        {
            Id = $"{identity.Name}#{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}",
            Name = identity.Name, Tool = tool, Role = ownRole, CreatedAt = now, LastSeenAt = now,
            IdentityId = identity.Id, ProjectKey = ownProject.Key
        };
        var context = await BuildContextAsync(identity, ownRole, ownProject, ct);
        session.ContextJson = JsonSerializer.Serialize(context, Json);

        await using var db = await factory.CreateDbContextAsync(ct);
        db.AgentSessions.Add(session);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        // The filtered unique index: someone else holds this identity.
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw CircusException.IdentityInUse(
                $"'{identity.Name}' is in use by another conversation. It is free after that agent releases it, " +
                "or after an admin releases it on the portal's /Identities page.");
        }
        await MarkDeliveredAsync(session, context, ct);
        return new Registration(session.Id, session.Name, session.Role, session.ProjectKey, context);
    }

    /// <summary>A new assignment for the same conversation: another role and, optionally, another project.</summary>
    public async Task<Registration> SetRoleAsync(AgentSession agent, string? role, string? project = null,
        CancellationToken ct = default)
    {
        var ownRole = await RequiredRoleAsync(role, ct);
        var ownProject = await RequiredProjectAsync(string.IsNullOrWhiteSpace(project) ? agent.ProjectKey : project, ct);
        return await AssignAsync(agent, ownRole, ownProject, ct);
    }

    /// <summary>The instructions given at assignment; 'refresh' takes today's.</summary>
    public async Task<Registration> GetContextAsync(AgentSession agent, bool refresh, CancellationToken ct = default)
    {
        if (refresh)
            return await AssignAsync(agent, agent.Role, await RequiredProjectAsync(agent.ProjectKey, ct), ct);
        var context = JsonSerializer.Deserialize<AgentContext>(agent.ContextJson, Json)
            ?? throw CircusException.Validation("This session has no context. Call register_agent.");
        return new Registration(agent.Id, agent.Name, agent.Role, agent.ProjectKey, context);
    }

    public async Task ReleaseAsync(AgentSession agent, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        await db.AgentSessions.Where(s => s.Id == agent.Id && s.ReleasedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReleasedAt, now).SetProperty(x => x.ReleaseReason, "agent"), ct);
    }

    private async Task<Registration> AssignAsync(AgentSession agent, string role, ProjectProfile project,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var identity = await db.Identities.AsNoTracking().FirstOrDefaultAsync(i => i.Id == agent.IdentityId, ct)
            ?? throw CircusException.Validation("This session has no agent identity. Call register_agent.");
        var context = await BuildContextAsync(identity, role, project, ct);
        var json = JsonSerializer.Serialize(context, Json);
        var rows = await db.AgentSessions.Where(s => s.Id == agent.Id && s.ReleasedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Role, role).SetProperty(x => x.ProjectKey, project.Key)
                .SetProperty(x => x.ContextJson, json), ct);
        if (rows == 0) throw CircusException.Released();
        await MarkDeliveredAsync(agent, context, ct);
        return new Registration(agent.Id, identity.Name, role, project.Key, context);
    }

    private async Task<AgentContext> BuildContextAsync(Identity identity, string role, ProjectProfile project,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var responsibilities = await db.Roles.Where(r => r.Name == role).Select(r => r.Responsibilities)
            .FirstOrDefaultAsync(ct) ?? "";

        // Active rules of this project or every project, this role or every role, this agent or every agent.
        var query = db.Items.AsNoTracking().Where(i => i.Type == "Rule" && i.IsActive
            && (i.ProjectKey == project.Key || i.ProjectKey == Scope.AllProjects)
            && (i.IdentityId == null || i.IdentityId == identity.Id));
        var rows = await SearchService.ForRole(query, role)
            .Select(i => new
            {
                i.Key, i.Title, i.ProjectKey, i.Roles, i.IdentityId, i.Version, Sections = i.Sections.Count,
                Content = i.Versions.Where(v => v.Version == i.Version).Select(v => v.Content).FirstOrDefault()
            })
            .ToListAsync(ct);

        var size = 0;
        var rules = rows
            .OrderByDescending(r => r.ProjectKey == Scope.AllProjects).ThenBy(r => r.Key)
            .Select(r =>
            {
                var content = r.Content ?? "";
                var fits = size + content.Length <= Limits.ContextRuleChars;
                if (fits) size += content.Length;
                return new ContextRule(r.Key, r.Title, r.ProjectKey, Text.SplitTags(r.Roles),
                    r.IdentityId is null ? null : identity.Name, r.Version, r.Sections, fits ? content : null);
            }).ToList();

        return new AgentContext(
            new IdentityProfile($"AGT-{identity.Id:000}", identity.Name, identity.Personality,
                identity.CommunicationStyle, identity.Behavior),
            new RoleProfile(role, responsibilities), project, rules, DateTime.UtcNow);
    }

    private async Task MarkDeliveredAsync(AgentSession agent, AgentContext context, CancellationToken ct)
    {
        foreach (var rule in context.Rules.Where(r => r.Content is not null))
            await MarkReadAsync(agent, rule.Key, rule.Version, Enumerable.Range(1, rule.Sections), ct);
    }

    private async Task<string> RequiredRoleAsync(string? role, CancellationToken ct) =>
        await roles.FindAsync(role, ct)
        ?? throw CircusException.Validation($"role is required: {string.Join(", ", await roles.ListAsync(ct))}.");

    private async Task<ProjectProfile> RequiredProjectAsync(string? project, CancellationToken ct)
    {
        var wanted = (project ?? "").Trim();
        if (wanted.Length == 0 || wanted.Equals(Scope.AllProjects, StringComparison.OrdinalIgnoreCase))
            throw CircusException.Validation("project is required: the one project this agent works on. Call list_projects.");
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Projects.Where(p => p.Key == wanted).Select(p => new ProjectProfile(p.Key, p.Name))
                   .FirstOrDefaultAsync(ct)
               ?? throw CircusException.NotFound(
                   $"Project '{Text.Cut(wanted, 20)}' does not exist. Call list_projects. An admin adds projects on the portal's /Projects page.");
    }

    /// <summary>Null when no id was sent. A released id is dead; every use is recorded as activity of the holder.</summary>
    public async Task<AgentSession?> FindAsync(string? agentId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(agentId)) return null;
        var id = agentId.Trim();
        await using var db = await factory.CreateDbContextAsync(ct);
        var session = await db.AgentSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw CircusException.Validation("Unknown agentId. Call register_agent.");
        if (session.ReleasedAt is not null) throw CircusException.Released();
        var now = DateTime.UtcNow;
        await db.AgentSessions.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now), ct);
        return session;
    }

    /// <summary>Records the sections whose content was delivered to this agent.</summary>
    public async Task MarkReadAsync(AgentSession agent, string itemKey, int version, IEnumerable<int> orders,
        CancellationToken ct = default)
    {
        var wanted = orders.Distinct().ToList();
        for (var attempt = 1; wanted.Count > 0; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var known = await db.AgentReads
                .Where(r => r.AgentId == agent.Id && r.ItemKey == itemKey && r.Version == version)
                .Select(r => r.Order).ToListAsync(ct);
            db.AgentReads.AddRange(wanted.Except(known).Select(order => new AgentRead
            {
                AgentId = agent.Id, ItemKey = itemKey, Version = version, Order = order, ReadAt = DateTime.UtcNow
            }));
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            // A parallel call of the same agent wrote one of these rows first.
            catch (DbUpdateException ex) when (attempt < 4 && ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
            }
        }
    }

    /// <summary>
    /// Friendly names of the agents that received content of each item. Writing is not reading: the author of a
    /// version is not listed for it, although it counts as read for 'unreadOnly'.
    /// </summary>
    public async Task<ILookup<string, string>> ReaderNamesAsync(IReadOnlyList<string> keys, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.AgentReads.Where(r => keys.Contains(r.ItemKey))
            .Join(db.AgentSessions, r => r.AgentId, s => s.Id, (r, s) => new { r.ItemKey, r.Version, s.Name })
            .Where(x => !db.ItemVersions.Any(v =>
                v.ItemKey == x.ItemKey && v.Version == x.Version && v.ChangedBy == x.Name))
            .Select(x => new { x.ItemKey, x.Name })
            .Distinct().ToListAsync(ct);
        return rows.OrderBy(r => r.Name).ToLookup(r => r.ItemKey, r => r.Name);
    }
}
