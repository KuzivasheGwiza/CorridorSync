using CorridorSync.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Infrastructure.Persistence;

public sealed class CorridorSyncDbContext(DbContextOptions<CorridorSyncDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<PermitDocument> PermitDocuments => Set<PermitDocument>();
    public DbSet<WorkspaceUser> WorkspaceUsers => Set<WorkspaceUser>();
    public DbSet<TeamInvite> TeamInvites => Set<TeamInvite>();
    public DbSet<ShipmentEvent> ShipmentEvents => Set<ShipmentEvent>();
    public DbSet<ManifestLineItem> ManifestLineItems => Set<ManifestLineItem>();
    public DbSet<EscrowAccount> EscrowAccounts => Set<EscrowAccount>();
    public DbSet<JournalHeader> JournalHeaders => Set<JournalHeader>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CorridorSyncDbContext).Assembly);
        modelBuilder.Entity<PermitDocument>().HasOne<ManifestLineItem>().WithOne()
            .HasForeignKey<PermitDocument>(d => d.LineId).OnDelete(DeleteBehavior.Cascade);
    }
}
