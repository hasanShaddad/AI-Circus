using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using AiCircus.Data;
using AiCircus.Mcp;
using AiCircus.Services;
using AiCircus.Web;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.AspNetCore;

namespace AiCircus;

public static class AppHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(AppHost).Assembly.GetName().Name
        });

        // Machine-specific settings (not in git). Environment variables and arguments still win.
        builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

        var options = builder.Configuration.GetSection("Circus").Get<CircusOptions>() ?? new CircusOptions();
        options.Validate();

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = Limits.RequestBytes;
            if (options.Host == "0.0.0.0") kestrel.ListenAnyIP(options.Port);
            else kestrel.Listen(IPAddress.Parse(options.Host), options.Port);
            if (options.Tunnel.Enabled) kestrel.Listen(IPAddress.Loopback, options.Tunnel.Port);
        });

        // AllowedHosts stays an explicit list; this adds the laptop's own names so colleagues can connect.
        if (options.AllowLocalAddresses)
            builder.Services.PostConfigure<HostFilteringOptions>(filtering =>
                filtering.AllowedHosts = [.. filtering.AllowedHosts, .. LocalHostNames()]);

        builder.Services.AddSingleton(options);
        builder.Services.AddDbContextFactory<CircusDbContext>(db =>
            db.UseSqlServer(builder.Configuration.GetConnectionString("Circus")));
        builder.Services.AddSingleton<ItemService>();
        builder.Services.AddSingleton<SearchService>();
        builder.Services.AddSingleton<ActivityLog>();
        builder.Services.AddSingleton<AgentService>();
        builder.Services.AddSingleton<RoleService>();
        builder.Services.AddSingleton<IdentityService>();
        builder.Services.AddSingleton<NotificationService>();
        builder.Services.AddSingleton<SafeMarkdownRenderer>();
        builder.Services.AddScoped<ActivitySlot>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));
        builder.Services.AddRazorPages();
        builder.Services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = Limits.RequestBytes);
        builder.Services.AddMcpServer()
            .WithHttpTransport(transport => transport.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<CircusTools>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(ActivityFilter.Create));

        var app = builder.Build();

        app.UseMiddleware<EndpointGuard>();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseAntiforgery();
        app.MapGet("/", () => Results.Redirect("/Items"));
        app.MapRazorPages();
        app.MapMcp("/mcp");
        return app;
    }

    public static async Task MigrateAsync(WebApplication app)
    {
        await EnsureDatabaseAsync(app.Configuration.GetConnectionString("Circus")!);
        var factory = app.Services.GetRequiredService<IDbContextFactory<CircusDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    /// <summary>
    /// Creates the database with its collation and snapshot reads before any table exists.
    /// Both need exclusive access, so they cannot run inside a migration.
    /// </summary>
    private static async Task EnsureDatabaseAsync(string connectionString)
    {
        var target = new SqlConnectionStringBuilder(connectionString);
        var name = target.InitialCatalog;
        target.InitialCatalog = "master";
        await using var connection = new SqlConnection(target.ConnectionString);
        await connection.OpenAsync();

        await using var exists = new SqlCommand("SELECT DB_ID(@name)", connection);
        exists.Parameters.AddWithValue("@name", name);
        if (await exists.ExecuteScalarAsync() is not DBNull) return;

        var quoted = new SqlCommandBuilder().QuoteIdentifier(name);
        await using var create = new SqlCommand(
            $"CREATE DATABASE {quoted} COLLATE Latin1_General_100_CI_AS_SC; " +
            $"ALTER DATABASE {quoted} SET READ_COMMITTED_SNAPSHOT ON;", connection);
        await create.ExecuteNonQueryAsync();
    }

    public static IEnumerable<string> LocalHostNames()
    {
        yield return Environment.MachineName;
        foreach (var address in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(n => n.OperationalStatus == OperationalStatus.Up)
                     .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                     .Select(a => a.Address)
                     .Where(a => a.AddressFamily == AddressFamily.InterNetwork && EndpointGuard.IsLocalNetwork(a)))
            yield return address.ToString();
    }
}
