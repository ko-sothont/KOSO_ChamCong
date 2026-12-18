using System.Net;
using KDSO.ChamCong.Web.Components.Account;
using KDSO.ChamCong.Web.Components.Pages;

namespace KDSO.ChamCong.Web;

/// <summary>Config section ExternalAccess (DECISIONS 38).</summary>
public sealed class ExternalAccessOptions
{
    /// <summary>Public host name served through the Cloudflare tunnel, e.g. nghiphep.example.com. Empty = off.</summary>
    public string? Host { get; set; }
    /// <summary>IPs of machines running cloudflared besides this server (loopback is always trusted).</summary>
    public string[] TunnelProxies { get; set; } = [];
}

/// <summary>
/// DECISIONS 38: requests from the internet (through the Cloudflare tunnel) reach only Nghỉ phép and the sign-in pages.
/// Enforced twice: by path here (HTTP) and by page type in Routes.razor (Blazor navigation does not go through HTTP).
/// </summary>
public static class ExternalGate
{
    public const string LeavePath = "/nghi-phep";
    private const string CfHeader = "Cf-Connecting-IP";

    private static readonly string[] Pages = [LeavePath, "/dang-nhap", "/kich-hoat", "/dang-xuat", "/account/login", "/account/activate", "/chinh-sach-bao-mat",
        "/account/google", "/account/google/done", GoogleAuth.CallbackPath, "/not-found", "/Error"];
    private static readonly string[] Prefixes = ["/_framework/", "/_content/", "/_blazor"];
    private static readonly string[] AssetExt = [".css", ".js", ".mjs", ".map", ".png", ".svg", ".ico", ".woff", ".woff2", ".webmanifest"];
    private static readonly HashSet<Type> AllowedPages = [typeof(NghiPhep), typeof(Login), typeof(Activate), typeof(Privacy), typeof(NotFound), typeof(Error)];

    private static bool FromTunnel(HttpContext c, ExternalAccessOptions o)
    {
        if (!c.Request.Headers.ContainsKey(CfHeader) || c.Connection.RemoteIpAddress is not { } ip) return false;
        if (IPAddress.IsLoopback(ip)) return true;
        var s = (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
        return o.TunnelProxies.Contains(s);
    }

    public static bool IsExternal(HttpContext c, ExternalAccessOptions o) =>
        (!string.IsNullOrWhiteSpace(o.Host) && string.Equals(c.Request.Host.Host, o.Host.Trim(), StringComparison.OrdinalIgnoreCase))
        || FromTunnel(c, o);

    /// <summary>Real client IP: the tunnel's header when the request comes from the tunnel machine, else the connection IP.</summary>
    public static string ClientIp(HttpContext c, ExternalAccessOptions o) =>
        FromTunnel(c, o) ? c.Request.Headers[CfHeader].ToString() : c.Connection.RemoteIpAddress?.ToString() ?? "?";

    public static bool PathAllowed(string path)
    {
        var p = path.Length > 1 ? path.TrimEnd('/') : path;
        if (Pages.Any(x => string.Equals(p, x, StringComparison.OrdinalIgnoreCase))) return true;
        if (Prefixes.Any(x => p.StartsWith(x, StringComparison.OrdinalIgnoreCase))) return true;
        var ext = Path.GetExtension(p);
        return ext.Length > 0 && AssetExt.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    public static bool PageAllowed(Type pageType) => AllowedPages.Contains(pageType);

    public static Task Middleware(HttpContext c, RequestDelegate next, ExternalAccessOptions o)
    {
        // The browser talks https to Cloudflare; cloudflared forwards plain http on this machine. Treat it as https so
        // HTTPS redirection does not loop and cookies stay Secure.
        if (FromTunnel(c, o)) c.Request.Scheme = "https";
        if (!IsExternal(c, o)) return next(c);
        var path = c.Request.Path.Value ?? "/";
        if (path == "/") { c.Response.Redirect(LeavePath); return Task.CompletedTask; }
        if (!PathAllowed(path)) { c.Response.StatusCode = StatusCodes.Status404NotFound; return Task.CompletedTask; }
        return next(c);
    }
}

/// <summary>Per-circuit flag: was this session opened through the tunnel? Computed once from the opening request.</summary>
/// In a Blazor circuit the accessor gives the SignalR connection request (same Host and tunnel header as the page).
/// Without it, fall back to the browser's address host.
public sealed class ExternalAccess(IHttpContextAccessor http, ExternalAccessOptions o, Microsoft.AspNetCore.Components.NavigationManager nav)
{
    private bool? _ext;

    public bool IsExternal => _ext ??= Compute();

    private bool Compute()
    {
        if (http.HttpContext is { } c && ExternalGate.IsExternal(c, o)) return true;
        if (string.IsNullOrWhiteSpace(o.Host)) return false;
        try { return string.Equals(new Uri(nav.BaseUri).Host, o.Host.Trim(), StringComparison.OrdinalIgnoreCase); }
        catch (InvalidOperationException) { return false; } // NavigationManager not initialized (plain HTTP endpoint)
    }
}
