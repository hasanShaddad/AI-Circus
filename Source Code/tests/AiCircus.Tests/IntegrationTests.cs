using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AiCircus.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AiCircus.Tests;

/// <summary>The real app on Kestrel against a temporary database on the local SQL Server.</summary>
public class AppFixture : IAsyncLifetime
{
    private static readonly string Server =
        Environment.GetEnvironmentVariable("CIRCUS_TEST_SERVER") ?? @".\SQLEXPRESS";
    private readonly string _database = "AiCircusTest_" + Guid.NewGuid().ToString("N")[..8];
    private Microsoft.AspNetCore.Builder.WebApplication _app = null!;

    public IServiceProvider Services => _app.Services;
    public string Secret { get; } = new('a', 64);
    public int Port { get; } = FreePort();
    public int TunnelPort { get; } = FreePort();
    public string Connection => $"Server={Server};Database={_database};Integrated Security=True;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        _app = AppHost.Build([
            $"--ConnectionStrings:Circus={Connection}", "--Circus:Host=127.0.0.1", $"--Circus:Port={Port}",
            "--Circus:Tunnel:Enabled=true", $"--Circus:Tunnel:Port={TunnelPort}", $"--Circus:Tunnel:Secret={Secret}",
            "--AllowedHosts=localhost;127.0.0.1;public.example", "--Circus:Tunnel:PublicHost=public.example",
            "--Logging:LogLevel:Default=Warning",
            $"--contentRoot={Path.GetFullPath("../../../../../src/AiCircus")}"
        ]);
        await AppHost.MigrateAsync(_app);
        await _app.StartAsync();
        foreach (var name in new[] { "Mona", "Hany", "Rania", "Tamer", "AuthorAziz", "NotifiedNadia", "x" })
            await AddIdentityAsync(name);
    }

    public Task<int> AddIdentityAsync(string name, string personality = "") =>
        Services.GetRequiredService<AiCircus.Services.IdentityService>().SaveAsync(null, name, personality, "", "", default);

    public async Task DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var db = new CircusDbContext(
            new DbContextOptionsBuilder<CircusDbContext>().UseSqlServer(Connection).Options);
        await db.Database.EnsureDeletedAsync();
    }

    public Task<McpClient> ConnectAsync(string user = "dev1", string agent = "test") =>
        McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri($"http://127.0.0.1:{Port}/mcp?user={user}&agent={agent}"),
            TransportMode = HttpTransportMode.StreamableHttp
        }));

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

