using AiCircus.Data;
using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Identities;

public class EditModel(IdentityService identities, IDbContextFactory<CircusDbContext> factory) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Personality { get; set; }
    [BindProperty] public string? CommunicationStyle { get; set; }
    [BindProperty] public string? Behavior { get; set; }
    public bool IsArchived { get; private set; }
    public IReadOnlyList<Item> Rules { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Id is null) return Page();
        var identity = await identities.GetAsync(Id.Value, ct);
        if (identity is null) return NotFound();
        (Name, Personality) = (identity.Name, identity.Personality);
        (CommunicationStyle, Behavior, IsArchived) = (identity.CommunicationStyle, identity.Behavior, identity.IsArchived);
        await LoadRulesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            var id = await identities.SaveAsync(Id, Name, Personality, CommunicationStyle, Behavior, ct);
            TempData["Flash"] = "تم الحفظ. المحادثات الجارية تحتفظ بالنسخة السابقة.";
            return Redirect($"/Identities/Edit/{id}");
        }
        catch (CircusException ex)
        {
            Error = ex.Message;
            if (Id is not null) await LoadRulesAsync(ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostArchiveAsync(bool archived, CancellationToken ct)
    {
        if (Id is null) return NotFound();
        try
        {
            await identities.SetArchivedAsync(Id.Value, archived, ct);
        }
        catch (CircusException ex)
        {
            TempData["Flash"] = ex.Message;
        }
        return Redirect($"/Identities/Edit/{Id}");
    }

    private async Task LoadRulesAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        Rules = await db.Items.AsNoTracking().Where(i => db.AgentRules.Any(r => r.ItemKey == i.Key && r.IdentityId == Id))
            .OrderBy(i => i.Key).ToListAsync(ct);
    }
}
