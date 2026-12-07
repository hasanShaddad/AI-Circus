using AiCircus.Data;
using Microsoft.EntityFrameworkCore;

namespace AiCircus.Services;

public class ActivityLog(IDbContextFactory<CircusDbContext> factory, ILogger<ActivityLog> logger)
{
    /// <summary>Uses its own context; a logging failure never fails the call.</summary>
    public async Task WriteAsync(Activity entry)
    {
        try
        {
            entry.User = Text.Cut(entry.User, 64);
            entry.Agent = Text.Cut(entry.Agent, 64);
            entry.Tool = Text.Cut(entry.Tool, 32);
            entry.ItemKey = entry.ItemKey is null ? null : Text.Cut(entry.ItemKey, 32);
            entry.Query = entry.Query is null ? null : Text.Cut(entry.Query, 500);
            entry.Outcome = Text.Cut(entry.Outcome, 32);
            await using var db = await factory.CreateDbContextAsync();
            db.Activity.Add(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Activity row for tool {Tool} was not written", entry.Tool);
        }
    }
}
