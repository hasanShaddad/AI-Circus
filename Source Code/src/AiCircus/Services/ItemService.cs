using System.Text.RegularExpressions;
using AiCircus.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

public record ProjectInfo(string Key, string Name, IReadOnlyList<string> Tags);
public record ProjectList(IReadOnlyList<string> Types, IReadOnlyList<string> Roles, IReadOnlyList<ProjectInfo> Projects);
/// <summary>The message being answered, and who the answering agent is.</summary>
public record ReplyTo(string Key, int? IdentityId, string Role);

public record SaveResult(string Key, int Version, int Sections);
public record OutlineEntry(int Order, string Section, bool IsContinuation, int Chars);

public record ItemView(
    string Key, string Project, string Type, string Title, string Description, IReadOnlyList<string> Tags,
    IReadOnlyList<string> Roles, string? ForAgent, bool Active, string? RepliedBy, int Version, string CreatedBy, string CreatedWith,
    DateTime UpdatedAt,
    int SectionCount, bool OutlineTruncated, IReadOnlyList<OutlineEntry> Outline, string? Content);

public record SectionBody(int Order, string Section, bool IsContinuation, string Content);
public record SectionView(string Key, int Version, IReadOnlyList<SectionBody> Sections, IReadOnlyList<int> RemainingOrders);

