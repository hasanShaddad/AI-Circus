using System.Net;
using AiCircus.Services;
using AiCircus.Web;

namespace AiCircus.Tests;

public class SplitterTests
{
    private static string Join(IEnumerable<SplitSection> s) => string.Concat(s.Select(x => x.Content));

    [Fact]
    public void Splits_by_headings_and_round_trips()
    {
        var md = "\n\n# Auth\nintro\n## Tokens\n```\n# not a heading\n```\n#### deep\n# المصادقة\nنص\n";
        var sections = MarkdownSplitter.Split(md);
        Assert.Equal(["Auth", "Auth > Tokens", "المصادقة"], sections.Select(s => s.HeadingPath));
        Assert.Equal(md, Join(sections));
    }

    [Fact]
    public void No_headings_gives_one_intro_section()
    {
        var section = Assert.Single(MarkdownSplitter.Split("plain\r\ntext"));
        Assert.Equal(("(intro)", "plain\ntext"), (section.HeadingPath, section.Content));
    }

    [Fact]
    public void Duplicate_paths_stay_unique_ignoring_case()
    {
        var paths = MarkdownSplitter.Split("# Auth (2)\n# Auth\n# auth\n").Select(s => s.HeadingPath).ToList();
        Assert.Equal(paths.Count, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Long_section_is_chunked_without_splitting_surrogates()
    {
        var md = "# T\n" + new string('a', Limits.SectionChars - 5) + string.Concat(Enumerable.Repeat("😀", 50));
        var sections = MarkdownSplitter.Split(md);
        Assert.True(sections.Count > 1);
        Assert.All(sections, s => Assert.True(s.Content.Length <= Limits.SectionChars));
        Assert.All(sections, s => Assert.False(char.IsHighSurrogate(s.Content[^1])));
        Assert.All(sections.Skip(1), s => Assert.True(s.IsContinuation));
        Assert.Equal(md, Join(sections));
    }
}

public class SafetyTests
{
    [Fact]
    public void Like_wildcards_are_escaped() => Assert.Equal(@"%50\%\_\[a\\%", Text.LikePattern(@"50%_[a\"));

    [Fact]
    public void Rendered_markdown_cannot_run_script()
    {
        var html = new SafeMarkdownRenderer().Render(
            "<script>alert(1)</script>\n\n[x](javascript:alert(1))\n\n<img src=x onerror=alert(1)>\n\n![i](data:text/html,x)\n\n**ok**");
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("javascript:", html);
        Assert.DoesNotContain("<img src=\"x\"", html);
        Assert.DoesNotContain("data:", html);
        Assert.Contains("<strong>ok</strong>", html);
    }

    [Theory]
    [InlineData("""
        | البند |
        |---|
        | x |
        """, "<table dir=\"rtl\"")]
    [InlineData("""
        - item
        - عنصر
        """, "<ul dir=\"ltr\"")]
    public void Containers_take_the_direction_of_their_first_letter(string markdown, string expected) =>
        Assert.Contains(expected, new SafeMarkdownRenderer().Render(markdown));

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.5", true)]
    [InlineData("::ffff:10.0.0.2", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    public void Only_local_network_addresses_pass(string address, bool expected) =>
        Assert.Equal(expected, EndpointGuard.IsLocalNetwork(IPAddress.Parse(address)));

    [Fact]
    public void Tunnel_without_a_long_secret_fails_startup() =>
        Assert.Throws<InvalidOperationException>(() =>
            AppHost.Build(["--Circus:Tunnel:Enabled=true", "--Circus:Tunnel:Secret=abc"]));
}
