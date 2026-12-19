using System.ComponentModel.DataAnnotations;
using CorridorSync.Api.Security;
using CorridorSync.Application.Compliance;
using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Api.Controllers;

public sealed partial class ShipmentsController
{
    public sealed record Manifest(
        [Required, RegularExpression("ZA-(ZW-BBG|BW-TLK|ZM-KAZ)")] string CorridorCode,
        DateTimeOffset EstimatedBorderArrival,
        [Required, MinLength(1), MaxLength(30)] Cargo[] Lines,
        [StringLength(24), RegularExpression("[A-Za-z0-9 -]+")] string? VehicleRegistration = null,
        [StringLength(80)] string? DriverName = null,
        Guid? Id = null, string? Version = null);

    public sealed record Permit([Required, MaxLength(120)] string Name, [Required] byte[] Content);

    public sealed record Cargo(
        [Required, StringLength(120)] string Description,
        [Required, RegularExpression("[0-9]{6}([0-9]{2})?")] string HsCode,
        [Required, RegularExpression("USD|ZAR")] string Currency,
        [Range(1, 10000000)] int Quantity,
        [Range(typeof(decimal), "0.0001", "999999999.9999", ParseLimitsInInvariantCulture = true)] decimal UnitValue,
        [Range(1, 1000000)] int Cartons,
        [Range(typeof(decimal), "0.0001", "34000", ParseLimitsInInvariantCulture = true)] decimal WeightKg,
        [MaxLength(50)] string? PermitNumber = null,
        [Range(1, 1000000)] int? PackingCartons = null,
        [Range(typeof(decimal), "0.0001", "34000", ParseLimitsInInvariantCulture = true)] decimal? PackingWeightKg = null,
        bool Sadc = false, [Range(0, 100)] decimal LocalValueAddPct = 0,
        Permit? Permit = null, Guid? KeepPermit = null);

    [HttpGet("tariffs"), Authorize(Roles = Roles.Agent)]
    public IActionResult Tariffs([FromQuery, MaxLength(100)] string? q) =>
        Ok(TariffIndex.Search(q).Select(x => new { Code = x.Key, Name = x.Value, Profile = TrainingClearance.Profile(x.Key) }));

