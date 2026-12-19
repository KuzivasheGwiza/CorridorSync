using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed class SadcOriginRule
{
    public IReadOnlyCollection<ComplianceFinding> Evaluate(
        Shipment shipment,
        IReadOnlyDictionary<string, HsTariffProfile> tariffs)
    {
        var claimed = shipment.LineItems.Where(x => x.HasSadcOriginCertificate).ToArray();
        if (claimed.Length == 0) return [];

        var findings = new List<ComplianceFinding>();
        if (claimed.Select(x => x.HsChapter).Distinct(StringComparer.Ordinal).Skip(1).Any())
            findings.Add(new(nameof(SadcOriginRule), EvaluationSeverity.Blocker,
                "All SADC-origin items must share one two-digit HS chapter."));

        foreach (var item in claimed)
        {
            if (!tariffs.TryGetValue(item.HsCode, out var tariff))
            {
                findings.Add(new(nameof(SadcOriginRule), EvaluationSeverity.Blocker,
                    $"No tariff profile exists for HS code {item.HsCode}."));
            }
            else if (item.LocalValueAddPct < tariff.MinValueAddThresholdPct)
            {
                findings.Add(new(nameof(SadcOriginRule), EvaluationSeverity.Blocker,
                    $"HS code {item.HsCode} does not meet the regional value-add threshold."));
            }
        }

        return findings;
    }
}
