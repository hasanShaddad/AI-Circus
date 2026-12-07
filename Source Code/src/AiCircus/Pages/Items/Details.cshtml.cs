using AiCircus.Data;
using AiCircus.Services;
using AiCircus.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Items;

public record Reader(string User, string Agent, int Count, DateTime Last);
public record VersionRow(int Version, string ChangedBy, string ChangedWith, DateTime ChangedAt);

public class DetailsModel(IDbContextFactory<CircusDbContext> factory, SafeMarkdownRenderer renderer,
    NotificationService notifications, ItemService items, IdentityService identities) : PageModel
{
    public IReadOnlyList<string> Notified { get; private set; } = [];
    public Item Item { get; private set; } = new();
    public int Shown { get; private set; }
    public string Html { get; private set; } = "";
    public string Markdown { get; private set; } = "";
    public string? ForAgent { get; private set; }
    public IReadOnlyList<string> AllRoles { get; private set; } = [];
    public IReadOnlyList<Section> Sections { get; private set; } = [];
    public IReadOnlyList<VersionRow> Versions { get; private set; } = [];
    public IReadOnlyList<Reader> Readers { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string key, int? v, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var item = await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Key == key, ct);
        if (item is null) return NotFound();
        Item = item;
        Shown = v ?? item.Version;

        var version = await db.ItemVersions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ItemKey == item.Key && x.Version == Shown, ct);
        if (version is null) return NotFound();
        Html = renderer.Render(version.Content);
        Markdown = version.Content;
        if (item.IdentityId is { } agentId) ForAgent = (await identities.GetAsync(agentId, ct))?.Name;
        AllRoles = (await items.ListProjectsAsync(ct)).Roles;

        Sections = await db.Sections.AsNoTracking().Where(s => s.ItemKey == item.Key).OrderBy(s => s.Order).ToListAsync(ct);
        Versions = await db.ItemVersions.Where(x => x.ItemKey == item.Key).OrderByDescending(x => x.Version)
            .Select(x => new VersionRow(x.Version, x.ChangedBy, x.ChangedWith, x.ChangedAt)).ToListAsync(ct);
        // The message watcher calls get only to learn the sender; it is not a reader.
        var readers = await db.Activity.Where(a => a.ItemKey == item.Key && a.Tool == "get" && a.Outcome == "ok"
                                                   && a.Agent != "mcp-watch")
            .GroupBy(a => new { a.User, a.Agent })
            .Select(g => new { g.Key.User, g.Key.Agent, Count = g.Count(), Last = g.Max(a => a.Time) })
            .ToListAsync(ct);
        Readers = readers.OrderByDescending(r => r.Last).Select(r => new Reader(r.User, r.Agent, r.Count, r.Last)).ToList();
        // Anyone who opened the item is already in the table above.
        Notified = (await notifications.NotifiedNamesAsync([item.Key], ct))[item.Key]
            .Except(Readers.Select(r => r.User)).ToList();
        return Page();
    }

    public Task<IActionResult> OnPostActiveAsync(string key, bool active, CancellationToken ct) => ManageAsync(key,
        () => items.SetRuleActiveAsync(key, active, ct), active ? "تم تفعيل الـ rule." : "تم تعطيل الـ rule.");

    public async Task<IActionResult> OnPostDeleteAsync(string key, CancellationToken ct)
    {
        await ManageAsync(key, () => items.DeleteRuleAsync(key, ct), "تم حذف الـ rule.");
        return Redirect("/Items?type=Rule");
    }

    public Task<IActionResult> OnPostEditAsync(string key, string? content, int expectedVersion, string[] targets,
        string? user, CancellationToken ct) => ManageAsync(key,
        // No role checked means every role.
        () => items.UpdateAsync(key, content ?? "", expectedVersion, targets.Length == 0 ? [RoleService.All] : targets,
            new Caller(Caller.Clean(user), "portal"), ct), "تم حفظ التعديل.");

    /// <summary>Rules only: other item types are not edited from the portal.</summary>
    private async Task<IActionResult> ManageAsync(string key, Func<Task> action, string done)
    {
        await using (var db = await factory.CreateDbContextAsync())
            if (!await db.Items.AnyAsync(i => i.Key == key && i.Type == "Rule")) return NotFound();
        try
        {
            await action();
            TempData["Flash"] = done;
        }
        catch (CircusException ex)
        {
            TempData["Flash"] = "لم يتم الحفظ: " + ex.Message;
        }
        return Redirect($"/Items/Details/{Uri.EscapeDataString(key)}");
    }
}