    [HttpGet("{id:guid}/permits/{lineId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid lineId, CancellationToken token)
    {
        var file = await (from s in Assigned() where s.Id == id
                          from line in s.LineItems where line.Id == lineId
                          join doc in db.PermitDocuments on line.Id equals doc.LineId
                          select new { line.PermitFileName, doc.Content }).SingleOrDefaultAsync(token);
        return file == null ? NotFound() : File(file.Content, "application/octet-stream", file.PermitFileName);
    }

    private static bool Valid(Permit permit)
    {
        if (permit.Name.Any(c => char.IsControl(c) || "\\/:*?\"<>|".Contains(c)) ||
            permit.Content.Length is 0 or > 4194304) return false;
        var bytes = permit.Content.AsSpan();
        return Path.GetExtension(permit.Name).ToLowerInvariant() switch
        {
            ".pdf" => bytes.StartsWith("%PDF-"u8) && bytes.IndexOf("%%EOF"u8) >= 0,
            ".jpg" or ".jpeg" => bytes.StartsWith(new byte[] { 255, 216, 255 }) && bytes.EndsWith(new byte[] { 255, 217 }),
            ".png" => bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            _ => false
        };
    }

    [HttpPost("manifest"), Authorize(Roles = Roles.Agent), RequestSizeLimit(18000000)]
    public async Task<IActionResult> SaveManifest(Manifest input, CancellationToken token)
    {
        if (input.VehicleRegistration is not null && string.IsNullOrWhiteSpace(input.VehicleRegistration))
            return Problem("Enter a vehicle registration.", statusCode: 400);
        if (input.EstimatedBorderArrival <= DateTimeOffset.UtcNow || input.EstimatedBorderArrival > DateTimeOffset.UtcNow.AddYears(2))
            return Problem("Select a future arrival within two years.", statusCode: 400);
        var arrival = input.EstimatedBorderArrival.UtcDateTime;
        Shipment shipment;
        if (input.Id is Guid id)
        {
            var existing = await Assigned().Include(s => s.LineItems).SingleOrDefaultAsync(s => s.Id == id, token);
            if (existing == null) return NotFound();
            if (existing.Status is not (ShipmentStatus.Draft or ShipmentStatus.BlockedForRemediation)
                || input.Version != Convert.ToBase64String(existing.RowVersion))
                return Problem("This draft changed. Refresh before editing.", statusCode: 409);
            shipment = existing;
        }
        else shipment = new Shipment(User.UserId(), Truck, Driver, input.CorridorCode, arrival);

        var old = shipment.LineItems.ToDictionary(x => x.Id);
        var lines = new List<ManifestLineItem>();
        var bytes = 0;
        foreach (var data in input.Lines)
        {
            if (data == null || !TariffIndex.Contains(data.HsCode))
                return Problem("Select an HS code from the search results.", statusCode: 400);
            var weight = data.PackingWeightKg ?? data.WeightKg;
            if (new[] { data.WeightKg, weight, data.UnitValue, data.LocalValueAddPct }.Any(x => decimal.Round(x,4) != x))
                return Problem("Use at most four decimal places.", statusCode: 400);

            var file = data.Permit;
            if (data.KeepPermit is Guid key)
            {
                if (file != null || !old.TryGetValue(key, out var prior) || prior.PermitFileName == null)
                    return Problem("Select a permit from this shipment.", statusCode: 400);
                file = new Permit(prior.PermitFileName, await db.PermitDocuments.Where(d => d.LineId == key)
                    .Select(d => d.Content).SingleAsync(token));
            }
            if (file != null)
            {
                bytes += file.Content.Length;
                if (!Valid(file) || bytes > 12582912)
                    return Problem("Use PDF, PNG or JPEG permits up to 4 MiB each and 12 MiB total.", statusCode: 400);
                if (string.IsNullOrWhiteSpace(data.PermitNumber))
                    return Problem("Enter the number printed on the uploaded permit.", statusCode: 400);
            }
            var line = new ManifestLineItem
            {
                LineNumber = lines.Count + 1, Description = data.Description.Trim(), HsCode = data.HsCode,
                DeclaredCurrency = data.Currency, QuantityUnits = data.Quantity, DeclaredUnitValue = data.UnitValue,
                InvoiceCartonCount = data.Cartons, PackingListCartonCount = data.PackingCartons ?? data.Cartons,
                InvoiceGrossWeightKg = data.WeightKg, PackingListGrossWeightKg = weight,
                HasSadcOriginCertificate = data.Sadc, LocalValueAddPct = data.Sadc ? data.LocalValueAddPct : 0,
                AttachedPermitNumber = data.PermitNumber?.Trim(), PermitFileName = file?.Name
            };
            lines.Add(line);
            if (file != null) db.PermitDocuments.Add(new PermitDocument { LineId = line.Id, Content = file.Content });
        }
        db.ManifestLineItems.RemoveRange(old.Values);
        shipment.ReviseDraft(input.CorridorCode, arrival, input.VehicleRegistration?.Trim(), input.DriverName?.Trim());
        foreach (var line in lines) shipment.AddLineItem(line);
        if (input.Id == null) db.Shipments.Add(shipment);
        else db.ManifestLineItems.AddRange(lines);
        db.ShipmentEvents.Add(new ShipmentEvent { ShipmentId = shipment.Id, UserId = User.UserId(),
            Message = input.Id == null ? "Manifest saved as draft." : $"Manifest updated · revision {shipment.Revision}." });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Problem("Draft changed. Refresh and retry.", statusCode: 409); }
        var history = await db.ShipmentEvents.Where(e => e.ShipmentId == shipment.Id)
            .OrderByDescending(e => e.CreatedAt).ToListAsync(token);
        return StatusCode(input.Id == null ? 201 : 200, Describe(shipment, history));
    }
}
