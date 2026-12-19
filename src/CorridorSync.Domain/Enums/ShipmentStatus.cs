namespace CorridorSync.Domain.Enums;

public enum ShipmentStatus
{
    Draft,
    ComplianceEvaluating,
    BlockedForRemediation,
    PendingRiskReview,
    ReadyForPreLodgement,
    PreLodged,
    BorderCleared,
    Cancelled
}
