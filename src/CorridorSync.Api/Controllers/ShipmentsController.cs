using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using CorridorSync.Api.Security;
using CorridorSync.Application.Compliance;
using CorridorSync.Domain.Enums;
using CorridorSync.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using CorridorSync.Domain.Entities;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/shipments")]
public sealed partial class ShipmentsController(CorridorSyncDbContext db) : ControllerBase
{
    private static readonly Guid Truck = new("88240000-0000-4000-8000-000000000002");
    private static readonly Guid Driver = new("88240000-0000-4000-8000-000000000003");

    public sealed record Draft(
        [Required, RegularExpression("ZA-(ZW-BBG|BW-TLK|ZM-KAZ)")] string CorridorCode,
        DateTimeOffset EstimatedBorderArrival,
        [Required, StringLength(120)] string Description,
        [Required, RegularExpression("[0-9]{8}")] string HsCode,
        [Required, RegularExpression("USD|ZAR")] string Currency,
        [Range(1, 10000000)] int Quantity,
        [Range(typeof(decimal), "0.0001", "999999999.9999", ParseLimitsInInvariantCulture = true)] decimal UnitValue,
        [Range(1, 1000000)] int Cartons,
        [Range(typeof(decimal), "0.0001", "34000", ParseLimitsInInvariantCulture = true)] decimal WeightKg,
        [MaxLength(50)] string? PermitNumber = null);

    private IQueryable<Shipment> Assigned()
    {
        var userId = User.UserId();
        var workspace = User.WorkspaceId();
        var query = db.Shipments.Where(s => db.WorkspaceUsers.Any(u => u.WorkspaceId == workspace && u.Id == s.AgentId));
        if (User.IsInRole(Roles.Agent)) return query.Where(s => s.AgentId == userId);
        if (User.IsInRole(Roles.Compliance)) return query.Where(s => s.Status == ShipmentStatus.PendingRiskReview);
        if (User.IsInRole(Roles.Border)) return query.Where(s => s.Status == ShipmentStatus.PreLodged);
        return query.Where(s => false);
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token)
    {
        var query = Assigned();
        var shipments = await query.AsNoTracking()
            .Include(s => s.LineItems).OrderByDescending(s => s.CreatedAt).ToListAsync(token);
        var messages = await db.ShipmentEvents.AsNoTracking().Where(e => query.Any(s => s.Id == e.ShipmentId))
            .OrderByDescending(e => e.CreatedAt).ToListAsync(token);
        var history = messages.ToLookup(e => e.ShipmentId);
        return Ok(shipments.Select(s => Describe(s, history[s.Id])));
    }

    [HttpPost, Authorize(Roles = Roles.Agent)]
    public Task<IActionResult> Create(Draft input, CancellationToken token) =>
        SaveManifest(new Manifest(input.CorridorCode, input.EstimatedBorderArrival,
            [new Cargo(input.Description, input.HsCode, input.Currency, input.Quantity, input.UnitValue,
                input.Cartons, input.WeightKg, input.PermitNumber)]), token);

    [HttpGet("{id:guid}/preview"), Authorize(Roles = Roles.Agent)]
    public async Task<IActionResult> Preview(Guid id, CancellationToken token)
    {
        // The production transition is evaluated on a detached aggregate. No journal, hold or event is persisted.
        var shipment = await Assigned().AsNoTracking().Include(s => s.LineItems)
            .SingleOrDefaultAsync(s => s.Id == id, token);
        if (shipment == null) return NotFound();
        try
        {
            var message = TrainingClearance.Submit(shipment, DateTime.UtcNow);
            if (shipment.Status == ShipmentStatus.ReadyForPreLodgement)
                message = "Checks passed. Submitting will reserve the amount below and queue customs dispatch.";
            return Ok(new { message, version = shipment.RowVersion, shipment.DutyAmount,
                shipment.ImportVatAmount, shipment.EscrowRequired, Status = shipment.Status.ToString() });
        }
        catch (DomainInvariantException error) { return Problem(error.Message, statusCode: 409); }
    }

    [HttpPost("{id:guid}/cancel"), Authorize(Roles = Roles.Agent)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken token) =>
        Apply(id, shipment =>
        {
            var held = shipment.Status == ShipmentStatus.PreLodged;
            shipment.Cancel();
            return held ? "Cancelled. Escrow released to available funds." : "Shipment cancelled.";
        }, token);

    [HttpPost("{id:guid}/pre-clear"), Authorize(Roles = Roles.Agent)]
    public Task<IActionResult> Submit(Guid id, CancellationToken token) =>
        Apply(id, shipment => TrainingClearance.Submit(shipment, DateTime.UtcNow), token);

