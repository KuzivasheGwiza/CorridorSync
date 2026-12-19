using CorridorSync.Application.Compliance;
using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Tests;

public sealed class ManifestTests
{
    private static Shipment Draft(params ManifestLineItem[] lines)
    {
        var shipment = new Shipment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ZA-ZW-BBG", DateTime.UtcNow.AddDays(3));
        foreach (var line in lines) shipment.AddLineItem(line);
        return shipment;
    }

    private static ManifestLineItem Line(string code, decimal value, bool sadc = false,
        string? permit = null, string currency = "USD", int cartons = 1) => new()
    {
        HsCode = code, Description = "Training goods", DeclaredCurrency = currency,
        QuantityUnits = 2, DeclaredUnitValue = value,
        InvoiceGrossWeightKg = 5, PackingListGrossWeightKg = 5,
        InvoiceCartonCount = 1, PackingListCartonCount = cartons,
        HasSadcOriginCertificate = sadc, LocalValueAddPct = 50,
        AttachedPermitNumber = "SIM-1", PermitFileName = permit
    };

    [Fact]
    public void Mixed_currency_prices_are_summed_after_line_rounding()
    {
        var shipment = Draft(Line("84713000", 650), Line("87089990", 2000, currency:"ZAR"));
        TrainingClearance.Submit(shipment, DateTime.UtcNow);
        Assert.Equal(ShipmentStatus.ReadyForPreLodgement, shipment.Status);
        Assert.Equal(1526m, shipment.CustomsValue);
        Assert.Equal(45.2m, shipment.DutyAmount);
        Assert.Equal(235.68m, shipment.ImportVatAmount);
        Assert.Equal(280.88m, shipment.EscrowRequired);
        Assert.Throws<DomainInvariantException>(shipment.Cancel);
    }

    [Fact]
    public void Packing_mismatch_or_mixed_origin_chapters_block_the_entire_manifest()
    {
        foreach (var shipment in new[] { Draft(Line("84713000",650), Line("87089990",110,cartons:2)),
            Draft(Line("84713000",650,true), Line("87089990",110,true)) })
        {
            TrainingClearance.Submit(shipment, DateTime.UtcNow);
            Assert.Equal(ShipmentStatus.BlockedForRemediation, shipment.Status);
            Assert.Equal(0, shipment.EscrowRequired);
        }
    }

    [Fact]
    public void Schedule_search_is_distinct_from_authorized_pricing()
    {
        Assert.Contains(TariffIndex.Search("coffee arabica"), pair => pair.Key == "09011110");
        Assert.Contains(TariffIndex.Search("0901.11.10"), pair => pair.Key == "09011110");
        var line = Line("09011110", 12);
        var shipment = Draft(line);
        TrainingClearance.Submit(shipment, DateTime.UtcNow);
        Assert.Equal(ShipmentStatus.PendingRiskReview, shipment.Status);
        Assert.Equal(0, shipment.EscrowRequired);
        Assert.Throws<DomainInvariantException>(() => TrainingClearance.Approve(shipment, null));
        TrainingClearance.Approve(shipment, new Dictionary<Guid, decimal> { [line.Id] = 10 });
        Assert.Equal(6.36m, shipment.EscrowRequired);
        Assert.Equal(10m, line.ReviewedDutyRatePct);
    }

    [Fact]
    public void Permit_number_alone_is_not_documentary_evidence()
    {
        var shipment = Draft(Line("30049090",45));
        TrainingClearance.Submit(shipment, DateTime.UtcNow);
        Assert.Equal(ShipmentStatus.BlockedForRemediation, shipment.Status);
        shipment.ReviseDraft("ZA-ZW-BBG",DateTime.UtcNow.AddDays(1),"TEST 42","Driver");
        shipment.AddLineItem(Line("30049090",45,permit:"permit.pdf"));
        TrainingClearance.Submit(shipment, DateTime.UtcNow);
        Assert.Equal(ShipmentStatus.PendingRiskReview, shipment.Status);
    }
}