public class ItemService(IDbContextFactory<CircusDbContext> factory, RoleService roles, IdentityService identities)
{
    public async Task<ProjectList> ListProjectsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var projects = await db.Projects.Where(p => p.Key != Scope.AllProjects).OrderBy(p => p.Key).ToListAsync(ct);
        var tags = await db.Items.Where(i => i.Tags != "").Select(i => new { i.ProjectKey, i.Tags }).ToListAsync(ct);
        return new ProjectList(ItemTypes.All, await roles.ListAsync(ct), projects.Select(p => new ProjectInfo(p.Key, p.Name,
            tags.Where(t => t.ProjectKey == p.Key)
                .SelectMany(t => Text.SplitTags(t.Tags))
                .Distinct().Order().Take(Limits.TagsPerProject).ToList())).ToList());
    }

    /// <summary>Portal only: agents cannot create projects.</summary>
    public async Task<string> AddProjectAsync(string? key, string? name, CancellationToken ct = default)
    {
        var cleanKey = (key ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(cleanKey, $@"^[A-Z][A-Z0-9-]{{1,{Limits.ProjectKey - 1}}}\z") || cleanKey == "ALL")
            throw CircusException.Validation(
                $"A project key is 2 to {Limits.ProjectKey} English letters, digits or '-', starts with a letter, and is not 'ALL'.");
        var cleanName = Required(name, "name", Limits.ProjectName);

        await using var db = await factory.CreateDbContextAsync(ct);
        db.Projects.Add(new Project { Key = cleanKey, Name = cleanName });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw CircusException.Validation($"Project '{cleanKey}' already exists.");
        }
        return cleanKey;
    }

    public async Task<SaveResult> SaveAsync(string project, string type, string title, string content,
        string? description, IEnumerable<string>? tags, IEnumerable<string>? targetRoles, Caller caller,
        CancellationToken ct = default, string? forAgent = null, ReplyTo? replyTo = null)
    {
        var itemType = ItemTypes.Parse(type);
        var identity = await identities.FindAsync(forAgent, ct);
        var isAll = string.Equals(project?.Trim(), Scope.AllProjects, StringComparison.OrdinalIgnoreCase);
        if (itemType != "Rule" && isAll)
            throw CircusException.Validation("Only a Rule can be for all projects.");
        if (itemType is not ("Rule" or "Message") && identity is not null)
            throw CircusException.Validation("Only a Rule or a Message can be for one agent.");
        title = Required(title, "title", Limits.Title);
        description = Optional(description, "description", Limits.Description);
        var storedTags = StoreTags(tags);
        var storedRoles = await roles.ToStoredAsync(targetRoles, ct) ?? "";
        if (itemType == "Message" && identity is not null && storedRoles.Length > 0)
            throw CircusException.Validation("A message goes to one agent (forAgent) or to roles, not both.");
        if (replyTo is not null && itemType != "Message")
            throw CircusException.Validation("replyTo is for a Message.");
        var (body, sections) = Prepare(content);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = await factory.CreateDbContextAsync(ct);
                await using var tx = await db.Database.BeginTransactionAsync(ct);

                var wanted = (project ?? "").Trim();
                var projectKey = await db.Projects.Where(p => p.Key == wanted).Select(p => p.Key).FirstOrDefaultAsync(ct)
                    ?? throw CircusException.NotFound($"Project '{Text.Cut(wanted, 20)}' does not exist. Call list_projects. An admin adds projects on the portal's /Projects page.");

                // The range lock serializes concurrent saves of the same project and type.
                var seq = (await db.Database.SqlQuery<int>(
                    $"SELECT ISNULL(MAX(Seq), 0) + 1 AS Value FROM Items WITH (UPDLOCK, HOLDLOCK) WHERE ProjectKey = {projectKey} AND [Type] = {itemType}")
                    .ToListAsync(ct))[0];

                if (itemType == "Rule")
                    await RejectDuplicateAsync(db, null, projectKey, title, storedRoles, identity?.Id, ct);

                var now = DateTime.UtcNow;
                if (replyTo is not null)
                    await MarkRepliedAsync(db, replyTo, projectKey, caller.User, now, ct);
                var key = $"{projectKey}-{ItemTypes.Code(itemType)}-{seq:000}";
                db.Items.Add(new Item
                {
                    Key = key, ProjectKey = projectKey, Type = itemType, Seq = seq, Title = title,
                    Description = description, Tags = storedTags, Roles = storedRoles, IdentityId = identity?.Id, Version = 1,
                    CreatedBy = caller.User, CreatedWith = caller.Agent, UpdatedAt = now,
                    Versions = [NewVersion(key, 1, body, caller, now)],
                    Sections = sections.Select(s => ToEntity(key, s)).ToList()
                });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return new SaveResult(key, 1, sections.Count);
            }
            catch (Exception ex) when (attempt < 4 && IsRetryable(ex))
            {
                await Task.Delay(Random.Shared.Next(10, 50) * attempt, ct);
            }
        }
    }

    public async Task<SaveResult> UpdateAsync(string key, string content, int expectedVersion,
        IEnumerable<string>? targetRoles, Caller caller, CancellationToken ct = default)
    {
        var (body, sections) = Prepare(content);
        // Null keeps the current roles.
        var storedRoles = await roles.ToStoredAsync(targetRoles, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var canonical = await db.Items.Where(i => i.Key == key).Select(i => i.Key).FirstOrDefaultAsync(ct)
            ?? throw CircusException.NotFound($"Item '{Text.Cut(key ?? "", 40)}' does not exist.");

        var now = DateTime.UtcNow;
        var version = expectedVersion + 1;
        // Conditional update first: its row lock lets only one writer win.
        var rows = await db.Items.Where(i => i.Key == canonical && i.Version == expectedVersion)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Version, version).SetProperty(i => i.UpdatedAt, now), ct);
        if (rows == 0)
        {
            var current = await db.Items.Where(i => i.Key == canonical).Select(i => i.Version).FirstAsync(ct);
            throw CircusException.Conflict(current);
        }

        if (storedRoles is not null)
            await db.Items.Where(i => i.Key == canonical)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Roles, storedRoles), ct);

        db.ItemVersions.Add(NewVersion(canonical, version, body, caller, now));
        await db.Sections.Where(s => s.ItemKey == canonical).ExecuteDeleteAsync(ct);
        db.Sections.AddRange(sections.Select(s => ToEntity(canonical, s)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new SaveResult(canonical, version, sections.Count);
    }

    /// <summary>Only someone the message was sent to can close it; the first reply wins.</summary>
    private static async Task MarkRepliedAsync(CircusDbContext db, ReplyTo reply, string projectKey, string by,
        DateTime now, CancellationToken ct)
    {
        var original = await db.Items.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Key == reply.Key && i.Type == "Message" && i.ProjectKey == projectKey, ct)
            ?? throw CircusException.NotFound($"Message '{Text.Cut(reply.Key, 40)}' does not exist in {projectKey}.");
        if (original.CreatedBy == by)
            throw CircusException.Validation("You cannot reply to your own message.");
        var mine = original.IdentityId is { } to
            ? to == reply.IdentityId
            : original.Roles.Length == 0 || Text.SplitTags(original.Roles).Contains(reply.Role);
        if (!mine) throw CircusException.Validation($"{original.Key} was not sent to you.");
        await db.Items.Where(i => i.Key == original.Key && i.RepliedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RepliedAt, now).SetProperty(i => i.RepliedBy, by), ct);
    }

    /// <summary>Portal only. A disabled rule stays readable but no agent receives it.</summary>
    public async Task SetRuleActiveAsync(string key, bool active, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rule = await RuleAsync(db, key, ct);
        if (active)
            await RejectDuplicateAsync(db, rule.Key, rule.ProjectKey, rule.Title, rule.Roles, rule.IdentityId, ct);
        rule.IsActive = active;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Portal only. Running agents keep the copy they were given.</summary>
    public async Task DeleteRuleAsync(string key, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        (await RuleAsync(db, key, ct)).IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    private static async Task<Item> RuleAsync(CircusDbContext db, string key, CancellationToken ct) =>
        await db.Items.FirstOrDefaultAsync(i => i.Key == key && i.Type == "Rule", ct)
        ?? throw CircusException.NotFound($"Rule '{Text.Cut(key ?? "", 40)}' does not exist.");

    /// <summary>
    /// Same title where some agent would receive both rules. Different wording of one rule is for the
    /// writer to notice.
    /// </summary>
    private static async Task RejectDuplicateAsync(CircusDbContext db, string? exceptKey, string projectKey,
        string title, string storedRoles, int? identityId, CancellationToken ct)
    {
        var sameTitle = await db.Items.AsNoTracking()
            .Where(i => i.Type == "Rule" && i.IsActive && i.Title == title && i.Key != exceptKey)
            .Select(i => new { i.Key, i.ProjectKey, i.Roles, i.IdentityId })
            .ToListAsync(ct);
        var mine = Text.SplitTags(storedRoles);
        var clash = sameTitle.FirstOrDefault(r =>
            (r.ProjectKey == projectKey || r.ProjectKey == Scope.AllProjects || projectKey == Scope.AllProjects)
            && (r.Roles.Length == 0 || mine.Count == 0 || Text.SplitTags(r.Roles).Intersect(mine).Any())
            && (r.IdentityId is null || identityId is null || r.IdentityId == identityId));
        if (clash is not null) throw CircusException.DuplicateRule(clash.Key);
    }

    public async Task<ItemView> GetAsync(string key, CancellationToken ct = default)
    {
        var (item, content) = await LoadAsync(key, ct);
        var outline = new List<OutlineEntry>();
        var size = 0;
        foreach (var s in item.Sections)
        {
            size += s.HeadingPath.Length;
            if (size > Limits.OutlineChars) break;
            outline.Add(new OutlineEntry(s.Order, s.HeadingPath, s.IsContinuation, s.Content.Length));
        }
        var shortLimit = item.Type == "Context" ? Limits.ShortContext : Limits.ShortContent;
        var forAgent = item.IdentityId is { } id ? (await identities.GetAsync(id, ct))?.Name : null;
        return new ItemView(item.Key, item.ProjectKey, item.Type, item.Title, item.Description,
            Text.SplitTags(item.Tags), Text.SplitTags(item.Roles), forAgent, item.IsActive, item.RepliedBy, item.Version, item.CreatedBy, item.CreatedWith,
            DateTime.SpecifyKind(item.UpdatedAt, DateTimeKind.Utc),
            item.Sections.Count, outline.Count < item.Sections.Count, outline,
            content.Length <= shortLimit ? content : null);
    }

    public async Task<SectionView> GetSectionAsync(string key, string section, CancellationToken ct = default)
    {
        var (item, _) = await LoadAsync(key, ct);
        var all = item.Sections;
        var wanted = section.Trim();
        var index = all.FindIndex(s => s.HeadingPath.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        if (index < 0 && int.TryParse(wanted, out var order)) index = all.FindIndex(s => s.Order == order);
        if (index < 0) throw CircusException.NotFound($"Section '{Text.Cut(wanted, 100)}' not found in {item.Key}.");

        // The section, then its continuation parts and (for a heading) its children.
        var first = all[index];
        var withChildren = !first.IsContinuation && first.Level > 0;
        var group = new List<Section> { first };
        for (var i = index + 1; i < all.Count && (all[i].IsContinuation || (withChildren && all[i].Level > first.Level)); i++)
            group.Add(all[i]);

        var taken = new List<SectionBody>();
        var size = 0;
        foreach (var s in group)
        {
            if (taken.Count > 0 && size + s.Content.Length > Limits.GetSectionChars) break;
            size += s.Content.Length;
            taken.Add(new SectionBody(s.Order, s.HeadingPath, s.IsContinuation, s.Content));
        }
        return new SectionView(item.Key, item.Version, taken, group.Skip(taken.Count).Select(s => s.Order).ToList());
    }

    /// <summary>One SQL query, so metadata, content and sections belong to the same version.</summary>
    private async Task<(Item Item, string Content)> LoadAsync(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Items.AsNoTracking().Where(i => i.Key == key)
            .Select(i => new
            {
                Item = i,
                Content = i.Versions.Where(v => v.Version == i.Version).Select(v => v.Content).FirstOrDefault(),
                Sections = i.Sections.OrderBy(s => s.Order).ToList()
            })
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct)
            ?? throw CircusException.NotFound($"Item '{Text.Cut(key ?? "", 40)}' does not exist.");
        row.Item.Sections = row.Sections;
        return (row.Item, row.Content ?? "");
    }

    private static (string Body, List<SplitSection> Sections) Prepare(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) throw CircusException.Validation("content is required.");
        var body = MarkdownSplitter.Normalize(content);
        if (body.Length > Limits.Content)
            throw CircusException.Validation($"content is longer than {Limits.Content} characters.");
        var sections = MarkdownSplitter.Split(body);
        if (sections.Count > Limits.MaxSections)
            throw CircusException.Validation($"content has more than {Limits.MaxSections} sections.");
        return (body, sections);
    }

    private static string Required(string? value, string name, int max)
    {
        var trimmed = Optional(value, name, max);
        return trimmed.Length > 0 ? trimmed : throw CircusException.Validation($"{name} is required.");
    }

    private static string Optional(string? value, string name, int max)
    {
        var trimmed = value?.Trim() ?? "";
        return trimmed.Length <= max ? trimmed
            : throw CircusException.Validation($"{name} is longer than {max} characters.");
    }

    public static string StoreTags(IEnumerable<string>? tags)
    {
        var clean = (tags ?? []).Select(t => t?.Trim().ToLowerInvariant() ?? "").Where(t => t.Length > 0)
            .Distinct().ToList();
        if (clean.Count > Limits.Tags) throw CircusException.Validation($"at most {Limits.Tags} tags.");
        if (clean.Any(t => t.Length > Limits.TagChars || t.Contains(';') || t.Contains(',')))
            throw CircusException.Validation($"each tag is at most {Limits.TagChars} characters, without ';' or ','.");
        return clean.Count == 0 ? "" : $";{string.Join(';', clean)};";
    }

    private static ItemVersion NewVersion(string key, int version, string content, Caller caller, DateTime now) =>
        new() { ItemKey = key, Version = version, Content = content, ChangedBy = caller.User, ChangedWith = caller.Agent, ChangedAt = now };

    private static Section ToEntity(string key, SplitSection s) =>
        new() { ItemKey = key, Order = s.Order, HeadingPath = s.HeadingPath, Level = s.Level, IsContinuation = s.IsContinuation, Content = s.Content };

    private static bool IsRetryable(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
            if (ex is SqlException { Number: 1205 or 2601 or 2627 }) return true;
        return false;
    }
}
