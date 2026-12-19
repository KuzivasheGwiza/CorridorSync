using CorridorSync.Domain.Entities;
using CorridorSync.Infrastructure.BackgroundJobs;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Domain.Tests;

public sealed class PersistenceGuardrailTests
{
    [Fact]
    public void Draft_route_and_fleet_fields_are_persisted()
    {
        var options = new DbContextOptionsBuilder<CorridorSyncDbContext>()
            .UseSqlServer("Server=(local);Database=ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new CorridorSyncDbContext(options);
        var entity = db.Model.FindEntityType(typeof(Shipment))!;
        foreach (var field in new[] { nameof(Shipment.AgentId), nameof(Shipment.AssetId),
            nameof(Shipment.DriverId), nameof(Shipment.CorridorCode), nameof(Shipment.EstimatedBorderArrival),
            nameof(Shipment.CreatedAt) })
        {
            Assert.NotNull(entity.FindProperty(field));
        }
    }

    [Fact]
    public void Every_persisted_decimal_uses_decimal_19_4_and_no_float_types_exist()
    {
        var options = new DbContextOptionsBuilder<CorridorSyncDbContext>()
            .UseSqlServer("Server=(local);Database=ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new CorridorSyncDbContext(options);
        var properties = db.Model.GetEntityTypes().SelectMany(x => x.GetProperties()).ToArray();
        Assert.All(properties.Where(x => x.ClrType == typeof(decimal)),
            property => Assert.Equal("decimal(19,4)", property.GetColumnType()));
        Assert.DoesNotContain(properties, x => x.ClrType == typeof(double) || x.ClrType == typeof(float));
    }

    [Fact]
    public void Escrow_and_shipment_rowversions_are_concurrency_tokens()
    {
        var options = new DbContextOptionsBuilder<CorridorSyncDbContext>()
            .UseSqlServer("Server=(local);Database=ModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new CorridorSyncDbContext(options);
        foreach (var type in new[] { typeof(EscrowAccount), typeof(Shipment) })
        {
            var rowVersion = db.Model.FindEntityType(type)!.FindProperty("RowVersion")!;
            Assert.True(rowVersion.IsConcurrencyToken);
            Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        }
    }

    [Fact]
    public void Aggregate_setters_and_outbox_claim_are_protected()
    {
        Assert.False(typeof(Shipment).GetProperty(nameof(Shipment.Status))!.SetMethod!.IsPublic);
        Assert.False(typeof(EscrowAccount).GetProperty(nameof(EscrowAccount.AvailableBalance))!.SetMethod!.IsPublic);
        Assert.Contains("UPDLOCK, READPAST", OutboxBackgroundWorker.ClaimSql);
    }
}