    public sealed record Decision([Required] bool? Approved, [StringLength(300)] string? Note, Dictionary<Guid, decimal>? Rates = null);

    [HttpPost("{id:guid}/resolve-risk"), Authorize(Roles = Roles.Compliance)]
    public Task<IActionResult> Review(Guid id, Decision input, CancellationToken token) =>
        Apply(id, shipment =>
        {
            if (input.Approved == false && string.IsNullOrWhiteSpace(input.Note))
                throw new DomainInvariantException("Give the agent a reason for returning this shipment.");
            if (input.Approved!.Value) TrainingClearance.Approve(shipment, input.Rates);
            else shipment.ResolveRisk(false);
            return (input.Approved.Value ? "Risk approved. " : "Returned for correction. ") + input.Note?.Trim();
        }, token);

    [HttpPost("{id:guid}/settle-border"), Authorize(Roles = Roles.Border)]
    public Task<IActionResult> Settle(Guid id, CancellationToken token) =>
        Apply(id, shipment =>
        {
            shipment.SettleBorderCrossing();
            return "Border crossing confirmed and simulated escrow settled.";
        }, token);

    private async Task<IActionResult> Apply(Guid id, Func<Shipment, string> transition, CancellationToken token)
    {
        var shipment = await Assigned().Include(s => s.LineItems).SingleOrDefaultAsync(s => s.Id == id, token);
        if (shipment == null) return NotFound();
        try
        {
            if (Request.Headers.TryGetValue("If-Match", out var version) && version != $"\"{Convert.ToBase64String(shipment.RowVersion)}\"")
                return Problem("Shipment changed. Refresh and retry.", statusCode: 409);
            var previous = shipment.Status;
            var message = transition(shipment);
            var release = previous == ShipmentStatus.PreLodged && shipment.Status == ShipmentStatus.Cancelled;
            if (release || shipment.Status is ShipmentStatus.ReadyForPreLodgement or ShipmentStatus.BorderCleared)
            {
                var account = await db.EscrowAccounts.SingleAsync(
                    a => a.AgentId == shipment.AgentId && a.Currency == "USD", token);
                var hold = shipment.Status == ShipmentStatus.ReadyForPreLodgement;
                if (hold)
                {
                    account.Reserve(shipment.EscrowRequired);
                    db.OutboxMessages.Add(new OutboxMessage("SubmitCustomsDeclarationEvent",
                        JsonSerializer.Serialize(new { ShipmentId = id, shipment.CorridorCode, shipment.EscrowRequired })));
                }
                else if (release) account.Release(shipment.EscrowRequired);
                else account.Settle(shipment.EscrowRequired);
                db.JournalHeaders.Add(JournalHeader.Balanced(account.Id, id,
                    hold ? JournalType.EscrowHold : release ? JournalType.Reversal : JournalType.CustomsSettlement, account.Currency,
                    hold ? LedgerBucket.Available : LedgerBucket.HeldEscrow,
                    hold ? LedgerBucket.HeldEscrow : release ? LedgerBucket.Available : LedgerBucket.CustomsPayable,
                    shipment.EscrowRequired));
            }
            db.ShipmentEvents.Add(new ShipmentEvent { ShipmentId = id, UserId = User.UserId(), Message = message });
            // One EF SaveChanges transaction protects the state, rowversions, journal, and outbox.
            await db.SaveChangesAsync(token);
            var result = new { message, status = shipment.Status.ToString() };
            return shipment.Status == ShipmentStatus.ReadyForPreLodgement ? Accepted(result) : Ok(result);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem("The shipment or balance changed. Refresh the queue and try again.", statusCode: 409);
        }
        catch (DomainInvariantException ex)
        {
            return Problem(ex.Message, statusCode: 409);
        }
    }

    private static object Describe(Shipment shipment, IEnumerable<ShipmentEvent> events) => new
    {
        shipment.Id, shipment.CorridorCode, Status = shipment.Status.ToString(),
        CreatedAt = DateTime.SpecifyKind(shipment.CreatedAt, DateTimeKind.Utc),
        EstimatedBorderArrival = DateTime.SpecifyKind(shipment.EstimatedBorderArrival, DateTimeKind.Utc),
        shipment.VehicleRegistration, shipment.DriverName, Version = shipment.RowVersion, shipment.Revision,
        LineItems = shipment.LineItems.OrderBy(l => l.LineNumber),
        UnpricedLines = shipment.LineItems.Where(l => TrainingClearance.Profile(l.HsCode) == null && l.ReviewedDutyRatePct == null).Select(l => l.Id),
        shipment.CustomsValue, shipment.EscrowRequired, shipment.DutyAmount, shipment.ImportVatAmount,
        History = events.Select(e => new { e.Message, CreatedAt = DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc) })
    };
}
