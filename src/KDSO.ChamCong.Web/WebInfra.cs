using System.Security.Claims;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KDSO.ChamCong.Web;

public sealed class WebUserContext(AuthenticationStateProvider auth) : IUserContext
{
    public async Task<ClaimsPrincipal> GetUserAsync() => (await auth.GetAuthenticationStateAsync()).User;
}

public sealed class VietnameseIdentityErrors : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Mật khẩu cần ít nhất {length} ký tự." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "Mật khẩu cần có ít nhất một chữ số." };
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = $"Email {email} đã được dùng." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"Email {userName} đã được dùng." };
}

/// <summary>Form posts for sign in, activation and sign out (static pages post here).</summary>
public static class AccountEndpoints
{
    /// <summary>Rate limit policy for sign-in and activation posts (DECISIONS 38).</summary>
    public const string SignInLimit = "signin";
    public const string TooMany = "Bạn thử quá nhiều lần. Hãy đợi vài phút rồi thử lại.";

    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapPost("/account/login", async ([FromForm] string email, [FromForm] string password, [FromForm] string? returnUrl,
            AccountService acc, SignInManager<AppUser> signIn) =>
        {
            email = (email ?? "").Trim().ToLowerInvariant();
            var back = "/dang-nhap?email=" + Uri.EscapeDataString(email);
            switch (await acc.CheckAsync(email))
            {
                case LoginCheck.Left: return Results.LocalRedirect(back + "&err=left");
                case LoginCheck.Disabled: return Results.LocalRedirect(back + "&err=disabled");
                case LoginCheck.NotActivated: return Results.LocalRedirect(back + "&err=inactive");
                case LoginCheck.Unknown: return Results.LocalRedirect(back + "&err=wrong");
            }
            var r = await signIn.PasswordSignInAsync(email, password ?? "", isPersistent: true, lockoutOnFailure: true);
            if (r.IsLockedOut) return Results.LocalRedirect(back + "&err=locked");
            if (!r.Succeeded) return Results.LocalRedirect(back + "&err=wrong");
            await acc.RecordLoginAsync(email);
            return Results.LocalRedirect(Safe(returnUrl));
        }).RequireRateLimiting(SignInLimit);

        app.MapPost("/account/activate", async ([FromForm] string email, [FromForm] string code, [FromForm] string password,
            [FromForm] string confirm, AccountService acc, SignInManager<AppUser> signIn) =>
        {
            email = (email ?? "").Trim().ToLowerInvariant();
            var err = await acc.ActivateAsync(email, code ?? "", password ?? "", confirm ?? "");
            if (err != null)
                return Results.LocalRedirect("/kich-hoat?email=" + Uri.EscapeDataString(email) + "&msg=" + Uri.EscapeDataString(err));
            await signIn.PasswordSignInAsync(email, password!, isPersistent: true, lockoutOnFailure: false);
            await acc.RecordLoginAsync(email);
            return Results.LocalRedirect("/");
        }).RequireRateLimiting(SignInLimit);

        app.MapPost("/dang-xuat", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/dang-nhap");
        });
    }

    private static string Safe(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\") ? url : "/";
}
