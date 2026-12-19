using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Tests;

public sealed class ShipmentStateMachineTests
{
    [Fact]
    public void Happy_path_reaches_border_cleared()
    {
        var shipment = CreateShipment();
        shipment.BeginComplianceEvaluation();
        shipment.RecordComplianceOutcome(false, false);
        shipment.MarkPreLodged();
        shipment.SettleBorderCrossing();
        Assert.Equal(ShipmentStatus.BorderCleared, shipment.Status);
    }

    [Fact]
    public void Illegal_transition_throws()
    {
        var shipment = CreateShipment();
        Assert.Throws<DomainInvariantException>(shipment.SettleBorderCrossing);
    }

    private static Shipment CreateShipment()
    {
        var shipment = new Shipment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ZA-ZW-BBG", DateTime.UtcNow.AddDays(2));
        shipment.AddLineItem(new ManifestLineItem
        {
            HsCode = "84713000", Description = "Laptop", QuantityUnits = 1,
            DeclaredUnitValue = 650m, InvoiceCartonCount = 1, PackingListCartonCount = 1,
            InvoiceGrossWeightKg = 2m, PackingListGrossWeightKg = 2m
        });
        return shipment;
    }
}
