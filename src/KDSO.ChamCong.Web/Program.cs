using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Seed;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Web;
using KDSO.ChamCong.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")), ServiceLifetime.Transient, ServiceLifetime.Singleton);

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
// Revit add-ins: connection code in "Authorization: Bearer" (only for /api/v1, never the web cookie).
builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, RevitTokenHandler>(RevitTokenHandler.SchemeName, null);
builder.Services.AddAuthorization(o => o.AddPolicy(RevitTokenHandler.PolicyName, p => p
    .AddAuthenticationSchemes(RevitTokenHandler.SchemeName).RequireAuthenticatedUser()));
builder.Services.AddHttpContextAccessor();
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
builder.Services.AddScoped<ApiTokenService>();
builder.Services.AddScoped<RevitApiService>();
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
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapAccountEndpoints();
app.MapRevitApi();

app.Run();

public partial class Program;
