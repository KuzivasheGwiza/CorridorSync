using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed class ManifestDiscrepancyRule
{
    public IReadOnlyCollection<ComplianceFinding> Evaluate(Shipment shipment, decimal maxPayloadKg)
    {
        var findings = new List<ComplianceFinding>();
        foreach (var item in shipment.LineItems)
        {
            if (item.InvoiceCartonCount != item.PackingListCartonCount)
                findings.Add(Block($"Carton counts differ for HS code {item.HsCode}."));

            if (item.InvoiceGrossWeightKg <= 0)
                findings.Add(Block($"Invoice gross weight must be positive for HS code {item.HsCode}."));
            else if (decimal.Abs(item.InvoiceGrossWeightKg - item.PackingListGrossWeightKg)
                     / item.InvoiceGrossWeightKg > 0.02m)
                findings.Add(Block($"Weight variance exceeds 2% for HS code {item.HsCode}."));
        }

        if (shipment.LineItems.Sum(x => x.PackingListGrossWeightKg) > maxPayloadKg)
            findings.Add(Block("Total packing-list weight exceeds the fleet asset payload."));

        return findings;
    }

    private static ComplianceFinding Block(string message) =>
        new(nameof(ManifestDiscrepancyRule), EvaluationSeverity.Blocker, message);
}
