using System.Text;
using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AiCircus.Pages.Items;

public class AddModel(ItemService items, IdentityService identities) : PageModel
{
    [BindProperty(Name = "User")] public string? User_ { get; set; }
    [BindProperty] public string? Project { get; set; }
    [BindProperty] public string? Type { get; set; }
    [BindProperty] public string? Title { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Tags { get; set; }
    [BindProperty] public new string? Content { get; set; }
    [BindProperty] public IFormFile? Upload { get; set; }
    [BindProperty] public string[] Targets { get; set; } = [];
    [BindProperty] public string? ForAgent { get; set; }
    public IReadOnlyList<string> Agents { get; private set; } = [];
    public IReadOnlyList<string> Roles { get; private set; } = [];

    public IReadOnlyList<ProjectInfo> Projects { get; private set; } = [];
    public string? Error { get; private set; }

    /// <summary>The query string prefills the form, for the "add rule" links.</summary>
    public async Task OnGetAsync(string? project, string? type, string? target, string? forAgent, CancellationToken ct)
    {
        (Project, Type, ForAgent) = (project, type, forAgent);
        if (target is not null) Targets = [target];
        await LoadAsync(ct);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var lists = await items.ListProjectsAsync(ct);
        (Projects, Roles) = (lists.Projects, lists.Roles);
        Agents = (await identities.ListAsync(ct: ct)).Select(a => a.Identity.Name).ToList();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            var content = Upload is null ? Content : await ReadUploadAsync(Upload, ct);
            var result = await items.SaveAsync(Project ?? "", Type ?? "", Title ?? "", content ?? "", Description,
                (Tags ?? "").Split([',', '،'], StringSplitOptions.RemoveEmptyEntries),
                Targets, new Caller(Caller.Clean(User_), "portal"), ct, ForAgent);
            TempData["Flash"] = $"تم الحفظ: {result.Key}";
            return Redirect($"/Items/Details/{result.Key}");
        }
        catch (CircusException ex)
        {
            Error = ex.Message;
            await LoadAsync(ct);
            return Page();
        }
    }

    private static async Task<string> ReadUploadAsync(IFormFile file, CancellationToken ct)
    {
        if (!file.FileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            throw CircusException.Validation("Only .md files are accepted.");
        if (file.Length > Limits.UploadBytes) throw CircusException.Validation("The file is larger than 1 MB.");
        try
        {
            using var reader = new StreamReader(file.OpenReadStream(), new UTF8Encoding(false, true), true);
            return await reader.ReadToEndAsync(ct);
        }
        catch (DecoderFallbackException)
        {
            throw CircusException.Validation("The file is not valid UTF-8.");
        }
    }
}
