using CorridorSync.Application.Compliance;
using CorridorSync.Domain.Entities;

namespace CorridorSync.Application.Duty;

public sealed record DutyCalculation(decimal CustomsValue, decimal Duty, decimal ImportVat, decimal SadcDutySaving)
{
    public decimal TotalEscrowRequired => Duty + ImportVat;
}

public sealed class DutyCalculator
{
    public DutyCalculation Calculate(
        ManifestLineItem item,
        HsTariffProfile tariff,
        decimal fxRate,
        decimal importVatRatePct)
    {
        if (fxRate <= 0) throw new ArgumentOutOfRangeException(nameof(fxRate));

        var customsValue = Round4(item.QuantityUnits * item.DeclaredUnitValue * fxRate);
        var appliedRate = item.HasSadcOriginCertificate
            ? tariff.SadcPreferentialRatePct
            : tariff.MfnDutyRatePct;
        var duty = Round4(customsValue * appliedRate / 100m);
        var vat = Round4((customsValue + duty) * importVatRatePct / 100m);
        var mfnDuty = Round4(customsValue * tariff.MfnDutyRatePct / 100m);
        return new(customsValue, duty, vat, Round4(mfnDuty - duty));
    }

    private static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
