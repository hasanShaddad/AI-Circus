using AiCircus.Data;
using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Projects;

public class IndexModel(ItemService items, IDbContextFactory<CircusDbContext> factory) : PageModel
{
    [BindProperty] public string? Key { get; set; }
    [BindProperty] public string? Name { get; set; }

    public IReadOnlyList<ProjectInfo> Projects { get; private set; } = [];
    public string? Error { get; private set; }
    public Dictionary<string, int> ItemCounts { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public async Task OnGetAsync(CancellationToken ct)
    {
        Projects = (await items.ListProjectsAsync(ct)).Projects;
        await using var db = await factory.CreateDbContextAsync(ct);
        var counts = await db.Items.GroupBy(i => i.ProjectKey).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        ItemCounts = counts.ToDictionary(c => c.Key, c => c.Count, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await items.AddProjectAsync(Key, Name, ct);
            TempData["Flash"] = "تمت إضافة المشروع.";
            return RedirectToPage();
        }
        catch (CircusException ex)
        {
            Error = ex.Message;
            await OnGetAsync(ct);
            return Page();
        }
    }
}
