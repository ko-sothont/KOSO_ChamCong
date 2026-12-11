using System.Security.Claims;
using System.Text.Encodings.Web;
using KDSO.ChamCong.Core.Api;
using KDSO.ChamCong.Data.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace KDSO.ChamCong.Web;

/// <summary>Authentication of the Revit API: "Authorization: Bearer kdso_…" (Mã kết nối Revit).</summary>
public sealed class RevitTokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    ApiTokenService tokens) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "RevitToken";
    public const string PolicyName = "RevitApi";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(ApiRoutes.Scheme + " ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var owner = await tokens.ValidateAsync(header[(ApiRoutes.Scheme.Length + 1)..].Trim());
        if (owner == null) return AuthenticateResult.Fail("Mã kết nối không hợp lệ, đã bị thu hồi hoặc nhân viên đã nghỉ việc");
        var claims = new List<Claim>
        {
            new(ClaimTypes.Email, owner.Email!),
            new(ClaimTypes.Name, owner.Email!),
            new("kdso:emp", owner.EmployeeId),
        };
        if (owner.AuthUserId is { } uid) claims.Add(new Claim(ClaimTypes.NameIdentifier, uid.ToString()));
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Write(StatusCodes.Status401Unauthorized, "Cần mã kết nối Revit hợp lệ (header Authorization: Bearer kdso_…). Tạo mã ở trang Kết nối Revit.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        Write(StatusCodes.Status403Forbidden, "Bạn không có quyền thực hiện thao tác này");

    private Task Write(int status, string message)
    {
        Response.StatusCode = status;
        if (status == 401) Response.Headers.WWWAuthenticate = ApiRoutes.Scheme;
        return Response.WriteAsJsonAsync(new ApiError { Error = message });
    }
}

/// <summary>/api/v1 for Revit add-ins (spec §8.7). Every endpoint calls RevitApiService → the web's services.</summary>
public static class RevitApiEndpoints
{
    public static void MapRevitApi(this WebApplication app)
    {
        var api = app.MapGroup("/" + ApiRoutes.Prefix.TrimEnd('/'))
            .RequireAuthorization(RevitTokenHandler.PolicyName)
            .DisableAntiforgery()
            .AddEndpointFilter(async (ctx, next) =>
            {
                // Status code pages must not replace API errors with the HTML "not found" page.
                ctx.HttpContext.Features.Get<IStatusCodePagesFeature>()?.Enabled = false;
                try { return await next(ctx); }
                catch (UnauthorizedAccessException ex) { return Results.Json(new ApiError { Error = ex.Message }, statusCode: 403); }
                catch (KeyNotFoundException ex) { return Results.Json(new ApiError { Error = ex.Message }, statusCode: 404); }
                catch (InvalidOperationException ex) { return Results.Json(new ApiError { Error = ex.Message }, statusCode: 400); }
            });

        api.MapGet("/me", (RevitApiService s) => s.MeAsync());
        api.MapGet("/projects", (RevitApiService s) => s.ProjectsAsync());
        api.MapGet("/projects/{id}/tasks", (string id, bool? mine, RevitApiService s) => s.TasksAsync(id, mine ?? true));
        api.MapPut("/tasks/{id}/stage", (string id, SetStageRequest body, RevitApiService s) => s.SetStageAsync(id, body.Stage));
        api.MapPut("/tasks/{id}/checklist/{index:int}", (string id, int index, SetChecklistRequest body, RevitApiService s) =>
            s.SetChecklistAsync(id, index, body.Done));
        api.MapGet("/allocations/{date}", (string date, RevitApiService s) => s.AllocationsAsync(date));
        api.MapPut("/allocations/{date}", (string date, SaveAllocationsRequest body, RevitApiService s) => s.SaveAllocationsAsync(date, body));
    }
}
