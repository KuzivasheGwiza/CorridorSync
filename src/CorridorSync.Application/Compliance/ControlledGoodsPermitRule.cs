using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed class ControlledGoodsPermitRule
{
    public IReadOnlyCollection<ComplianceFinding> Evaluate(
        Shipment shipment,
        IReadOnlyDictionary<string, HsTariffProfile> tariffs) => shipment.LineItems
        .Where(item => tariffs.TryGetValue(item.HsCode, out var tariff)
                       && tariff.RequiresImportPermit
                       && string.IsNullOrWhiteSpace(item.AttachedPermitNumber))
        .Select(item => new ComplianceFinding(nameof(ControlledGoodsPermitRule), EvaluationSeverity.Blocker,
            $"An import permit is required for HS code {item.HsCode}."))
        .ToArray();
}
