using CorridorSync.Domain.Enums;

namespace CorridorSync.Application.Compliance;

public sealed record ComplianceFinding(string Rule, EvaluationSeverity Severity, string Message);

public sealed record HsTariffProfile(
    string HsCode,
    decimal MfnDutyRatePct,
    decimal SadcPreferentialRatePct,
    decimal MinValueAddThresholdPct,
    bool RequiresImportPermit,
    decimal BenchmarkUnitValueUsd);
