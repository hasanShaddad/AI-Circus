using AngleSharp.Html.Parser;
using Ganss.Xss;
using Markdig;

namespace AiCircus.Web;

/// <summary>Content is written by agents, so it is untrusted.</summary>
public class SafeMarkdownRenderer
{
    // No UseAdvancedExtensions: generic attributes could add event handlers.
    private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
        .DisableHtml().UsePipeTables().UseTaskLists().Build();

    public string Render(string markdown)
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedSchemes.Clear();
        foreach (var scheme in new[] { "http", "https", "mailto" }) sanitizer.AllowedSchemes.Add(scheme);
        var clean = sanitizer.Sanitize(Markdown.ToHtml(markdown, _pipeline));

        // Direction per block, set after sanitizing so it is not stripped.
        var document = new HtmlParser().ParseDocument($"<body>{clean}</body>");
        foreach (var element in document.Body!.QuerySelectorAll("p,h1,h2,h3,h4,h5,h6,li,td,th,blockquote"))
            element.SetAttribute("dir", "auto");
        // dir="auto" skips children that carry their own dir, so containers need an explicit value.
        foreach (var element in document.Body.QuerySelectorAll("ul,ol,table"))
            element.SetAttribute("dir", StartsRightToLeft(element.TextContent) ? "rtl" : "ltr");
        foreach (var element in document.Body.QuerySelectorAll("pre,code"))
            element.SetAttribute("dir", "ltr");
        return document.Body.InnerHtml;
    }

    private static bool StartsRightToLeft(string text)
    {
        var first = text.FirstOrDefault(char.IsLetter);
        // Hebrew and Arabic blocks, including their presentation forms.
        return (int)first is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFEFC;
    }
}
