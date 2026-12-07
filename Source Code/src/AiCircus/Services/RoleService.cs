using AiCircus.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

/// <summary>
/// Software roles (PO, Developer, Tester, ...). They classify and filter knowledge; they do not restrict access.
/// An item without roles is meant for everyone.
/// </summary>
public class RoleService(IDbContextFactory<CircusDbContext> factory)
{
    public const string All = "all";

    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Roles.OrderBy(r => r.Order).ThenBy(r => r.Name).Select(r => r.Name).ToListAsync(ct);
    }

    public async Task<Role?> GetAsync(string? name, CancellationToken ct = default)
    {
        var wanted = (name ?? "").Trim();
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Name == wanted, ct);
    }

    public async Task SetResponsibilitiesAsync(string name, string? responsibilities, CancellationToken ct = default)
    {
        var clean = (responsibilities ?? "").Replace("\r\n", "\n").Trim();
        if (clean.Length > Limits.Responsibilities)
            throw CircusException.Validation($"Responsibilities are at most {Limits.Responsibilities} characters.");
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Roles.Where(r => r.Name == name)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Responsibilities, clean), ct) == 0)
            throw CircusException.NotFound("The role does not exist.");
    }

    public async Task<string> AddAsync(string? name, CancellationToken ct = default)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length is 0 or > Limits.RoleName || clean.Contains(';') || clean.Contains(',')
            || clean.Equals(All, StringComparison.OrdinalIgnoreCase))
            throw CircusException.Validation(
                $"A role name is 1 to {Limits.RoleName} characters, without ';' or ',', and not '{All}'.");

        await using var db = await factory.CreateDbContextAsync(ct);
        var count = await db.Roles.CountAsync(ct);
        if (count >= Limits.Roles) throw CircusException.Validation($"At most {Limits.Roles} roles.");
        db.Roles.Add(new Role { Name = clean, Order = count + 1 });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw CircusException.Validation($"Role '{clean}' already exists.");
        }
        return clean;
    }

    /// <summary>The stored spelling of one role; null for no role or "all".</summary>
    public async Task<string?> FindAsync(string? role, CancellationToken ct = default)
    {
        var wanted = (role ?? "").Trim();
        if (wanted.Length == 0 || wanted.Equals(All, StringComparison.OrdinalIgnoreCase)) return null;
        return Canonical(await ListAsync(ct), wanted);
    }

    /// <summary>";Developer;Tester;" or "" for everyone; null when nothing was sent.</summary>
    public async Task<string?> ToStoredAsync(IEnumerable<string>? roles, CancellationToken ct = default)
    {
        if (roles is null) return null;
        var wanted = roles.Select(r => r?.Trim() ?? "").Where(r => r.Length > 0).ToList();
        if (wanted.Count == 0 || wanted.Any(r => r.Equals(All, StringComparison.OrdinalIgnoreCase))) return "";

        var known = await ListAsync(ct);
        var clean = wanted.Select(r => Canonical(known, r)).Distinct().ToList();
        if (clean.Count > Limits.ItemRoles)
            throw CircusException.Validation($"At most {Limits.ItemRoles} roles; use '{All}' for everyone.");
        return $";{string.Join(';', clean)};";
    }

    private static string Canonical(IReadOnlyList<string> known, string role) =>
        known.FirstOrDefault(k => k.Equals(role, StringComparison.OrdinalIgnoreCase))
        ?? throw CircusException.Validation(
            $"Unknown role '{Text.Cut(role, Limits.RoleName)}'. Roles: {string.Join(", ", known)}.");
}
