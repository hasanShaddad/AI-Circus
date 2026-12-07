using AiCircus.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Activity;

public class IndexModel(IDbContextFactory<CircusDbContext> factory) : PageModel
{
    public IReadOnlyList<Data.Activity> Rows { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Rows = await LoadAsync(ct);

    /// <summary>Rows are rendered and encoded server-side; the script only swaps them in.</summary>
    public async Task<IActionResult> OnGetRowsAsync(CancellationToken ct) => Partial("_Rows", await LoadAsync(ct));

    private async Task<IReadOnlyList<Data.Activity>> LoadAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Activity.AsNoTracking().OrderByDescending(a => a.Id).Take(100).ToListAsync(ct);
    }
}
