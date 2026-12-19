namespace CorridorSync.Domain.Entities;

public sealed class ManifestLineItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public int LineNumber { get; init; }
    public string? PermitFileName { get; init; }
    public decimal? ReviewedDutyRatePct { get; private set; }

    internal void RecordReviewedRate(decimal rate) => ReviewedDutyRatePct = rate;
    public required string HsCode { get; init; }
    public required string Description { get; init; }
    public decimal QuantityUnits { get; init; }
    public decimal DeclaredUnitValue { get; init; }
    public string DeclaredCurrency { get; init; } = "ZAR";
    public int InvoiceCartonCount { get; init; }
    public int PackingListCartonCount { get; init; }
    public decimal InvoiceGrossWeightKg { get; init; }
    public decimal PackingListGrossWeightKg { get; init; }
    public bool HasSadcOriginCertificate { get; init; }
    public decimal LocalValueAddPct { get; init; }
    public string? AttachedPermitNumber { get; init; }

    public string HsChapter => HsCode.Length >= 2 ? HsCode[..2] : string.Empty;
}
