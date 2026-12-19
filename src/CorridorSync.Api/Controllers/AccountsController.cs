using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CorridorSync.Api.Security;
using CorridorSync.Domain.Entities;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AccountsController(CorridorSyncDbContext db, IPasswordHasher<WorkspaceUser> passwords,
    IAntiforgery antiforgery) : ControllerBase
{
    public sealed record Login([Required, EmailAddress, MaxLength(254)] string Email,
        [Required, MaxLength(128)] string Password);
    public sealed record Registration([Required, EmailAddress, MaxLength(254)] string Email,
        [Required, StringLength(128, MinimumLength = 12)] string Password,
        [Required, MaxLength(80)] string Name, [MaxLength(100)] string? Workspace, [MaxLength(64)] string? Invite);
    public sealed record Invitation([Required, EmailAddress, MaxLength(254)] string Email, [Required] string Role);

    private static string Digest(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
    private static object Profile(WorkspaceUser u) => new {u.Id, u.Name, u.Email, u.Role, u.Workspace, u.IsOwner, u.Disabled};

    [HttpGet("session"), AllowAnonymous]
    public async Task<IActionResult> Session()
    {
        WorkspaceUser? user = User.Identity?.IsAuthenticated == true ? await db.WorkspaceUsers.FindAsync(User.UserId()) : null;
        return Ok(new { csrf = antiforgery.GetAndStoreTokens(HttpContext).RequestToken, user = user == null ? null : Profile(user) });
    }

    [HttpPost("register"), AllowAnonymous, EnableRateLimiting("credentials")]
    public async Task<IActionResult> Register(Registration input)
    {
        if (User.Identity?.IsAuthenticated == true) return Conflict();
        var email = Normalize(input.Email);
        var role = Roles.Agent;
        var workspace = input.Workspace?.Trim();
        var workspaceId = Guid.NewGuid();
        if (input.Invite is not null)
        {
            var invite = await db.TeamInvites.FindAsync(Digest(input.Invite));
            if (invite == null || invite.Email != email || invite.ExpiresAt <= DateTime.UtcNow)
                return Problem("This invitation is invalid, expired, or for another email.", statusCode: 400);
            var owner = await db.WorkspaceUsers.SingleAsync(u => u.Id == invite.OwnerId && u.IsOwner);
            workspace = owner.Workspace;
            workspaceId = owner.WorkspaceId;
            role = invite.Role;
            db.TeamInvites.Remove(invite);
        }
        if (string.IsNullOrWhiteSpace(workspace)) return Problem("Enter a workspace name.", statusCode: 400);
        var user = new WorkspaceUser {
            Email = email, Name = input.Name.Trim(), Workspace = workspace, WorkspaceId = workspaceId,
            Role = role, IsOwner = input.Invite == null
        };
        user.PasswordHash = passwords.HashPassword(user, input.Password);
        db.WorkspaceUsers.Add(user);
        // Simulation only. Balances belong to this operator, never to a shared demo identity.
        if (role == Roles.Agent) db.EscrowAccounts.Add(new EscrowAccount(user.Id, "USD", 50000m));
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Problem("Invitation no longer available.", statusCode: 409); }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        { return Problem("Account could not be created. If already registered, sign in.", statusCode: 409); }
        return await StartSession(user);
    }

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("credentials")]
    public async Task<IActionResult> SignInUser(Login input)
    {
        if (User.Identity?.IsAuthenticated == true) return Conflict();
        var email = Normalize(input.Email);
        var user = await db.WorkspaceUsers.SingleOrDefaultAsync(u => u.Email == email);
        if (user == null || user.Disabled ||
            passwords.VerifyHashedPassword(user, user.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
            return Problem("Email or password is incorrect, or access has been disabled.", statusCode: 401);
        return await StartSession(user);
    }

    private async Task<IActionResult> StartSession(WorkspaceUser user)
    {
        var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity(new Claim[] {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()), new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role), new("workspace", user.WorkspaceId.ToString()),
            new("stamp", user.SessionStamp.ToString()), new("owner", user.IsOwner ? "yes" : "no")
        }, scheme);
        await HttpContext.SignInAsync(scheme, new ClaimsPrincipal(identity));
        return Ok(Profile(user));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var user = await db.WorkspaceUsers.FindAsync(User.UserId());
        user!.SessionStamp = Guid.NewGuid();
        await db.SaveChangesAsync();
        await HttpContext.SignOutAsync();
        return NoContent();
    }

    [HttpGet("team"), Authorize(Policy = "Owner")]
    public async Task<IActionResult> Members()
    {
        var workspaceId = User.WorkspaceId();
        var ownerId = User.UserId();
        var members = await db.WorkspaceUsers.AsNoTracking().Where(u => u.WorkspaceId == workspaceId)
            .OrderBy(u => u.Name).ToListAsync();
        var invites = await db.TeamInvites.Where(i => i.OwnerId == ownerId && i.ExpiresAt > DateTime.UtcNow)
            .Select(i => new { i.Email, i.Role }).ToListAsync();
        return Ok(new { members = members.Select(Profile), invites });
    }

    [HttpPost("invite"), Authorize(Policy = "Owner")]
    public async Task<IActionResult> Invite(Invitation input)
    {
        if (!Roles.IsValid(input.Role)) return BadRequest();
        var email = Normalize(input.Email);
        if (await db.WorkspaceUsers.AnyAsync(u => u.Email == email))
            return Problem("That email already belongs to an account.", statusCode: 409);
        var ownerId = User.UserId();
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var previous = await db.TeamInvites.Where(i => i.OwnerId == ownerId && i.Email == email).ToListAsync();
        db.TeamInvites.RemoveRange(previous);
        db.TeamInvites.Add(new TeamInvite {
            CodeHash = Digest(code), Email = email, Role = input.Role, OwnerId = ownerId,
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        });
        await db.SaveChangesAsync();
        return Ok(new { code });
    }

    [HttpPost("revoke-invite"), Authorize(Policy = "Owner")]
    public async Task<IActionResult> Revoke(Invitation input)
    {
        var ownerId = User.UserId();
        var email = Normalize(input.Email);
        await db.TeamInvites.Where(i => i.OwnerId == ownerId && i.Email == email).ExecuteDeleteAsync();
        return NoContent();
    }

    [HttpPost("team/{id:guid}/access"), Authorize(Policy = "Owner")]
    public async Task<IActionResult> SetAccess(Guid id, [FromBody] bool enabled)
    {
        var workspaceId = User.WorkspaceId();
        var user = await db.WorkspaceUsers.SingleOrDefaultAsync(u =>
            !u.IsOwner && u.WorkspaceId == workspaceId && u.Id == id);
        if (user == null) return NotFound();
        user.Disabled = !enabled;
        user.SessionStamp = Guid.NewGuid();
        await db.SaveChangesAsync();
        return NoContent();
    }
}
