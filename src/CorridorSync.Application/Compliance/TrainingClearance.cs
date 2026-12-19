using CorridorSync.Application.Duty;
using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Application.Compliance;

// Fixed sandbox reference data. Do not use these rates for actual declarations.
public static class TrainingClearance
{
    private static readonly Dictionary<string, HsTariffProfile> Tariffs = new()
    {
        ["84713000"] = new("84713000", 0, 0, 35, false, 650),
        ["30049090"] = new("30049090", 15, 0, 40, true, 45),
        ["72142000"] = new("72142000", 25, 0, 35, true, 780),
        ["22042100"] = new("22042100", 25, 0, 45, false, 12.50m),
        ["87089990"] = new("87089990", 20, 0, 35, false, 110)
    };

    public static HsTariffProfile? Profile(string code) => Tariffs.GetValueOrDefault(code);

    private static decimal Fx(ManifestLineItem line) => line.DeclaredCurrency == "USD" ? 1m : 0.056500m;

    public static string Submit(Shipment shipment, DateTime utcNow)
    {
        if (shipment.EstimatedBorderArrival <= utcNow)
            throw new DomainInvariantException("The estimated arrival has passed. Update the draft.");
        if (shipment.Status != Domain.Enums.ShipmentStatus.Draft)
            throw new DomainInvariantException("Save a corrected draft before resubmitting.");
        shipment.BeginComplianceEvaluation();
        var expiry = DateOnly.FromDateTime(shipment.CreatedAt).AddYears(1);
        var blocker = new ManifestDiscrepancyRule().Evaluate(shipment, 34000m)
            .Concat(new ControlledGoodsPermitRule().Evaluate(shipment, Tariffs))
            .Concat(new SadcOriginRule().Evaluate(shipment, Tariffs))
            .Concat(new PermitHorizonRule().Evaluate(shipment, new(expiry, expiry, expiry, expiry)))
            .FirstOrDefault()?.Message;
        var warnings = new HashSet<string>();
        var needsRate = false;
        foreach (var line in shipment.LineItems)
        {
            if (!TariffIndex.Contains(line.HsCode))
                blocker ??= $"Select a listed tariff for {line.HsCode}.";
            if (Profile(line.HsCode) is { } tariff)
            {
                if (tariff.RequiresImportPermit && line.PermitFileName == null)
                    blocker ??= $"Attach the import permit for HS {line.HsCode}.";
                var finding = new TbmlValuationAnomalyRule().Evaluate(line, tariff, Fx(line));
                if (finding != null) warnings.Add(finding.Message);
            }
            else needsRate = true;
            if (line.PermitFileName != null) warnings.Add("Check the attached permit against the manifest.");
        }
        if (blocker != null)
        {
            shipment.RecordComplianceOutcome(true, false);
            return blocker;
        }

        if (!needsRate) Price(shipment);
        shipment.RecordComplianceOutcome(false, needsRate || warnings.Count > 0);
        if (needsRate) return "Officer review required. Verify goods and permits and enter missing simulation duty rates. "
            + string.Join(" ", warnings.Take(3));
        return warnings.Count == 0 ? "Checks passed. Escrow reserved and declaration queued."
            : string.Join(" ", warnings.Take(4));
    }

    public static void Approve(Shipment shipment, IReadOnlyDictionary<Guid, decimal>? rates)
    {
        if (shipment.EstimatedBorderArrival <= DateTime.UtcNow)
            throw new DomainInvariantException("Arrival has passed. Return this shipment for correction.");
        foreach (var line in shipment.LineItems.Where(l => Profile(l.HsCode) == null))
        {
            if (rates == null || !rates.TryGetValue(line.Id, out var rate))
                throw new DomainInvariantException($"Enter a simulation duty rate for HS {line.HsCode}.");
            shipment.RecordReviewedRate(line.Id, rate);
        }
        Price(shipment);
        shipment.ResolveRisk(true);
    }

    private static void Price(Shipment shipment)
    {
        var vat = shipment.CorridorCode switch { "ZA-BW-TLK" => 14m, "ZA-ZM-KAZ" => 16m, _ => 15m };
        var calculator = new DutyCalculator();
        decimal customs = 0, duty = 0, tax = 0;
        foreach (var line in shipment.LineItems)
        {
            var tariff = Profile(line.HsCode) ?? new HsTariffProfile(line.HsCode,
                line.ReviewedDutyRatePct ?? throw new DomainInvariantException("Missing duty rate."), 0, 0, false, 0);
            var price = calculator.Calculate(line, tariff, Fx(line), vat);
            customs += price.CustomsValue;
            duty += price.Duty;
            tax += price.ImportVat;
        }
        if (customs >= 1000000000000000m || duty + tax >= 1000000000000000m || duty + tax <= 0)
            throw new DomainInvariantException("This shipment is outside the supported valuation range.");
        shipment.LockFinancials(customs, duty, tax);
    }
}
