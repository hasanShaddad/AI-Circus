using AiCircus.Data;
using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Pages.Roles;

public class DetailsModel(RoleService roles, IDbContextFactory<CircusDbContext> factory) : PageModel
{
    public Role Role { get; private set; } = new();
    public IReadOnlyList<Item> Rules { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(string name, CancellationToken ct) =>
        await LoadAsync(name, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(string name, string? responsibilities, CancellationToken ct)
    {
        try
        {
            await roles.SetResponsibilitiesAsync(name, responsibilities, ct);
            TempData["Flash"] = "تم حفظ المسؤوليات.";
            return Redirect($"/Roles/{Uri.EscapeDataString(name)}");
        }
        catch (CircusException ex)
        {
            Error = ex.Message;
            return await LoadAsync(name, ct) ? Page() : NotFound();
        }
    }

    private async Task<bool> LoadAsync(string name, CancellationToken ct)
    {
        var role = await roles.GetAsync(name, ct);
        if (role is null) return false;
        Role = role;
        await using var db = await factory.CreateDbContextAsync(ct);
        Rules = await db.Items.AsNoTracking()
            .Where(i => db.RoleRules.Any(r => r.ItemKey == i.Key && r.Role == role.Name))
            .OrderBy(i => i.Key).ToListAsync(ct);
        return true;
    }
}
