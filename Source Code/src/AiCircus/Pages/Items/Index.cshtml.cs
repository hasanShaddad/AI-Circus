using AiCircus.Data;
using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Items;

public class IndexModel(SearchService search, ItemService items, AgentService agents, NotificationService notifications,
    IDbContextFactory<CircusDbContext> factory, IdentityService identities) : PageModel
{
    /// <summary>Items per type in the chosen project, for the type tabs.</summary>
    public Dictionary<string, int> TypeCounts { get; private set; } = [];
    public ILookup<string, string> Notified { get; private set; } = Enumerable.Empty<string>().ToLookup(x => x);
    [BindProperty(SupportsGet = true)] public string? Role { get; set; }
    [BindProperty(SupportsGet = true)] public string? Agent { get; set; }
    public IReadOnlyDictionary<int, string> AgentNames { get; private set; } = new Dictionary<int, string>();
    public IReadOnlyList<string> Roles { get; private set; } = [];
    public ILookup<string, string> ReadBy { get; private set; } = Enumerable.Empty<string>().ToLookup(x => x);

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Project { get; set; }
    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public string? By { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int Page_ { get; set; } = 1;

    public IReadOnlyList<Item> Items { get; private set; } = [];
    public IReadOnlyList<ProjectInfo> Projects { get; private set; } = [];
    public int Total { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Page_ = Math.Clamp(Page_, 1, 100_000);
        var lists = await items.ListProjectsAsync(ct);
        (Projects, Roles) = (lists.Projects, lists.Roles);
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var scope = db.Items.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(Project))
                scope = scope.Where(i => i.ProjectKey == Project || i.ProjectKey == Scope.AllProjects);
            TypeCounts = await scope.GroupBy(i => i.Type).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        }
        var agentList = await identities.ListAsync(includeArchived: true, ct);
        AgentNames = agentList.ToDictionary(a => a.Identity.Id, a => a.Identity.Name);
        // The agent filter shows what one agent can see: its own rules and everything not tied to another.
        var agentId = agentList.FirstOrDefault(a => a.Identity.Name.Equals(Agent, StringComparison.OrdinalIgnoreCase))?.Identity.Id;
        try
        {
            (Items, Total) = await search.BrowseAsync(new SearchFilter(Project, Q, Type, null, By, Role: Role,
                ScopeToIdentity: agentId is not null, IdentityId: agentId), Page_, 50, ct);
            var keys = Items.Select(i => i.Key).ToList();
            ReadBy = await agents.ReaderNamesAsync(keys, ct);
            Notified = await notifications.NotifiedNamesAsync(keys, ct);
        }
        catch (CircusException ex)
        {
            Error = ex.Message;
        }
    }
}
