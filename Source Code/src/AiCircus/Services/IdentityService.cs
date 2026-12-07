using AiCircus.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

/// <summary>An identity and, when it is in use, who holds it.</summary>
public record IdentityStatus(Identity Identity, string? Role, string? Project, string? Tool, DateTime? Since,
    DateTime? LastSeen)
{
    public bool InUse => Since is not null;
}

public class IdentityService(IDbContextFactory<CircusDbContext> factory)
{
    public async Task<IReadOnlyList<IdentityStatus>> ListAsync(bool includeArchived = false,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var identities = await db.Identities.AsNoTracking().Where(i => includeArchived || !i.IsArchived)
            .OrderBy(i => i.Name).ToListAsync(ct);
        var active = await db.AgentSessions.AsNoTracking()
            .Where(s => s.IdentityId != null && s.ReleasedAt == null).ToListAsync(ct);
        return identities.Select(identity =>
        {
            var holder = active.FirstOrDefault(s => s.IdentityId == identity.Id);
            return new IdentityStatus(identity, holder?.Role, holder?.ProjectKey, holder?.Tool,
                Utc(holder?.CreatedAt), Utc(holder?.LastSeenAt));
        }).ToList();
    }

    public async Task<Identity?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Identities.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
    }

    /// <summary>Null for an empty name; an unknown name is an error.</summary>
    public async Task<Identity?> FindAsync(string? name, CancellationToken ct = default)
    {
        var wanted = (name ?? "").Trim();
        if (wanted.Length == 0) return null;
        await using var db = await factory.CreateDbContextAsync(ct);
        var identity = await db.Identities.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Name == wanted && !i.IsArchived, ct);
        if (identity is not null) return identity;
        var known = await db.Identities.Where(i => !i.IsArchived).OrderBy(i => i.Name).Select(i => i.Name)
            .Take(50).ToListAsync(ct);
        throw CircusException.NotFound($"There is no agent named '{Text.Cut(wanted, Limits.AgentName)}'. " +
            (known.Count == 0 ? "No agents exist yet; an admin adds them on the portal's /Identities page."
                : $"Available: {string.Join(", ", known)}. An admin adds agents on the portal's /Identities page."));
    }

    /// <summary>Portal only. A null id creates.</summary>
    public async Task<int> SaveAsync(int? id, string? name, string? personality, string? style, string? behavior,
        CancellationToken ct = default)
    {
        var cleanName = (name ?? "").Trim();
        if (cleanName.Length is 0 or > Limits.AgentName || cleanName.Contains('#'))
            throw CircusException.Validation($"A name is 1 to {Limits.AgentName} characters, without '#'.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var identity = id is null
            ? new Identity()
            : await db.Identities.FirstOrDefaultAsync(i => i.Id == id, ct)
              ?? throw CircusException.NotFound("The agent does not exist.");
        if (id is null) db.Identities.Add(identity);
        else if (identity.Name != cleanName && await InUseAsync(db, identity.Id, ct))
            throw CircusException.IdentityInUse("The name cannot change while the agent is in use.");

        identity.Name = cleanName;
        identity.Personality = Field(personality, "personality", Limits.Personality);
        identity.CommunicationStyle = Field(style, "communication style", Limits.CommunicationStyle);
        identity.Behavior = Field(behavior, "behaviour", Limits.Behavior);
        identity.UpdatedAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw CircusException.Validation($"An agent named '{cleanName}' already exists.");
        }
        return identity.Id;
    }

    public async Task SetArchivedAsync(int id, bool archived, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (archived && await InUseAsync(db, id, ct))
            throw CircusException.IdentityInUse("Release the agent before archiving it.");
        await db.Identities.Where(i => i.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.IsArchived, archived), ct);
    }

    /// <summary>The admin's release button.</summary>
    public async Task<bool> ForceReleaseAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        return await db.AgentSessions.Where(s => s.IdentityId == id && s.ReleasedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReleasedAt, now).SetProperty(x => x.ReleaseReason, "admin"), ct) > 0;
    }

    private static Task<bool> InUseAsync(CircusDbContext db, int id, CancellationToken ct) =>
        db.AgentSessions.AnyAsync(s => s.IdentityId == id && s.ReleasedAt == null, ct);

    private static string Field(string? value, string name, int max)
    {
        var clean = (value ?? "").Replace("\r\n", "\n").Trim();
        return clean.Length <= max ? clean : throw CircusException.Validation($"{name} is longer than {max} characters.");
    }

    private static DateTime? Utc(DateTime? value) =>
        value is null ? null : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
}