public class IntegrationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private static async Task<(bool Error, JsonElement Body, string Raw)> Call(McpClient client, string tool,
        Dictionary<string, object?>? args = null)
    {
        var result = await client.CallToolAsync(tool, args);
        var raw = result.Content.OfType<TextContentBlock>().Single().Text;
        return (result.IsError == true, JsonDocument.Parse(raw).RootElement.Clone(), raw);
    }

    private static Dictionary<string, object?> Note(string title, string content, string type = "Note") => new()
    {
        ["project"] = "demo", ["type"] = type, ["title"] = title, ["content"] = content, ["tags"] = new[] { "Auth" }
    };

    [Fact]
    public async Task Share_between_two_agents_end_to_end()
    {
        await using var claude = await app.ConnectAsync("dev1", "claude-code");
        await using var codex = await app.ConnectAsync("dev2", "codex");

        var tools = await claude.ListToolsAsync();
        Assert.Equal(["get", "get_context", "list_identities", "list_projects", "notifications", "register_agent", "release_identity", "save", "search", "set_role", "update"], tools.Select(t => t.Name).Order());

        var saved = await Call(claude, "save", Note("متطلبات", "# المصادقة\nالرمز ينتهي بعد 15 دقيقة\n## Tokens\nRefresh_100% rotation\n# Other\nx", "Document"));
        Assert.False(saved.Error, saved.Raw);
        var key = saved.Body.GetProperty("key").GetString()!;
        Assert.StartsWith("DEMO-DOC-", key);

        var found = await Call(codex, "search", new() { ["text"] = "الرمز refresh_100%", ["tags"] = new[] { "auth" } });
        Assert.Equal(key, found.Body.GetProperty("results")[0].GetProperty("key").GetString());
        Assert.Contains("المصادقة", found.Raw);
        Assert.DoesNotContain("\\u06", found.Raw);

        var section = await Call(codex, "get", new() { ["key"] = key.ToLowerInvariant(), ["section"] = "المصادقة" });
        var names = section.Body.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("section").GetString());
        Assert.Equal(["المصادقة", "المصادقة > Tokens"], names);

        var whole = await Call(codex, "get", new() { ["key"] = key });
        Assert.Equal(3, whole.Body.GetProperty("sectionCount").GetInt32());

        var first = await Call(claude, "update", new() { ["key"] = key, ["content"] = "# A\nnew", ["expectedVersion"] = 1 });
        Assert.Equal(2, first.Body.GetProperty("version").GetInt32());
        var second = await Call(codex, "update", new() { ["key"] = key, ["content"] = "# B\nlost", ["expectedVersion"] = 1 });
        Assert.True(second.Error);
        Assert.Equal("version_conflict", second.Body.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(2, second.Body.GetProperty("error").GetProperty("currentVersion").GetInt32());

        var projects = await Call(codex, "list_projects");
        Assert.Contains("auth", projects.Raw);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        var page = await http.GetStringAsync($"/Items/Details/{key}");
        Assert.Contains("dev2", page);
        Assert.Contains("claude-code", page);
        Assert.Contains(key, await http.GetStringAsync("/Items?q=new&project=DEMO"));
        Assert.Contains("version_conflict", await http.GetStringAsync("/Activity"));
        Assert.Contains("version_conflict", await http.GetStringAsync("/Activity?handler=Rows"));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/Items/Add")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/css/site.css")).StatusCode);
    }

    [Fact]
    public async Task Unread_only_returns_what_this_agent_has_not_received()
    {
        await using var client = await app.ConnectAsync("shared-label", "claude-code");

        async Task<string> Register(string name) =>
            (await Call(client, "register_agent", new() { ["name"] = name, ["role"] = "developer", ["project"] = "DEMO" })).Body.GetProperty("agentId").GetString()!;
        var writer = await Register("Mona");
        var reader = await Register("Hany");
        Assert.StartsWith("Hany#", reader);

        var args = Note("unread", "# One\nunread-marker\n# Two\n" + new string('x', 5000));
        args["agentId"] = writer;
        var key = (await Call(client, "save", args)).Body.GetProperty("key").GetString()!;

        async Task<bool> IsNew(string agentId)
        {
            var found = await Call(client, "search",
                new() { ["text"] = "unread-marker", ["agentId"] = agentId, ["unreadOnly"] = true });
            return found.Body.GetProperty("results").GetArrayLength() == 1;
        }
        Task Get(string? section) =>
            Call(client, "get", new() { ["key"] = key, ["agentId"] = reader, ["section"] = section });

        Assert.False(await IsNew(writer));
        Assert.True(await IsNew(reader));
        await Get(null); // long item: outline only
        Assert.True(await IsNew(reader));
        await Get("1");
        Assert.True(await IsNew(reader));
        await Get("2");
        Assert.False(await IsNew(reader));

        await Call(client, "update",
            new() { ["key"] = key, ["content"] = "unread-marker v2", ["expectedVersion"] = 1, ["agentId"] = writer });
        Assert.True(await IsNew(reader));

        // Another conversation of the same agent has its own read marks.
        await Call(client, "release_identity", new() { ["agentId"] = reader });
        var again = await Register("Hany");
        Assert.NotEqual(reader, again);
        Assert.True(await IsNew(again));

        var unknown = await Call(client, "get", new() { ["key"] = key, ["agentId"] = "Hany#nope" });
        Assert.Equal("validation_error", unknown.Body.GetProperty("error").GetProperty("code").GetString());

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        foreach (var url in new[] { "/Items?q=unread-marker", $"/Items/Details/{key}", "/Activity" })
        {
            var page = await http.GetStringAsync(url);
            Assert.Contains("Hany", page);
            Assert.DoesNotContain("Hany#", page.Replace("Hany#nope", ""));
        }
    }

    [Fact]
    public async Task Roles_filter_reading_writing_and_notifications()
    {
        await using var client = await app.ConnectAsync("shared-label", "claude-code");
        async Task<System.Text.Json.JsonElement> Body(string tool, Dictionary<string, object?> args) =>
            (await Call(client, tool, args)).Body;
        static string Code(System.Text.Json.JsonElement body) => body.GetProperty("error").GetProperty("code").GetString()!;
        static List<string?> Keys(System.Text.Json.JsonElement body, string list) =>
            body.GetProperty(list).EnumerateArray().Select(r => r.GetProperty("key").GetString()).ToList();
        async Task<string> Register(string name, string role) =>
            (await Body("register_agent", new() { ["name"] = name, ["role"] = role, ["project"] = "DEMO" })).GetProperty("agentId").GetString()!;

        var roles = (await Body("list_projects", [])).GetProperty("roles").EnumerateArray().Select(r => r.GetString());
        Assert.Equal(["PO", "BA", "Developer", "Tester", "Tech Lead", "Architect", "PM", "QC Leader"], roles.Take(8));
        Assert.Equal("validation_error", Code(await Body("register_agent", new() { ["name"] = "x", ["role"] = "Wizard", ["project"] = "DEMO" })));

        var writer = await Register("Rania", "BA");
        var tester = await Register("Tamer", "tester");

        async Task<string> Save(string title, string[]? targets)
        {
            var args = Note(title, "role-marker");
            args["agentId"] = writer;
            args["roles"] = targets;
            return (await Body("save", args)).GetProperty("key").GetString()!;
        }
        var forTester = await Save("for tester", ["TESTER"]);
        var forDeveloper = await Save("for developer", ["Developer"]);
        var forAll = await Save("for all", null);

        var found = Keys(await Body("search", new() { ["text"] = "role-marker", ["role"] = "Tester" }), "results");
        Assert.Equal(new[] { forTester, forAll }.Order(), found.Order());

        // Other tests add items for everyone, so only this test's keys are compared.
        async Task<List<string?>> Pull(string agentId)
        {
            var all = new List<string?>();
            System.Text.Json.JsonElement body;
            do
            {
                body = await Body("notifications", new() { ["agentId"] = agentId });
                all.AddRange(Keys(body, "items"));
            } while (body.GetProperty("hasMore").GetBoolean());
            return all.Where(k => k == forTester || k == forDeveloper || k == forAll).ToList();
        }
        Assert.Equal(new[] { forTester, forAll }.Order(), (await Pull(tester)).Order());
        // The marker belongs to the name, so a new conversation of the same user is not told again.
        await Body("release_identity", new() { ["agentId"] = tester });
        tester = await Register("Tamer", "Tester");
        Assert.Empty(await Pull(tester));
        Assert.Empty(await Pull(writer));

        await Body("update", new()
        {
            ["key"] = forDeveloper, ["content"] = "role-marker v2", ["expectedVersion"] = 1,
            ["agentId"] = writer, ["roles"] = new[] { "Tester" }
        });
        Assert.Equal([forDeveloper], await Pull(tester));

        await Body("set_role", new() { ["agentId"] = tester, ["role"] = "PM" });
        Assert.Equal([forAll], await Pull(tester));

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        var page = await http.GetStringAsync("/Notifications?role=Developer");
        Assert.Contains(forAll, page);
        Assert.DoesNotContain(forTester, page);
        Assert.Contains("QC Leader", await http.GetStringAsync("/Roles"));
        var items = await http.GetStringAsync("/Items?q=role-marker&role=PM");
        Assert.Contains(forAll, items);
        Assert.DoesNotContain(forTester, items);
        Assert.Contains("Tester", await http.GetStringAsync($"/Items/Details/{forTester}"));
        Assert.Contains("Targets", await http.GetStringAsync("/Items/Add"));
    }

    [Fact]
    public async Task Admin_adds_a_project_and_agents_can_save_in_it()
    {
        var items = app.Services.GetRequiredService<AiCircus.Services.ItemService>();
        Assert.Equal("CIRCUT-TEST", await items.AddProjectAsync(" circut-test ", "Circus test"));
        foreach (var bad in new[] { "all", "1x", "a b", new string('a', 21), "circut-test" })
            await Assert.ThrowsAsync<AiCircus.Services.CircusException>(() => items.AddProjectAsync(bad, "n"));

        await using var client = await app.ConnectAsync("dev1", "claude-code");
        var args = Note("in new project", "x", "Rule");
        args["project"] = "circut-test";
        var saved = await Call(client, "save", args);
        Assert.Equal("CIRCUT-TEST-RULE-001", saved.Body.GetProperty("key").GetString());

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        Assert.Contains("CIRCUT-TEST", await http.GetStringAsync("/Projects"));
    }

    [Fact]
    public async Task Portal_separates_readers_from_notified_and_skips_the_author()
    {
        await using var client = await app.ConnectAsync("x", "claude-code");
        async Task<string> Register(string name) => (await Call(client, "register_agent",
            new() { ["name"] = name, ["role"] = "Architect", ["project"] = "DEMO" })).Body.GetProperty("agentId").GetString()!;
        var author = await Register("AuthorAziz");
        var notified = await Register("NotifiedNadia");

        var args = Note("headline only", "who-read-marker");
        args["agentId"] = author;
        var key = (await Call(client, "save", args)).Body.GetProperty("key").GetString()!;
        while ((await Call(client, "notifications", new() { ["agentId"] = notified }))
               .Body.GetProperty("hasMore").GetBoolean()) { }

        var agents = app.Services.GetRequiredService<AiCircus.Services.AgentService>();
        var news = app.Services.GetRequiredService<AiCircus.Services.NotificationService>();
        Assert.Empty((await agents.ReaderNamesAsync([key]))[key]);
        Assert.Equal(["NotifiedNadia"], (await news.NotifiedNamesAsync([key]))[key]);

        await Call(client, "get", new() { ["key"] = key, ["agentId"] = notified });
        await Call(client, "get", new() { ["key"] = key, ["agentId"] = author });
        Assert.Equal(["NotifiedNadia"], (await agents.ReaderNamesAsync([key]))[key]);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        Assert.Contains("NotifiedNadia", await http.GetStringAsync("/Items?q=who-read-marker"));
        Assert.Contains("NotifiedNadia", await http.GetStringAsync($"/Items/Details/{key}"));
    }

    private static string? ErrorCode(JsonElement body) =>
        body.TryGetProperty("error", out var error) ? error.GetProperty("code").GetString() : null;

    private static async Task<JsonElement> Register(McpClient client, string name, string role, string project = "DEMO") =>
        (await Call(client, "register_agent", new() { ["name"] = name, ["role"] = role, ["project"] = project })).Body;

    private static string Id(JsonElement registration) => registration.GetProperty("agentId").GetString()!;

    private static List<string?> RuleTitles(JsonElement registration) => registration.GetProperty("context")
        .GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("title").GetString()).ToList();

    [Fact]
    public async Task One_identity_is_held_by_one_conversation_until_released()
    {
        var identity = await app.AddIdentityAsync("Sam Carter", "calm and exact");
        await using var client = await app.ConnectAsync("x", "claude-code");

        Assert.Equal("not_found", ErrorCode(await Register(client, "Nobody", "BA")));
        Assert.Equal("validation_error", ErrorCode(await Register(client, "Sam Carter", "BA", "ALL")));

        var ba = await Register(client, "sam carter", "BA");
        Assert.Equal("Sam Carter", ba.GetProperty("name").GetString());
        Assert.Equal("identity_in_use", ErrorCode(await Register(client, "Sam Carter", "Developer")));
        var listed = await Call(client, "list_identities");
        Assert.Contains("\"name\":\"Sam Carter\",\"communicationStyle\":\"\",\"status\":\"in_use\"", listed.Raw);

        // Different identities share a role.
        await app.AddIdentityAsync("Second BA");
        Assert.Null(ErrorCode(await Register(client, "Second BA", "BA")));

        Assert.False((await Call(client, "release_identity", new() { ["agentId"] = Id(ba) })).Error);
        Assert.Equal("session_released",
            ErrorCode((await Call(client, "search", new() { ["agentId"] = Id(ba) })).Body));

        var developer = await Register(client, "Sam Carter", "Developer");
        Assert.Equal("Developer", developer.GetProperty("context").GetProperty("role").GetProperty("name").GetString());
        Assert.Equal("calm and exact",
            developer.GetProperty("context").GetProperty("identity").GetProperty("personality").GetString());

        // The admin's button.
        var service = app.Services.GetRequiredService<AiCircus.Services.IdentityService>();
        await Assert.ThrowsAsync<AiCircus.Services.CircusException>(() => service.SaveAsync(identity, "Renamed", "", "", "", default));
        Assert.True(await service.ForceReleaseAsync(identity));
        Assert.Equal("session_released",
            ErrorCode((await Call(client, "get_context", new() { ["agentId"] = Id(developer) })).Body));

        // Simultaneous registrations: the database lets one win.
        var race = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Register(client, "Sam Carter", "PM")));
        Assert.Single(race, r => ErrorCode(r) is null);
        Assert.All(race.Where(r => ErrorCode(r) is not null), r => Assert.Equal("identity_in_use", ErrorCode(r)));
    }

    [Fact]
    public async Task Context_holds_only_applicable_rules_and_stays_until_refreshed()
    {
        await app.AddIdentityAsync("Scoped Sam");
        await app.AddIdentityAsync("Other Omar");
        var items = app.Services.GetRequiredService<AiCircus.Services.ItemService>();
        await items.AddProjectAsync("SCOPE-A", "a");
        await items.AddProjectAsync("SCOPE-B", "b");
        await using var client = await app.ConnectAsync("x", "claude-code");

        async Task<JsonElement> Rule(string project, string title, string[]? roles = null, string? forAgent = null,
            string type = "Rule") => (await Call(client, "save", new()
            {
                ["project"] = project, ["type"] = type, ["title"] = title, ["content"] = "scope-marker " + title,
                ["roles"] = roles, ["forAgent"] = forAgent
            })).Body;
        static string Key(JsonElement body) => body.GetProperty("key").GetString()!;

        var global = Key(await Rule("ALL", "scope global"));
        Assert.StartsWith("ALL-RULE-", global);
        await Rule("ALL", "scope developers", ["Developer"]);
        await Rule("ALL", "scope architects", ["Architect"]);
        await Rule("SCOPE-A", "scope project a");
        await Rule("SCOPE-B", "scope project b");
        await Rule("ALL", "scope sam", forAgent: "Scoped Sam");
        var omar = Key(await Rule("SCOPE-A", "scope omar", forAgent: "Other Omar"));

        Assert.Equal("duplicate_rule", ErrorCode(await Rule("SCOPE-A", "Scope Global")));
        Assert.Equal("duplicate_rule", ErrorCode(await Rule("ALL", "scope developers", ["Developer", "Tester"])));
        Assert.Null(ErrorCode(await Rule("ALL", "scope developers", ["Tester"])));
        Assert.Equal("validation_error", ErrorCode(await Rule("ALL", "not a rule", type: "Note")));
        Assert.Equal("validation_error", ErrorCode(await Rule("SCOPE-A", "n", forAgent: "Scoped Sam", type: "Note")));
        Assert.Equal("not_found", ErrorCode(await Rule("ALL", "unknown agent", forAgent: "Ghost")));

        var sam = await Register(client, "Scoped Sam", "Developer", "SCOPE-A");
        List<string?> Mine(JsonElement r) => RuleTitles(r).Where(t => t!.StartsWith("scope ")).Order().ToList();
        var expected = new List<string?> { "scope developers", "scope global", "scope project a", "scope sam" };
        Assert.Equal(expected, Mine(sam));

        var search = await Call(client, "search", new() { ["text"] = "scope-marker", ["agentId"] = Id(sam) });
        Assert.DoesNotContain(omar, search.Raw);
        var others = await Call(client, "search",
            new() { ["text"] = "scope-marker", ["agentId"] = Id(sam), ["forAgent"] = "Other Omar", ["project"] = "SCOPE-A" });
        Assert.Contains(omar, others.Raw);
        Assert.Contains(global, others.Raw);

        // Rules delivered with the context count as read.
        var unread = await Call(client, "search",
            new() { ["text"] = "scope-marker", ["agentId"] = Id(sam), ["unreadOnly"] = true, ["role"] = "Developer", ["project"] = "SCOPE-A" });
        Assert.Empty(unread.Body.GetProperty("results").EnumerateArray());

        // Changes reach new assignments only.
        await items.SetRuleActiveAsync(global, false);
        await Rule("SCOPE-A", "scope added later");
        var same = (await Call(client, "get_context", new() { ["agentId"] = Id(sam) })).Body;
        Assert.Equal(expected, Mine(same));
        var refreshed = (await Call(client, "get_context", new() { ["agentId"] = Id(sam), ["refresh"] = true })).Body;
        Assert.Equal(["scope added later", "scope developers", "scope project a", "scope sam"], Mine(refreshed));
        Assert.DoesNotContain(global,
            (await Call(client, "search", new() { ["text"] = "scope-marker", ["agentId"] = Id(sam) })).Raw);

        // Another role and project in the same conversation.
        var moved = (await Call(client, "set_role",
            new() { ["agentId"] = Id(sam), ["role"] = "Architect", ["project"] = "SCOPE-B" })).Body;
        Assert.Equal(["scope architects", "scope project b", "scope sam"], Mine(moved));

        // Delete: gone everywhere, and the key is not given out again.
        await items.DeleteRuleAsync(omar);
        Assert.Equal("not_found", ErrorCode((await Call(client, "get", new() { ["key"] = omar })).Body));
        Assert.NotEqual(omar, Key(await Rule("SCOPE-A", "scope omar", forAgent: "Other Omar")));

        // Re-enabling must not create a duplicate.
        await Rule("ALL", "scope global");
        await Assert.ThrowsAsync<AiCircus.Services.CircusException>(() => items.SetRuleActiveAsync(global, true));

        var projects = await Call(client, "list_projects");
        Assert.DoesNotContain("\"key\":\"ALL\"", projects.Raw);
    }

    [Fact]
    public async Task Agents_send_and_reply_to_messages()
    {
        await app.AddIdentityAsync("default/Sender");
        await app.AddIdentityAsync("Msg Receiver");
        await app.AddIdentityAsync("Msg Bystander");
        await using var client = await app.ConnectAsync("x", "claude-code");
        var from = await Register(client, "default/Sender", "BA");
        var to = await Register(client, "Msg Receiver", "Developer");
        var other = await Register(client, "Msg Bystander", "Developer");

        async Task<JsonElement> Send(JsonElement agent, string forAgent, string title, string project = "DEMO") =>
            (await Call(client, "save", new()
            {
                ["project"] = project, ["type"] = "Message", ["title"] = title, ["content"] = "msg-marker",
                ["forAgent"] = forAgent, ["agentId"] = Id(agent)
            })).Body;
        async Task<string> Raw(string tool, JsonElement agent) => (await Call(client, tool,
            new() { ["agentId"] = Id(agent), ["project"] = "DEMO" })).Raw;

        async Task<string> News(JsonElement agent)
        {
            var all = "";
            while (true)
            {
                var page = await Call(client, "notifications", new() { ["agentId"] = Id(agent), ["project"] = "DEMO" });
                all += page.Raw;
                if (!page.Body.GetProperty("hasMore").GetBoolean()) return all;
            }
        }

        var key = (await Send(from, "Msg Receiver", "question")).GetProperty("key").GetString()!;
        Assert.StartsWith("DEMO-MSG-", key);
        Assert.Contains(key, await News(to));
        Assert.DoesNotContain(key, await News(other));
        Assert.Contains(key, await Raw("search", to));
        Assert.Contains(key, await Raw("search", from));
        Assert.DoesNotContain(key, await Raw("search", other));

        var reply = (await Send(to, "default/Sender", $"Re: {key} answer")).GetProperty("key").GetString()!;
        Assert.Contains(reply, await News(from));
        Assert.Equal("validation_error", ErrorCode(await Send(from, "Msg Receiver", "all", "ALL")));

        // To a role, or to the whole project.
        async Task<JsonElement> Broadcast(string title, string[]? roles, string? forAgent = null) =>
            (await Call(client, "save", new()
            {
                ["project"] = "DEMO", ["type"] = "Message", ["title"] = title, ["content"] = "msg-marker",
                ["roles"] = roles, ["forAgent"] = forAgent, ["agentId"] = Id(from)
            })).Body;
        var toTesters = (await Broadcast("testers", ["Tester"])).GetProperty("key").GetString()!;
        var toAll = (await Broadcast("everyone", null)).GetProperty("key").GetString()!;
        var developer = await News(to);
        Assert.Contains(toAll, developer);
        Assert.DoesNotContain(toTesters, developer);
        await app.AddIdentityAsync("Msg Tester");
        var tester = await News(await Register(client, "Msg Tester", "Tester"));
        Assert.Contains(toTesters, tester);
        Assert.Contains(toAll, tester);
        Assert.Equal("validation_error", ErrorCode(await Broadcast("both", ["Tester"], "Msg Receiver")));

        // A reply closes the original: gone from the inbox unless everything is asked for.
        async Task<string> Search(JsonElement agent, string option) => (await Call(client, "search",
            new() { ["text"] = "msg-marker", ["type"] = "Message", ["agentId"] = Id(agent), [option] = true })).Raw;
        async Task<JsonElement> Reply(JsonElement agent, string original) => (await Call(client, "save", new()
        {
            ["project"] = "DEMO", ["type"] = "Message", ["title"] = "Re: " + original, ["content"] = "answer",
            ["forAgent"] = "default/Sender", ["replyTo"] = original, ["agentId"] = Id(agent)
        })).Body;
        var open = (await Send(from, "Msg Receiver", "please answer")).GetProperty("key").GetString()!;
        Assert.Contains(open, await Search(to, "inbox"));
        Assert.DoesNotContain(open, await Search(from, "inbox"));
        Assert.Equal("validation_error", ErrorCode(await Reply(from, open)));
        Assert.Equal("validation_error", ErrorCode(await Reply(other, open)));
        Assert.Null(ErrorCode(await Reply(to, open)));
        Assert.DoesNotContain($"\"key\":\"{open}\"", await Search(to, "inbox"));
        Assert.Contains($"\"key\":\"{open}\"", await Search(to, "includeReplied"));
        Assert.DoesNotContain($"\"key\":\"{open}\"", await Search(other, "includeReplied"));
    }

    [Fact]
    public async Task Portal_manages_agents_role_responsibilities_and_rules()
    {
        var id = await app.AddIdentityAsync("Portal Pat", "portal-personality");
        var roles = app.Services.GetRequiredService<AiCircus.Services.RoleService>();
        await roles.SetResponsibilitiesAsync("QC Leader", "portal-responsibility");
        var items = app.Services.GetRequiredService<AiCircus.Services.ItemService>();
        var rule = (await items.SaveAsync("ALL", "Rule", "portal rule", "body", null, null, ["QC Leader"],
            new AiCircus.Services.Caller("t", "portal"))).Key;

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{app.Port}") };
        Assert.Contains("Portal Pat", await http.GetStringAsync("/Identities"));
        Assert.Contains("portal-personality", await http.GetStringAsync($"/Identities/Edit/{id}"));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/Identities/Edit")).StatusCode);
        var role = await http.GetStringAsync("/Roles/QC%20Leader");
        Assert.Contains("portal-responsibility", role);
        Assert.Contains(rule, role);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/Roles/Wizard")).StatusCode);
        Assert.Contains("name=\"content\"", await http.GetStringAsync($"/Items/Details/{rule}"));
        Assert.Contains(rule, await http.GetStringAsync("/Items?type=Rule&agent=Portal%20Pat"));
        Assert.Contains("Portal Pat", await http.GetStringAsync("/Items/Add?type=Rule&project=ALL&forAgent=Portal%20Pat"));

        // The buttons are real form posts with antiforgery.
        var page = await http.GetStringAsync($"/Items/Details/{rule}");
        var token = System.Text.RegularExpressions.Regex.Match(page, "__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
        var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var browser = new HttpClient(handler) { BaseAddress = http.BaseAddress };
        page = await browser.GetStringAsync($"/Items/Details/{rule}");
        token = System.Text.RegularExpressions.Regex.Match(page, "__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)").Groups[1].Value;
        async Task Post(string url, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = token;
            (await browser.PostAsync(url, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        await Post($"/Items/Details/{rule}?handler=Edit",
            new() { ["content"] = "edited-in-portal", ["expectedVersion"] = "1", ["targets"] = "Tester", ["user"] = "admin" });
        var view = await items.GetAsync(rule);
        Assert.Equal((2, "edited-in-portal"), (view.Version, view.Content));
        Assert.Equal(["Tester"], view.Roles);
        // Each rule sits in one table, kept in step with the item.
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<CircusDbContext>>().CreateDbContextAsync();
        Assert.Equal("Tester", (await db.RoleRules.SingleAsync(r => r.ItemKey == rule)).Role);
        Assert.False(await db.ProjectRules.AnyAsync(r => r.ItemKey == rule));
        var own = (await items.SaveAsync("ALL", "Rule", "portal own", "body", null, null, ["PO"],
            new AiCircus.Services.Caller("t", "portal"), default, "Portal Pat")).Key;
        Assert.Equal(id, (await db.AgentRules.SingleAsync(r => r.ItemKey == own)).IdentityId);
        Assert.False(await db.RoleRules.AnyAsync(r => r.ItemKey == own));
        Assert.Contains($"/Items/Details/{own}?edit=true", await http.GetStringAsync($"/Identities/Edit/{id}"));

        await Post($"/Items/Details/{rule}?handler=Active&active=False", []);
        Assert.False((await items.GetAsync(rule)).Active);
        await Post($"/Items/Details/{rule}?handler=Delete", []);
        await Assert.ThrowsAsync<AiCircus.Services.CircusException>(() => items.GetAsync(rule));
        Assert.False(await db.RoleRules.AnyAsync(r => r.ItemKey == rule));

        await using var client = await app.ConnectAsync("x", "claude-code");
        Assert.Null(ErrorCode(await Register(client, "Portal Pat", "PO")));
        await Post($"/Identities?handler=Release&id={id}", []);
        Assert.Null(ErrorCode(await Register(client, "Portal Pat", "PO")));
    }

    [Fact]
    public async Task Upgrade_turns_old_names_into_identities_and_keeps_data()
    {
        var connection = app.Connection.Replace("Database=AiCircusTest_", "Database=AiCircusTestUp_");
        var options = new DbContextOptionsBuilder<CircusDbContext>().UseSqlServer(connection).Options;
        await using var db = new CircusDbContext(options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("NotificationDeliveries");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO AgentSessions (Id, Name, Tool, Role, CreatedAt) VALUES
                    (N'Mido#1', N'Mido', N't', N'BA', SYSUTCDATETIME()), (N'mido#2', N'mido', N't', N'PO', SYSUTCDATETIME());
                INSERT INTO Items ([Key], ProjectKey, [Type], Seq, Title, Description, Tags, Roles, [Version], CreatedBy, CreatedWith, UpdatedAt)
                VALUES (N'DEMO-RULE-001', N'DEMO', N'Rule', 1, N'old', N'', N'', N'', 1, N'Mido', N't', SYSUTCDATETIME());
                """);
            await migrator.MigrateAsync();

            Assert.Single(await db.Identities.Where(i => !i.Name.StartsWith("default/")).ToListAsync());
            Assert.Equal(8, await db.Identities.CountAsync(i => i.Name.StartsWith("default/")));
            Assert.All(await db.Roles.ToListAsync(), r => Assert.NotEmpty(r.Responsibilities));
            Assert.All(await db.AgentSessions.ToListAsync(), s => Assert.True(s.ReleasedAt is not null && s.IdentityId is not null));
            Assert.True((await db.Items.SingleAsync()).IsActive);
            Assert.Equal("DEMO-RULE-001", (await db.ProjectRules.SingleAsync()).ItemKey);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Search_pages_reach_every_match()
    {
        await using var client = await app.ConnectAsync("pager", "agent-x");
        for (var i = 0; i < 12; i++)
            Assert.False((await Call(client, "save", Note($"rule {i}", "paging-marker", "Rule"))).Error);

        var args = new Dictionary<string, object?> { ["text"] = "paging-marker", ["type"] = "Rule" };
        var first = (await Call(client, "search", args)).Body;
        args["page"] = 2;
        var second = (await Call(client, "search", args)).Body;

        static IEnumerable<string?> Keys(System.Text.Json.JsonElement body) =>
            body.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("key").GetString());

        Assert.True(first.GetProperty("hasMore").GetBoolean());
        Assert.False(second.GetProperty("hasMore").GetBoolean());
        Assert.Equal(12, Keys(first).Concat(Keys(second)).Distinct().Count());
    }

    [Fact]
    public async Task Errors_are_coded_and_every_call_is_logged()
    {
        await using var client = await app.ConnectAsync("logger", "agent-x");
        var badType = await Call(client, "save", Note("t", "c", "Task"));
        var missing = await Call(client, "get", new() { ["key"] = new string('K', 80) });
        var noParam = await Call(client, "save", new() { ["project"] = "DEMO" });
        var empty = await Call(client, "search", new() { ["text"] = "zzzz-nothing" });

        Assert.Equal("validation_error", badType.Body.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("not_found", missing.Body.GetProperty("error").GetProperty("code").GetString());
        Assert.True(noParam.Error);
        Assert.False(empty.Error);

        await using var db = new CircusDbContext(
            new DbContextOptionsBuilder<CircusDbContext>().UseSqlServer(app.Connection).Options);
        var rows = await db.Activity.Where(a => a.User == "logger").OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(["validation_error", "not_found", "validation_error", "ok"], rows.Select(r => r.Outcome));
        Assert.Equal([null, null, null, 0], rows.Select(r => r.ResultCount));
        Assert.All(rows, r => Assert.True(r.ResponseBytes > 0));
        Assert.Equal(32, rows[1].ItemKey!.Length);
    }

    [Fact]
    public async Task Concurrent_saves_get_unique_keys_and_one_update_wins()
    {
        await using var client = await app.ConnectAsync();
        var saves = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => Call(client, "save", Note($"n{i}", "body", "Rule"))));
        Assert.All(saves, s => Assert.False(s.Error, s.Raw));
        var keys = saves.Select(s => s.Body.GetProperty("key").GetString()!).ToList();
        Assert.Equal(20, keys.Distinct().Count());

        var updates = await Task.WhenAll(Enumerable.Range(0, 5).Select(i =>
            Call(client, "update", new() { ["key"] = keys[0], ["content"] = $"v{i}", ["expectedVersion"] = 1 })));
        Assert.Single(updates, u => !u.Error);
    }

    [Fact]
    public async Task Large_sections_are_capped_and_the_rest_is_listed()
    {
        await using var client = await app.ConnectAsync();
        var content = "# Big\n" + string.Concat(Enumerable.Range(0, 5).Select(i => $"## P{i}\n{new string('x', 6000)}\n"));
        var saved = await Call(client, "save", Note("big", content, "Context"));
        var section = await Call(client, "get", new() { ["key"] = saved.Body.GetProperty("key").GetString(), ["section"] = "1" });
        Assert.Equal([4, 5, 6], section.Body.GetProperty("remainingOrders").EnumerateArray().Select(x => x.GetInt32()));
    }

    [Theory]
    [InlineData(true, "/")]
    [InlineData(true, "/Items")]
    [InlineData(true, "/mcp")]
    [InlineData(true, "/css/site.css")]
    [InlineData(true, "/mcp/wrong")]
    public async Task Tunnel_port_hides_everything_but_the_secret(bool tunnel, string path)
    {
        using var http = new HttpClient();
        var response = await http.GetAsync($"http://127.0.0.1:{(tunnel ? app.TunnelPort : app.Port)}{path}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Tunnel_secret_path_serves_mcp()
    {
        await using var client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri($"http://127.0.0.1:{app.TunnelPort}/mcp/{app.Secret}?user=u&agent=chatgpt"),
            TransportMode = HttpTransportMode.StreamableHttp
        }));
        Assert.Equal(11, (await client.ListToolsAsync()).Count);
    }

    [Theory]
    [InlineData("Host", "evil.example", HttpStatusCode.BadRequest)]
    [InlineData("Host", "public.example", HttpStatusCode.Forbidden)]
    [InlineData("X-Forwarded-For", "1.2.3.4", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "http://evil.example", HttpStatusCode.Forbidden)]
    public async Task Suspicious_requests_are_rejected(string header, string value, HttpStatusCode expected)
    {
        using var http = new HttpClient();
        var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{app.Port}/mcp")
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation(header, value);
        Assert.Equal(expected, (await http.SendAsync(request)).StatusCode);
    }
}
