using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace AiCircus.Mcp;

/// <summary>What the activity filter needs to know about the running call.</summary>
public class ActivitySlot
{
    /// <summary>Friendly name of the registered agent, when the call sent its id.</summary>
    public string? User { get; set; }
    public string? ItemKey { get; set; }
    public int? ResultCount { get; set; }
    public string? ErrorCode { get; set; }
}

public static class CircusJson
{
    // Relaxed escaping keeps Arabic readable and small. This text goes to MCP only, never into HTML.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static CallToolResult Ok(object value) => Result(value, false);

    public static CallToolResult Error(string code, string message, int? currentVersion = null) =>
        Result(new { error = currentVersion is null
            ? (object)new { code, message }
            : new { code, message, currentVersion } }, true);

    private static CallToolResult Result(object value, bool isError) => new()
    {
        IsError = isError,
        Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, value.GetType(), Options) }]
    };
}
