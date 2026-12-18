using System.Net;
using KDSO.ChamCong.Web;
using Microsoft.AspNetCore.Http;

namespace KDSO.ChamCong.Tests.Web;

/// <summary>DECISIONS 38: only Nghỉ phép (plus sign-in) is reachable through the Cloudflare tunnel.</summary>
public class ExternalGateTests
{
    private static readonly ExternalAccessOptions Opt = new() { Host = "nghiphep.example.com" };

    private static DefaultHttpContext Ctx(string host, string path = "/", string? cfIp = null, string remote = "10.0.0.5")
    {
        var c = new DefaultHttpContext();
        c.Request.Host = new HostString(host);
        c.Request.Path = path;
        c.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        if (cfIp != null) c.Request.Headers["Cf-Connecting-IP"] = cfIp;
        return c;
    }

    [Fact]
    public void External_host_is_external_and_lan_host_is_not()
    {
        Assert.True(ExternalGate.IsExternal(Ctx("NghiPhep.Example.com"), Opt));
        Assert.False(ExternalGate.IsExternal(Ctx("chamcong.kdso.local"), Opt));
    }

    [Fact]
    public void Tunnel_header_marks_external_only_from_the_tunnel_machine()
    {
        Assert.True(ExternalGate.IsExternal(Ctx("chamcong.kdso.local", cfIp: "1.2.3.4", remote: "::1"), Opt));
        // A LAN client faking the header from another machine is not treated as the tunnel.
        Assert.False(ExternalGate.IsExternal(Ctx("chamcong.kdso.local", cfIp: "1.2.3.4", remote: "10.0.0.9"), Opt));
        var proxies = new ExternalAccessOptions { Host = Opt.Host, TunnelProxies = ["10.0.0.9"] };
        Assert.True(ExternalGate.IsExternal(Ctx("chamcong.kdso.local", cfIp: "1.2.3.4", remote: "10.0.0.9"), proxies));
    }

    [Fact]
    public void No_host_configured_means_nothing_is_external_by_host()
    {
        Assert.False(ExternalGate.IsExternal(Ctx("nghiphep.example.com"), new ExternalAccessOptions()));
    }

    [Fact]
    public void Client_ip_uses_the_tunnel_header_only_from_the_tunnel_machine()
    {
        Assert.Equal("1.2.3.4", ExternalGate.ClientIp(Ctx("x", cfIp: "1.2.3.4", remote: "127.0.0.1"), Opt));
        Assert.Equal("10.0.0.9", ExternalGate.ClientIp(Ctx("x", cfIp: "1.2.3.4", remote: "10.0.0.9"), Opt));
    }

    [Theory]
    [InlineData("/nghi-phep", true)]
    [InlineData("/nghi-phep/", true)]
    [InlineData("/dang-nhap", true)]
    [InlineData("/kich-hoat", true)]
    [InlineData("/dang-xuat", true)]
    [InlineData("/account/login", true)]
    [InlineData("/account/activate", true)]
    [InlineData("/account/google", true)]
    [InlineData("/account/google/done", true)]
    [InlineData("/signin-google", true)]
    [InlineData("/chinh-sach-bao-mat", true)]
    [InlineData("/not-found", true)]
    [InlineData("/_framework/blazor.web.js", true)]
    [InlineData("/_blazor", true)]
    [InlineData("/_blazor/negotiate", true)]
    [InlineData("/app.abc123.css", true)]
    [InlineData("/js/app.js", true)]
    [InlineData("/favicon.ico", true)]
    [InlineData("/", false)]
    [InlineData("/bang-cong", false)]
    [InlineData("/du-lieu", false)]
    [InlineData("/tai-khoan", false)]
    [InlineData("/nghi-phep-x", false)]
    [InlineData("/erd-preview.html", false)]
    public void Only_leave_sign_in_and_assets_are_allowed(string path, bool allowed)
    {
        Assert.Equal(allowed, ExternalGate.PathAllowed(path));
    }

    [Fact]
    public void Only_leave_and_account_pages_render_from_outside()
    {
        Assert.True(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Pages.NghiPhep)));
        Assert.True(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Account.Login)));
        Assert.True(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Account.Activate)));
        Assert.True(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Account.Privacy)));
        Assert.False(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Pages.ChamCong)));
        Assert.False(ExternalGate.PageAllowed(typeof(KDSO.ChamCong.Web.Components.Pages.DuLieu)));
    }

    [Fact]
    public async Task Tunnel_requests_count_as_https_so_there_is_no_redirect_loop()
    {
        RequestDelegate n = _ => Task.CompletedTask;
        var t = Ctx("nghiphep.example.com", "/nghi-phep", cfIp: "1.2.3.4", remote: "127.0.0.1");
        t.Request.Scheme = "http";
        await ExternalGate.Middleware(t, n, Opt);
        Assert.Equal("https", t.Request.Scheme);

        var lan = Ctx("chamcong.kdso.local", "/nghi-phep", cfIp: "1.2.3.4", remote: "10.0.0.9");
        lan.Request.Scheme = "http";
        await ExternalGate.Middleware(lan, n, Opt);
        Assert.Equal("http", lan.Request.Scheme);
    }

    [Fact]
    public async Task Middleware_blocks_other_paths_and_sends_root_to_leave()
    {
        var next = false;
        RequestDelegate n = _ => { next = true; return Task.CompletedTask; };

        var root = Ctx("nghiphep.example.com", "/");
        await ExternalGate.Middleware(root, n, Opt);
        Assert.Equal(302, root.Response.StatusCode);
        Assert.Equal("/nghi-phep", root.Response.Headers.Location.ToString());
        Assert.False(next);

        var other = Ctx("nghiphep.example.com", "/bang-cong");
        await ExternalGate.Middleware(other, n, Opt);
        Assert.Equal(404, other.Response.StatusCode);
        Assert.False(next);

        await ExternalGate.Middleware(Ctx("nghiphep.example.com", "/nghi-phep"), n, Opt);
        Assert.True(next);

        next = false;
        await ExternalGate.Middleware(Ctx("chamcong.kdso.local", "/bang-cong"), n, Opt);
        Assert.True(next);
    }
}
