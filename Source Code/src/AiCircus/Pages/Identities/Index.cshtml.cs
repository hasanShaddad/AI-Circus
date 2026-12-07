using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AiCircus.Pages.Identities;

public class IndexModel(IdentityService identities) : PageModel
{
    public IReadOnlyList<IdentityStatus> Agents { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Agents = await identities.ListAsync(includeArchived: true, ct);

    public async Task<IActionResult> OnPostReleaseAsync(int id, CancellationToken ct)
    {
        TempData["Flash"] = await identities.ForceReleaseAsync(id, ct) ? "تم فك الحجز." : "الـ Agent غير محجوز.";
        return RedirectToPage();
    }
}
