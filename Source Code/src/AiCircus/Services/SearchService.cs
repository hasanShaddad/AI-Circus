using AiCircus.Data;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

public record SearchFilter(string? Project = null, string? Text = null, string? Type = null,
    IReadOnlyList<string>? Tags = null, string? CreatedBy = null, string? UnreadBy = null,
    string? Role = null, bool ActiveOnly = false, bool ScopeToIdentity = false, int? IdentityId = null, string? SentBy = null,
    bool HideReplied = false, string? InboxRole = null);

public record SearchHit(string Key, string Title, string Type, string Description, string Snippet, string? Section,
    IReadOnlyList<string> Roles, string Project, string? ForAgent, bool Active, string? RepliedBy);
public record SearchResult(IReadOnlyList<SearchHit> Results, bool HasMore);

public class SearchService(IDbContextFactory<CircusDbContext> factory)
{
    public async Task<SearchResult> SearchAsync(SearchFilter filter, int page = 1, CancellationToken ct = default)
    {
        var words = Words(filter.Text);
        await using var db = await factory.CreateDbContextAsync(ct);
        var skip = (Math.Clamp(page, 1, 100_000) - 1) * Limits.SearchResults;
        var items = await Query(db, filter, words).Skip(skip).Take(Limits.SearchResults + 1).ToListAsync(ct);
        var pageItems = items.Take(Limits.SearchResults).ToList();

        var keys = pageItems.Select(i => i.Key).ToList();
        var sections = words.Count == 0
            ? await db.Sections.AsNoTracking().Where(s => keys.Contains(s.ItemKey) && s.Order == 1).ToListAsync(ct)
            : await db.Sections.AsNoTracking().Where(s => keys.Contains(s.ItemKey)).OrderBy(s => s.Order).ToListAsync(ct);

        var identityIds = pageItems.Where(i => i.IdentityId != null).Select(i => i.IdentityId!.Value).ToList();
        var names = await db.Identities.Where(i => identityIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.Name, ct);

        var hits = pageItems.Select(item =>
        {
            var own = sections.Where(s => s.ItemKey == item.Key).ToList();
            var match = own.FirstOrDefault(s => words.Any(w => s.Content.Contains(w, StringComparison.OrdinalIgnoreCase)));
            return new SearchHit(item.Key, item.Title, item.Type, item.Description,
                Snippet((match ?? own.FirstOrDefault())?.Content ?? "", words), match?.HeadingPath, Text.SplitTags(item.Roles),
                item.ProjectKey, item.IdentityId is { } id ? names.GetValueOrDefault(id) : null, item.IsActive,
                item.RepliedBy);
        }).ToList();

        return new SearchResult(hits, items.Count > Limits.SearchResults);
    }

    /// <summary>Items list of the portal: same filtering, with paging.</summary>
    public async Task<(IReadOnlyList<Item> Items, int Total)> BrowseAsync(SearchFilter filter, int page, int pageSize,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = Query(db, filter, Words(filter.Text));
        var total = await query.CountAsync(ct);
        var skip = (Math.Clamp(page, 1, 100_000) - 1) * pageSize;
        return (await query.Skip(skip).Take(pageSize).ToListAsync(ct), total);
    }

    private static IQueryable<Item> Query(CircusDbContext db, SearchFilter filter, IReadOnlyList<string> words)
    {
        var query = db.Items.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Project))
        {
            var project = filter.Project.Trim();
            // Rules of every project belong to each project's results.
            query = query.Where(i => i.ProjectKey == project || i.ProjectKey == Scope.AllProjects);
        }
        if (!string.IsNullOrWhiteSpace(filter.Type))
        {
            var type = ItemTypes.Parse(filter.Type);
            query = query.Where(i => i.Type == type);
        }
        if (!string.IsNullOrWhiteSpace(filter.CreatedBy))
        {
            var createdBy = filter.CreatedBy.Trim();
            query = query.Where(i => i.CreatedBy == createdBy);
        }
        query = ForRole(query, filter.Role);
        if (filter.ActiveOnly) query = query.Where(i => i.IsActive);
        // Rules of other agents are not for this one.
        if (filter.ScopeToIdentity)
        {
            var identityId = filter.IdentityId;
            var sentBy = filter.SentBy;
            // A sender also finds the messages it addressed to others.
            query = query.Where(i => i.IdentityId == null || i.IdentityId == identityId
                                     || (i.Type == "Message" && i.CreatedBy == sentBy));
        }
        if (filter.HideReplied) query = query.Where(i => i.RepliedAt == null);
        // Messages waiting for an answer from this agent: to it, to its role, or to the project.
        if (filter.InboxRole is { } inboxRole)
        {
            var me = filter.IdentityId;
            var sender = filter.SentBy;
            var pattern = Text.LikePattern($";{inboxRole};");
            query = query.Where(i => i.Type == "Message" && i.CreatedBy != sender
                                     && (i.IdentityId == me
                                         || (i.IdentityId == null
                                             && (i.Roles == "" || EF.Functions.Like(i.Roles, pattern, @"\")))));
        }
        // Read means every section of the current version was delivered, so a new version shows up again.
        if (!string.IsNullOrWhiteSpace(filter.UnreadBy))
        {
            var agentId = filter.UnreadBy;
            query = query.Where(i => db.AgentReads.Count(r =>
                r.AgentId == agentId && r.ItemKey == i.Key && r.Version == i.Version) < i.Sections.Count);
        }
        foreach (var tag in Text.SplitTags(ItemService.StoreTags(filter.Tags)))
        {
            var pattern = Text.LikePattern($";{tag};");
            query = query.Where(i => EF.Functions.Like(i.Tags, pattern, @"\"));
        }
        foreach (var word in words)
        {
            var pattern = Text.LikePattern(word);
            query = query.Where(i => EF.Functions.Like(i.Title, pattern, @"\")
                                     || EF.Functions.Like(i.Description, pattern, @"\")
                                     || i.Sections.Any(s => EF.Functions.Like(s.Content, pattern, @"\")));
        }
        return query.OrderByDescending(i => i.UpdatedAt).ThenBy(i => i.Key);
    }

    /// <summary>Items targeted at the role, plus items meant for everyone.</summary>
    public static IQueryable<Item> ForRole(IQueryable<Item> query, string? role)
    {
        if (string.IsNullOrWhiteSpace(role)) return query;
        var pattern = Text.LikePattern($";{role};");
        return query.Where(i => i.Roles == "" || EF.Functions.Like(i.Roles, pattern, @"\"));
    }

    private static IReadOnlyList<string> Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        if (text.Length > Limits.SearchText)
            throw CircusException.Validation($"text is longer than {Limits.SearchText} characters.");
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= Limits.SearchWords ? words
            : throw CircusException.Validation($"text has more than {Limits.SearchWords} words.");
    }

    private static string Snippet(string content, IReadOnlyList<string> words)
    {
        var at = words.Select(w => content.IndexOf(w, StringComparison.OrdinalIgnoreCase))
            .Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Max(0, at - Limits.Snippet / 4);
        if (start > 0 && start < content.Length && char.IsLowSurrogate(content[start])) start--;
        return Text.Cut(content[start..], Limits.Snippet).Replace('\n', ' ').Trim();
    }
}
