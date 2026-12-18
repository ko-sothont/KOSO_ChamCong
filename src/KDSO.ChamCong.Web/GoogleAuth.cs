using System.Security.Claims;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KDSO.ChamCong.Web;

/// <summary>
/// DECISIONS 53: "Đăng nhập bằng Google". On only when Authentication:Google:ClientId and ClientSecret are set
/// (gitignored appsettings or environment variables). The Google email must belong to an employee in the list.
/// </summary>
public static class GoogleAuth
{
    public const string Scheme = "Google";
    public const string CallbackPath = "/signin-google";

    public static bool Configured(IConfiguration c) =>
        !string.IsNullOrWhiteSpace(c["Authentication:Google:ClientId"]) && !string.IsNullOrWhiteSpace(c["Authentication:Google:ClientSecret"]);

    public static void AddGoogleSignIn(this AuthenticationBuilder auth, IConfiguration c)
    {
        if (!Configured(c)) return;
        auth.AddGoogle(Scheme, o =>
        {
            o.ClientId = c["Authentication:Google:ClientId"]!;
            o.ClientSecret = c["Authentication:Google:ClientSecret"]!;
            o.SignInScheme = IdentityConstants.ExternalScheme;
            o.CallbackPath = CallbackPath;
            o.Events.OnRemoteFailure = ctx =>
            {
                ctx.Response.Redirect("/dang-nhap?err=google");
                ctx.HandleResponse();
                return Task.CompletedTask;
            };
        });
    }

    public static void MapGoogleSignIn(this WebApplication app)
    {
        // POST with the antiforgery token of the sign-in form, so another site cannot start the flow.
        app.MapPost("/account/google", ([FromForm] string? returnUrl, SignInManager<AppUser> signIn, IConfiguration cfg) =>
        {
            if (!Configured(cfg)) return Results.LocalRedirect("/dang-nhap");
            var props = signIn.ConfigureExternalAuthenticationProperties(Scheme,
                "/account/google/done?returnUrl=" + Uri.EscapeDataString(AccountEndpoints.Safe(returnUrl)));
            props.Items["prompt"] = "select_account";
            return Results.Challenge(props, [Scheme]);
        }).RequireRateLimiting(AccountEndpoints.SignInLimit);

        app.MapGet("/account/google/done", async (string? returnUrl, HttpContext http, SignInManager<AppUser> signIn, AccountService acc) =>
        {
            var info = await signIn.GetExternalLoginInfoAsync();
            await http.SignOutAsync(IdentityConstants.ExternalScheme);
            var email = info?.Principal.FindFirstValue(ClaimTypes.Email);
            if (info == null || string.IsNullOrWhiteSpace(email)) return Results.LocalRedirect("/dang-nhap?err=google");
            var (check, user) = await acc.ExternalSignInAsync(email, info.LoginProvider, info.ProviderKey);
            var back = "/dang-nhap?email=" + Uri.EscapeDataString(email.Trim().ToLowerInvariant());
            switch (check)
            {
                case LoginCheck.Left: return Results.LocalRedirect(back + "&err=left");
                case LoginCheck.Disabled: return Results.LocalRedirect(back + "&err=disabled");
                case LoginCheck.Unknown: return Results.LocalRedirect(back + "&err=gunknown");
            }
            await signIn.SignInAsync(user!, isPersistent: true, Scheme);
            await acc.RecordLoginAsync(email);
            return Results.LocalRedirect(AccountEndpoints.Safe(returnUrl));
        }).RequireRateLimiting(AccountEndpoints.SignInLimit);
    }
}
