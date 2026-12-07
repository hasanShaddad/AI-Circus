using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Html;

namespace AiCircus.Web;

/// <summary>Small view helpers. The CSP forbids inline styles and scripts, so everything is a class or an attribute.</summary>
public static class Ui
{
    /// <summary>Stored times are UTC. The script rewrites them to local, relative text; without it UTC stays.</summary>
    public static IHtmlContent Time(DateTime utc) => new HtmlString(string.Create(CultureInfo.InvariantCulture,
        $"<time datetime=\"{utc:yyyy-MM-ddTHH:mm:ss}Z\" dir=\"auto\">{utc:yyyy-MM-dd HH:mm} UTC</time>"));

    public static string Initial(string name) =>
        string.IsNullOrWhiteSpace(name) ? "?" : StringInfo.GetNextTextElement(name.Trim()).ToUpperInvariant();

    /// <summary>A stable colour class per name, so one person looks the same everywhere.</summary>
    public static string Hue(string name) => "hue" + name.Aggregate(0, (sum, c) => (sum + c) % 6);

    public static string TypeName(string type) => type switch
    {
        "Document" => "وثائق",
        "Rule" => "قواعد",
        "Decision" => "قرارات",
        "Note" => "ملاحظات",
        "Message" => "رسائل",
        "Context" => "سياق",
        _ => type
    };

    public static IHtmlContent Icon(string name)
    {
        var path = name switch
        {
            "agent" => "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8M4 21c0-4 4-6 8-6s8 2 8 6",
            "items" => "M4 5h16M4 12h16M4 19h10",
            "add" => "M12 5v14M5 12h14",
            "bell" => "M6 9a6 6 0 1 1 12 0c0 6 2 7 2 8H4c0-1 2-2 2-8M10 21h4",
            "activity" => "M3 12h4l3 8 4-16 3 8h4",
            "projects" => "M3 6h6l2 2h10v11H3z",
            "roles" => "M8 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8M2 21c0-4 3-6 6-6s6 2 6 6M16 4a4 4 0 0 1 0 7M18 15c2.5.5 4 2.5 4 6",
            "search" => "M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14M16 16l5 5",
            "copy" => "M9 9h11v11H9zM5 15H4V4h11v1",
            "eye" => "M2 12s4-7 10-7 10 7 10 7-4 7-10 7-10-7-10-7M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6",
            "upload" => "M12 16V4M7 9l5-5 5 5M4 20h16",
            _ => ""
        };
        return new HtmlString("<svg class=\"icon\" viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"" +
                              WebUtility.HtmlEncode(path) + "\"/></svg>");
    }
}
