using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed record PermitHorizonContext(
    DateOnly PassportExpiry,
    DateOnly PdpLicenseExpiry,
    DateOnly CbrtaPermitExpiry,
    DateOnly RoadworthyExpiry);

public sealed class PermitHorizonRule : IComplianceRule<PermitHorizonContext>
{
    public IReadOnlyCollection<ComplianceFinding> Evaluate(Shipment shipment, PermitHorizonContext context)
    {
        var requiredThrough = DateOnly.FromDateTime(shipment.EstimatedBorderArrival).AddDays(7);
        var expiries = new Dictionary<string, DateOnly>
        {
            ["Driver passport"] = context.PassportExpiry,
            ["Driver PDP licence"] = context.PdpLicenseExpiry,
            ["CBRTA permit"] = context.CbrtaPermitExpiry,
            ["Roadworthy certificate"] = context.RoadworthyExpiry
        };

        return expiries
            .Where(x => x.Value < requiredThrough)
            .Select(x => new ComplianceFinding(nameof(PermitHorizonRule), EvaluationSeverity.Blocker,
                $"{x.Key} expires before the required horizon of {requiredThrough:yyyy-MM-dd}."))
            .ToArray();
    }
}
