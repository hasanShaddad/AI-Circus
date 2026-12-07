using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AiCircus.Services;

public record SplitSection(int Order, string HeadingPath, byte Level, bool IsContinuation, string Content);

public static class MarkdownSplitter
{
    public static string Normalize(string content) => content.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Cuts at top-level H1-H3. Joining all contents gives back the normalized input.</summary>
    public static List<SplitSection> Split(string content)
    {
        var text = Normalize(content);
        var headings = Markdown.Parse(text).OfType<HeadingBlock>()
            .Where(h => h.Level <= 3)
            .Select(h => (Start: LineStart(text, h.Span.Start), h.Level, Title: Title(h)))
            .ToList();

        var raw = new List<(string Path, byte Level, string Content)>();
        var firstStart = headings.Count > 0 ? headings[0].Start : text.Length;
        var preamble = text[..firstStart];
        if (!string.IsNullOrWhiteSpace(preamble) || headings.Count == 0) raw.Add(("(intro)", 0, preamble));

        var stack = new List<(int Level, string Title)>();
        for (var i = 0; i < headings.Count; i++)
        {
            var (start, level, title) = headings[i];
            // Blank lines before the first heading stay with it, so nothing is lost.
            var from = i == 0 && raw.Count == 0 ? 0 : start;
            var to = i + 1 < headings.Count ? headings[i + 1].Start : text.Length;
            stack.RemoveAll(s => s.Level >= level);
            stack.Add((level, Text.Cut(title, Limits.HeadingChars)));
            raw.Add((string.Join(" > ", stack.Select(s => s.Title)), (byte)level, text[from..to]));
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<SplitSection>();
        foreach (var (path, level, body) in raw)
        {
            var continuation = false;
            foreach (var part in Chunk(body))
            {
                var name = path;
                for (var n = 2; !used.Add(name); n++) name = $"{path} ({n})";
                result.Add(new SplitSection(result.Count + 1, name, level, continuation, part));
                continuation = true;
            }
        }
        return result;
    }

    private static IEnumerable<string> Chunk(string body)
    {
        while (body.Length > Limits.SectionChars)
        {
            var window = body[..Limits.SectionChars];
            var paragraph = window.LastIndexOf("\n\n", StringComparison.Ordinal);
            var line = window.LastIndexOf('\n');
            var cut = paragraph > 0 ? paragraph + 2 : line > 0 ? line + 1 : Text.Cut(body, Limits.SectionChars).Length;
            yield return body[..cut];
            body = body[cut..];
        }
        yield return body;
    }

    private static int LineStart(string text, int position) =>
        position <= 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;

    private static string Title(HeadingBlock heading)
    {
        var sb = new StringBuilder();
        if (heading.Inline is not null)
            foreach (var inline in heading.Inline.Descendants())
                sb.Append(inline switch
                {
                    LiteralInline literal => literal.Content.ToString(),
                    CodeInline code => code.Content,
                    _ => ""
                });
        var title = sb.ToString().Trim();
        return title.Length == 0 ? "(untitled)" : title;
    }
}
