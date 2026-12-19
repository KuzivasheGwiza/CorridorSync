using CorridorSync.Application.Compliance;
using CorridorSync.Application.Duty;
using CorridorSync.Domain.Entities;

namespace CorridorSync.Domain.Tests;

public sealed class ComplianceAndDutyTests
{
    [Fact]
    public void Sadc_rule_blocks_mixed_hs_chapters()
    {
        var shipment = ShipmentWith(Item("30049090", 45m), Item("72142000", 40m));
        var tariffs = shipment.LineItems.ToDictionary(x => x.HsCode,
            x => new HsTariffProfile(x.HsCode, 15m, 0m, 35m, false, 45m));
        Assert.Contains(new SadcOriginRule().Evaluate(shipment, tariffs), x => x.Message.Contains("one two-digit"));
    }

    [Fact]
    public void Tbml_rule_flags_variance_over_fifty_percent()
    {
        var item = WithDeclaredValue(Item("84713000", 40m), 200m);
        var tariff = new HsTariffProfile(item.HsCode, 0m, 0m, 35m, false, 650m);
        Assert.NotNull(new TbmlValuationAnomalyRule().Evaluate(item, tariff, 1m));
    }

    [Fact]
    public void Duty_and_vat_are_rounded_to_four_decimals()
    {
        var item = Item("30049090", 40m);
        var tariff = new HsTariffProfile(item.HsCode, 15m, 0m, 40m, true, 45m);
        var result = new DutyCalculator().Calculate(item, tariff, 17.699115m, 15m);
        Assert.Equal(7964.6018m, result.CustomsValue);
        Assert.Equal(0m, result.Duty);
        Assert.Equal(1194.6903m, result.ImportVat);
        Assert.Equal(1194.6903m, result.SadcDutySaving);
    }

    [Fact]
    public void Manifest_rule_blocks_weight_variance_over_two_percent()
    {
        var item = new ManifestLineItem
        {
            HsCode = "84713000", Description = "Laptop", QuantityUnits = 1m, DeclaredUnitValue = 650m,
            InvoiceCartonCount = 1, PackingListCartonCount = 1,
            InvoiceGrossWeightKg = 100m, PackingListGrossWeightKg = 102.01m
        };
        var findings = new ManifestDiscrepancyRule().Evaluate(ShipmentWith(item), 34_000m);
        Assert.Contains(findings, x => x.Message.Contains("exceeds 2%"));
    }

    private static Shipment ShipmentWith(params ManifestLineItem[] items)
    {
        var shipment = new Shipment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ZA-ZW-BBG", DateTime.UtcNow.AddDays(2));
        foreach (var item in items) shipment.AddLineItem(item);
        return shipment;
    }

    private static ManifestLineItem Item(string hsCode, decimal valueAdd) => new()
    {
        HsCode = hsCode, Description = "Goods", QuantityUnits = 10m, DeclaredUnitValue = 45m,
        InvoiceCartonCount = 1, PackingListCartonCount = 1,
        InvoiceGrossWeightKg = 10m, PackingListGrossWeightKg = 10m,
        HasSadcOriginCertificate = true, LocalValueAddPct = valueAdd
    };

    private static ManifestLineItem WithDeclaredValue(ManifestLineItem source, decimal value) => new()
    {
        HsCode = source.HsCode, Description = source.Description, QuantityUnits = source.QuantityUnits,
        DeclaredUnitValue = value, InvoiceCartonCount = source.InvoiceCartonCount,
        PackingListCartonCount = source.PackingListCartonCount,
        InvoiceGrossWeightKg = source.InvoiceGrossWeightKg,
        PackingListGrossWeightKg = source.PackingListGrossWeightKg,
        HasSadcOriginCertificate = source.HasSadcOriginCertificate,
        LocalValueAddPct = source.LocalValueAddPct
    };
}
