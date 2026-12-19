using System.Security.Claims;
using System.Threading.RateLimiting;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Api.Security;

public static class WorkspaceSecurity
{
    public static Guid UserId(this ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static Guid WorkspaceId(this ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("workspace")!);

    public static void AddWorkspaceSecurity(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var security = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        services.AddScoped<IPasswordHasher<WorkspaceUser>, PasswordHasher<WorkspaceUser>>();
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210000);
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = "CorridorSync.Session";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = security;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = false;
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var db = ctx.HttpContext.RequestServices.GetRequiredService<CorridorSyncDbContext>();
                var person = ctx.Principal!;
                var id = person.UserId();
                var stamp = Guid.Parse(person.FindFirstValue("stamp")!);
                if (!await db.WorkspaceUsers.AnyAsync(u => u.Id == id && !u.Disabled && u.SessionStamp == stamp))
                    ctx.RejectPrincipal();
            };
        });
        services.AddAuthorization(o =>
        {
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            o.AddPolicy("Owner", policy => policy.RequireAuthenticatedUser().RequireClaim("owner", "yes"));
        });
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "CorridorSync.Request";
            o.Cookie.SecurePolicy = security;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.HeaderName = "X-CSRF-TOKEN";
        });
        services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("credentials", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 24, Window = TimeSpan.FromMinutes(1) }));
        });
    }
}
