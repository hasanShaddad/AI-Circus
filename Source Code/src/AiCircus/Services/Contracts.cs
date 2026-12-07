namespace AiCircus.Services;

public static class Limits
{
    public const int Title = 200, Description = 500, Content = 100_000, MaxSections = 200;
    public const int SectionChars = 8_000, HeadingChars = 100, GetSectionChars = 16_000, OutlineChars = 16_000;
    public const int Tags = 10, TagChars = 32, TagsPerProject = 100;
    public const int AgentName = 40;
    public const int Personality = 2000, CommunicationStyle = 1000, Behavior = 2000, Responsibilities = 2000;
    public const int ContextRuleChars = 16_000;
    public const int ProjectKey = 20, ProjectName = 100;
    public const int RoleName = 50, Roles = 50, ItemRoles = 10, Notifications = 20;
    public const int SearchText = 200, SearchWords = 8, SearchResults = 10, Snippet = 200;
    public const int ShortContent = 4_000, ShortContext = 16_000;
    public const int RequestBytes = 2 * 1024 * 1024, UploadBytes = 1024 * 1024;
}

public static class ItemTypes
{
    public static readonly IReadOnlyList<string> All = ["Document", "Rule", "Decision", "Note", "Context", "Message"];

    public static string Code(string type) => type switch
    {
        "Document" => "DOC", "Rule" => "RULE", "Decision" => "DEC", "Note" => "NOTE", "Context" => "CTX", "Message" => "MSG",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static string Parse(string? type) =>
        All.FirstOrDefault(t => t.Equals(type?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw CircusException.Validation($"type must be one of: {string.Join(", ", All)}.");
}

public static class Scope
{
    /// <summary>The reserved project key of rules that apply to every project.</summary>
    public const string AllProjects = "ALL";
}

public class CircusException(string code, string message, int? currentVersion = null) : Exception(message)
{
    public string Code { get; } = code;
    public int? CurrentVersion { get; } = currentVersion;

    public static CircusException Validation(string message) => new("validation_error", message);
    public static CircusException NotFound(string message) => new("not_found", message);
    public static CircusException IdentityInUse(string message) => new("identity_in_use", message);
    public static CircusException Released() => new("session_released",
        "This agentId was released. Call register_agent again.");
    public static CircusException DuplicateRule(string key) => new("duplicate_rule",
        $"Rule {key} already has this title in an overlapping scope. Read it; update it instead of adding another.");
    public static CircusException Conflict(int current) =>
        new("version_conflict", $"The item is at version {current}. Read it again, merge, then update.", current);
}

public record Caller(string User, string Agent)
{
    public static Caller From(HttpContext? http) =>
        new(Clean(http?.Request.Query["user"].ToString()), Clean(http?.Request.Query["agent"].ToString()));

    public static string Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "unknown" : Text.Cut(value.Trim(), 64);
}

public static class Text
{
    /// <summary>Truncates without splitting a surrogate pair.</summary>
    public static string Cut(string value, int max)
    {
        if (value.Length <= max) return value;
        if (char.IsHighSurrogate(value[max - 1])) max--;
        return value[..max];
    }

    public static string LikePattern(string term) =>
        "%" + term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[") + "%";

    public static IReadOnlyList<string> SplitTags(string stored) =>
        stored.Split(';', StringSplitOptions.RemoveEmptyEntries);
}
