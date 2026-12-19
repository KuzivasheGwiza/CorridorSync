using CorridorSync.Api.Security;
using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Api.Controllers;

[ApiController, Authorize(Roles = Roles.Agent), Route("api/v1/escrow")]
public sealed class EscrowController(CorridorSyncDbContext db) : ControllerBase
{
    private Task<EscrowAccount> Account(CancellationToken token)
    {
        var agent = User.UserId();
        return db.EscrowAccounts.SingleAsync(a => a.AgentId == agent && a.Currency == "USD", token);
    }

    [HttpGet]
    public async Task<IActionResult> Statement(CancellationToken token)
    {
        var account = await Account(token);
        var items = await db.JournalHeaders.AsNoTracking().Where(j => j.EscrowAccountId == account.Id)
            .OrderByDescending(j => j.CreatedAt).Take(50).Select(j => new
            {
                j.ShipmentId, Type = j.JournalType.ToString(), CreatedAt = DateTime.SpecifyKind(j.CreatedAt, DateTimeKind.Utc),
                Amount = j.Entries.Where(e => e.Direction == EntryDirection.Credit).Select(e => e.Amount).Single()
            }).ToListAsync(token);
        return Ok(new { account.AvailableBalance, account.HeldEscrowBalance, account.RowVersion, Items = items });
    }

    public sealed record Deposit(decimal Amount, string Version);

    [HttpPost("fund")]
    public async Task<IActionResult> Fund(Deposit input, CancellationToken token)
    {
        if (input.Amount <= 0 || input.Amount > 1000000 || decimal.Round(input.Amount, 4) != input.Amount)
            return Problem("Enter up to USD 1,000,000 with at most four decimal places.", statusCode: 400);
        var account = await Account(token);
        if (Convert.ToBase64String(account.RowVersion) != input.Version)
            return Problem("Balance changed. Refresh the statement first.", statusCode: 409);
        account.TopUp(input.Amount);
        db.JournalHeaders.Add(JournalHeader.Balanced(account.Id, null, JournalType.TopUp,
            account.Currency, LedgerBucket.SimulationFunding, LedgerBucket.Available, input.Amount));
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Problem("Balance changed. Refresh and retry.", statusCode: 409); }
        return NoContent();
    }
}
