using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Web;
using KDSO.ChamCong.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
// DECISIONS 66: runs as the Windows service "KosoChamCong" on the server; no effect when started from a console.
builder.Services.AddWindowsService(o => o.ServiceName = "KosoChamCong");

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")), ServiceLifetime.Transient, ServiceLifetime.Singleton);

var auth = builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme);
auth.AddIdentityCookies();
auth.AddGoogleSignIn(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireDigit = true;
        o.Lockout.MaxFailedAccessAttempts = 10;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<VietnameseIdentityErrors>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/dang-nhap";
    o.LogoutPath = "/dang-xuat";
    o.AccessDeniedPath = "/dang-nhap";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
    // Left employees are signed out on their next request.
    o.Events = new CookieAuthenticationEvents
    {
        OnValidatePrincipal = async ctx =>
        {
            var email = ctx.Principal?.Identity?.Name;
            if (email == null) return;
            var acc = ctx.HttpContext.RequestServices.GetRequiredService<AccountService>();
            if (await acc.CheckAsync(email) != LoginCheck.Ok)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }
        },
    };
});

// DECISIONS 38: Nghỉ phép reachable from the internet through a Cloudflare tunnel; everything else stays LAN only.
var external = builder.Configuration.GetSection("ExternalAccess").Get<ExternalAccessOptions>() ?? new ExternalAccessOptions();
builder.Services.AddSingleton(external);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ExternalAccess>();
builder.Services.AddRateLimiter(o =>
{
    // Sign-in and activation: 10 tries per 5 minutes per client IP (real IP behind the tunnel).
    o.AddPolicy(AccountEndpoints.SignInLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(ExternalGate.ClientIp(ctx, external),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    o.OnRejected = (ctx, _) =>
    {
        var back = ctx.HttpContext.Request.Path.StartsWithSegments("/account/activate") ? "/kich-hoat?msg=" : "/dang-nhap?err=";
        ctx.HttpContext.Response.Redirect(back + (back.EndsWith("msg=") ? Uri.EscapeDataString(AccountEndpoints.TooMany) : "toomany"));
        return ValueTask.CompletedTask;
    };
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VnClock>();
builder.Services.AddSingleton<ChangeNotifier>();
builder.Services.AddScoped<IUserContext, WebUserContext>();
builder.Services.AddScoped<AccessService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<FeedService>();
builder.Services.AddScoped<AttendanceService>();
builder.Services.AddScoped<LeaveService>();
builder.Services.AddScoped<OtService>();
builder.Services.AddScoped<EmployeeService>();
builder.Services.AddScoped<DataBrowserService>();
builder.Services.AddScoped<SchemaService>();
builder.Services.AddScoped<DataEditService>();
// Direct row editing in tab "Dữ liệu": off unless DataEditor:AllowEdit is true (on in Development).
builder.Services.AddSingleton(new DataEditOptions(builder.Configuration.GetValue<bool>("DataEditor:AllowEdit")));
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<OverviewService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<MonthCloseService>();
builder.Services.AddHostedService<MonthCloseWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    var ownerEmail = app.Configuration["Owner:Email"];
    await DefaultSeed.EnsureAsync(db, ownerEmail);
    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Demo:Enabled"))
        await DemoSeed.EnsureAsync(db, sp.GetRequiredService<UserManager<AppUser>>(), app.Configuration["Demo:Password"]
            ?? throw new InvalidOperationException("Demo:Password is not set"));
    if (!string.IsNullOrWhiteSpace(ownerEmail))
    {
        var code = await sp.GetRequiredService<AccountService>().IssueOwnerCodeIfNeededAsync(ownerEmail);
        if (code != null)
            app.Logger.LogWarning("Mã kích hoạt cho Owner {Email}: {Code} (hiệu lực 7 ngày). Vào /kich-hoat để đặt mật khẩu.", ownerEmail, code);
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// Before HTTPS redirection: tunnel requests arrive as http from cloudflared on this machine (DECISIONS 38).
app.Use((ctx, next) => ExternalGate.Middleware(ctx, _ => next(), external));
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapAccountEndpoints();
app.MapGoogleSignIn();

app.Run();

public partial class Program;
