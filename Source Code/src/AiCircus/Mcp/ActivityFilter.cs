using System.Text;
using System.Text.Json;
using AiCircus.Data;
using AiCircus.Services;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AiCircus.Mcp;

public static class ActivityFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) => async (context, ct) =>
    {
        var services = context.Services!;
        var slot = services.GetRequiredService<ActivitySlot>();
        var caller = Caller.From(services.GetRequiredService<IHttpContextAccessor>().HttpContext);
        var tool = context.Params?.Name ?? "";
        var arguments = context.Params?.Arguments;

        CallToolResult result;
        try
        {
            result = await next(context, ct);
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException)
        {
            slot.ErrorCode = "validation_error";
            result = CircusJson.Error("validation_error", "A parameter is missing or has the wrong type.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not McpException)
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger("AiCircus.Mcp")
                .LogError(ex, "Tool {Tool} failed", tool);
            slot.ErrorCode = "internal_error";
            result = CircusJson.Error("internal_error", "The server could not complete the call.");
        }

        await services.GetRequiredService<ActivityLog>().WriteAsync(new Activity
        {
            Time = DateTime.UtcNow,
            User = slot.User ?? caller.User,
            Agent = caller.Agent,
            Tool = tool,
            ItemKey = slot.ItemKey ?? Value(arguments, "key"),
            Query = Summary(arguments),
            ResultCount = slot.ResultCount,
            ResponseBytes = result.Content.OfType<TextContentBlock>().Sum(c => Encoding.UTF8.GetByteCount(c.Text)),
            Outcome = slot.ErrorCode ?? (result.IsError == true ? "error" : "ok")
        });
        return result;
    };

    private static string? Value(IEnumerable<KeyValuePair<string, JsonElement>>? arguments, string name)
    {
        var value = arguments?.FirstOrDefault(a => a.Key == name).Value;
        return value is not { } v || v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null
            : v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
    }

    /// <summary>The request without the content itself.</summary>
    private static string? Summary(IEnumerable<KeyValuePair<string, JsonElement>>? arguments)
    {
        var parts = new[] { "project", "type", "text", "tags", "section", "title", "page", "unreadOnly", "name", "role", "roles", "forAgent", "replyTo", "inbox", "includeReplied", "refresh", "expectedVersion" }
            .Select(name => (name, value: Value(arguments, name)))
            .Where(p => !string.IsNullOrEmpty(p.value))
            .Select(p => $"{p.name}={p.value}");
        var summary = string.Join("; ", parts);
        return summary.Length == 0 ? null : summary;
    }
}
