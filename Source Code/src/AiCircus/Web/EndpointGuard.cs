using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AiCircus.Web;

public class CircusOptions
{
    public string Host { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 5080;
    public bool AllowLocalAddresses { get; set; } = true;
    public string[] AllowedOrigins { get; set; } = [];
    public TunnelOptions Tunnel { get; set; } = new();

    public void Validate()
    {
        if (Tunnel.Enabled && !(Tunnel.Secret.Length >= 64 && Tunnel.Secret.All(char.IsAsciiHexDigit)))
            throw new InvalidOperationException(
                "Circus:Tunnel:Secret must be at least 64 hex characters when the tunnel is enabled.");
        if (Tunnel.Enabled && Tunnel.Port == Port)
            throw new InvalidOperationException("Circus:Tunnel:Port must differ from Circus:Port.");
    }
}

public class TunnelOptions
{
    public bool Enabled { get; set; }
    public int Port { get; set; } = 5081;
    public string PublicHost { get; set; } = "";
    public string Secret { get; set; } = "";
}

/// <summary>Keeps the portal unreachable through the tunnel. Decides by local port, which a client cannot spoof.</summary>
public class EndpointGuard(RequestDelegate next, CircusOptions options)
{
    private static readonly string[] ProxyHeaders = ["Forwarded", "X-Forwarded-For", "CF-Connecting-IP"];

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;

        if (options.Tunnel.Enabled && context.Connection.LocalPort == options.Tunnel.Port)
        {
            var expected = Encoding.UTF8.GetBytes($"/mcp/{options.Tunnel.Secret}");
            var actual = Encoding.UTF8.GetBytes(request.Path.Value ?? "");
            if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            request.Path = "/mcp";
        }
        else if (!IsLocalNetwork(context.Connection.RemoteIpAddress)
                 || ProxyHeaders.Any(request.Headers.ContainsKey)
                 || (options.Tunnel.PublicHost.Length > 0
                     && request.Host.Host.Equals(options.Tunnel.PublicHost, StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (request.Path.StartsWithSegments("/mcp"))
        {
            var origin = request.Headers.Origin.ToString();
            if (origin.Length > 0 && !options.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }
        else
        {
            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; img-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
        }

        await next(context);
    }

    public static bool IsLocalNetwork(IPAddress? address)
    {
        if (address is null) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
                   || (b[0] == 169 && b[1] == 254);
        return address.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
    }
}
