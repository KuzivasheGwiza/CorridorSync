using CorridorSync.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CorridorSync.Infrastructure.Persistence;

internal sealed class ShipmentConfiguration : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(40);
        builder.Property(x => x.VehicleRegistration).HasMaxLength(24);
        builder.Property(x => x.DriverName).HasMaxLength(80);
        builder.Property(x => x.CustomsValue).HasColumnType("decimal(19,4)");
        builder.Property(x => x.DutyAmount).HasColumnType("decimal(19,4)");
        builder.Property(x => x.ImportVatAmount).HasColumnType("decimal(19,4)");
        builder.Property(x => x.EscrowRequired).HasColumnType("decimal(19,4)");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasMany(x => x.LineItems).WithOne().HasForeignKey("ShipmentId").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ManifestLineItemConfiguration : IEntityTypeConfiguration<ManifestLineItem>
{
    public void Configure(EntityTypeBuilder<ManifestLineItem> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Ignore(x => x.HsChapter);
        builder.Property(x => x.PermitFileName).HasMaxLength(120);
        builder.Property(x => x.ReviewedDutyRatePct).HasColumnType("decimal(19,4)");
        Money(builder.Property(x => x.QuantityUnits));
        Money(builder.Property(x => x.DeclaredUnitValue));
        Money(builder.Property(x => x.InvoiceGrossWeightKg));
        Money(builder.Property(x => x.PackingListGrossWeightKg));
        Money(builder.Property(x => x.LocalValueAddPct));
    }
    private static void Money(PropertyBuilder<decimal> property) => property.HasColumnType("decimal(19,4)");
}

internal sealed class EscrowAccountConfiguration : IEntityTypeConfiguration<EscrowAccount>
{
    public void Configure(EntityTypeBuilder<EscrowAccount> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.AgentId, x.Currency }).IsUnique();
        builder.Property(x => x.AvailableBalance).HasColumnType("decimal(19,4)");
        builder.Property(x => x.HeldEscrowBalance).HasColumnType("decimal(19,4)");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.ToTable(t => t.HasCheckConstraint("CK_Escrow_NonNegative",
            "[AvailableBalance] >= 0 AND [HeldEscrowBalance] >= 0"));
    }
}

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasColumnType("decimal(19,4)");
        builder.Ignore(x => x.SignedAmount);
    }
}

internal sealed class JournalHeaderConfiguration : IEntityTypeConfiguration<JournalHeader>
{
    public void Configure(EntityTypeBuilder<JournalHeader> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.JournalHeaderId);
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.ProcessedAt, x.NextAttemptAt }).HasFilter("[ProcessedAt] IS NULL");
        builder.Property(x => x.Payload).HasColumnType("nvarchar(max)");
    }
}
