using CorridorSync.Domain.Enums;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Entities;

public sealed class Shipment
{
    private readonly List<ManifestLineItem> _lineItems = [];

    private Shipment() { }

    public Shipment(Guid agentId, Guid assetId, Guid driverId, string corridorCode, DateTime estimatedBorderArrival)
    {
        if (agentId == Guid.Empty || assetId == Guid.Empty || driverId == Guid.Empty)
            throw new DomainInvariantException("Agent, asset and driver are required.");
        if (string.IsNullOrWhiteSpace(corridorCode))
            throw new DomainInvariantException("Corridor is required.");

        Id = Guid.NewGuid();
        AgentId = agentId;
        AssetId = assetId;
        DriverId = driverId;
        CorridorCode = corridorCode;
        EstimatedBorderArrival = estimatedBorderArrival;
    }

    public Guid Id { get; private set; }
    public Guid AgentId { get; private set; }
    public Guid AssetId { get; private set; }
    public Guid DriverId { get; private set; }
    public string CorridorCode { get; private set; } = string.Empty;
    public DateTime EstimatedBorderArrival { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public ShipmentStatus Status { get; private set; } = ShipmentStatus.Draft;
    public decimal CustomsValue { get; private set; }
    public decimal DutyAmount { get; private set; }
    public decimal ImportVatAmount { get; private set; }
    public decimal EscrowRequired { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public string? VehicleRegistration { get; private set; }
    public string? DriverName { get; private set; }
    public int Revision { get; private set; }
    public IReadOnlyCollection<ManifestLineItem> LineItems => _lineItems.AsReadOnly();

    public void AddLineItem(ManifestLineItem item)
    {
        RequireStatus(ShipmentStatus.Draft);
        if (item.QuantityUnits <= 0 || item.DeclaredUnitValue <= 0)
            throw new DomainInvariantException("Quantity and declared unit value must be positive.");
        _lineItems.Add(item);
    }

    public void ReviseDraft(string corridor, DateTime arrival, string? vehicle, string? driver)
    {
        RequireStatus(ShipmentStatus.Draft, ShipmentStatus.BlockedForRemediation);
        Status = ShipmentStatus.Draft;
        Revision++;
        CorridorCode = corridor;
        EstimatedBorderArrival = arrival;
        VehicleRegistration = vehicle;
        DriverName = driver;
        CustomsValue = DutyAmount = ImportVatAmount = EscrowRequired = 0;
        _lineItems.Clear();
    }

    public void RecordReviewedRate(Guid lineId, decimal rate)
    {
        RequireStatus(ShipmentStatus.PendingRiskReview);
        if (rate < 0 || rate > 100 || decimal.Round(rate, 4) != rate)
            throw new DomainInvariantException("Enter a simulated duty percentage from 0 to 100 with up to four decimal places.");
        _lineItems.Single(line => line.Id == lineId).RecordReviewedRate(rate);
    }

    public void Cancel()
    {
        RequireStatus(ShipmentStatus.Draft, ShipmentStatus.PendingRiskReview,
            ShipmentStatus.BlockedForRemediation, ShipmentStatus.PreLodged);
        Status = ShipmentStatus.Cancelled;
    }

    public void BeginComplianceEvaluation()
    {
        RequireStatus(ShipmentStatus.Draft, ShipmentStatus.BlockedForRemediation);
        if (_lineItems.Count == 0)
            throw new DomainInvariantException("A shipment must contain at least one line item.");
        Status = ShipmentStatus.ComplianceEvaluating;
    }

    public void RecordComplianceOutcome(bool hasBlockers, bool hasWarnings)
    {
        RequireStatus(ShipmentStatus.ComplianceEvaluating);
        Status = hasBlockers ? ShipmentStatus.BlockedForRemediation
            : hasWarnings ? ShipmentStatus.PendingRiskReview
            : ShipmentStatus.ReadyForPreLodgement;
    }

    public void ResolveRisk(bool approved)
    {
        RequireStatus(ShipmentStatus.PendingRiskReview);
        Status = approved ? ShipmentStatus.ReadyForPreLodgement : ShipmentStatus.BlockedForRemediation;
    }

    public void MarkPreLodged()
    {
        RequireStatus(ShipmentStatus.ReadyForPreLodgement);
        Status = ShipmentStatus.PreLodged;
    }

    public void LockFinancials(decimal customsValue, decimal dutyAmount, decimal importVatAmount)
    {
        RequireStatus(ShipmentStatus.ComplianceEvaluating, ShipmentStatus.PendingRiskReview);
        if (customsValue < 0 || dutyAmount < 0 || importVatAmount < 0)
            throw new DomainInvariantException("Financial amounts cannot be negative.");
        CustomsValue = customsValue;
        DutyAmount = dutyAmount;
        ImportVatAmount = importVatAmount;
        EscrowRequired = dutyAmount + importVatAmount;
    }

    public void SettleBorderCrossing()
    {
        RequireStatus(ShipmentStatus.PreLodged);
        Status = ShipmentStatus.BorderCleared;
    }

    private void RequireStatus(params ShipmentStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new DomainInvariantException($"Shipment cannot transition from {Status} for this operation.");
    }
}
