using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AiCircus.Pages.Roles;

public class IndexModel(RoleService roles) : PageModel
{
    public IReadOnlyList<string> Roles { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Roles = await roles.ListAsync(ct);

    public async Task<IActionResult> OnPostAsync(string? name, CancellationToken ct)
    {
        try
        {
            await roles.AddAsync(name, ct);
            TempData["Flash"] = "تمت إضافة الدور.";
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
