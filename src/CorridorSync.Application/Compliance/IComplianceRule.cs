using CorridorSync.Domain.Entities;

namespace CorridorSync.Application.Compliance;

public interface IComplianceRule<in TContext>
{
    IReadOnlyCollection<ComplianceFinding> Evaluate(Shipment shipment, TContext context);
}
