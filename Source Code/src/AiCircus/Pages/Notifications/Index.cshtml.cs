using AiCircus.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AiCircus.Pages.Notifications;

public class IndexModel(NotificationService notifications, ItemService items) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Role { get; set; }
    [BindProperty(SupportsGet = true)] public string? Project { get; set; }

    public IReadOnlyList<Notification> Items { get; private set; } = [];
    public IReadOnlyList<string> Roles { get; private set; } = [];
    public IReadOnlyList<ProjectInfo> Projects { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var lists = await items.ListProjectsAsync(ct);
        (Projects, Roles) = (lists.Projects, lists.Roles);
        // A role that is not in the list shows everything, like no choice.
        Role = Roles.FirstOrDefault(r => r.Equals(Role, StringComparison.OrdinalIgnoreCase));
        Items = await notifications.LatestAsync(Role, Project, ct);
    }
}
