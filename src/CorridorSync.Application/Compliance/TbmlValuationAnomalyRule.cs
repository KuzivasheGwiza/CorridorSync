using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed class TbmlValuationAnomalyRule
{
    public ComplianceFinding? Evaluate(ManifestLineItem item, HsTariffProfile tariff, decimal rateToUsd)
    {
        var unitValueUsd = decimal.Round(item.DeclaredUnitValue * rateToUsd, 4, MidpointRounding.AwayFromZero);
        var variance = decimal.Abs(unitValueUsd - tariff.BenchmarkUnitValueUsd) / tariff.BenchmarkUnitValueUsd;
        return variance > 0.50m
            ? new(nameof(TbmlValuationAnomalyRule), EvaluationSeverity.Warning,
                $"Declared unit value for HS code {item.HsCode} differs from its benchmark by {variance:P2}.")
            : null;
    }
}
