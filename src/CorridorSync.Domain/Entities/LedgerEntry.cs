using CorridorSync.Domain.Enums;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Entities;

public sealed class LedgerEntry
{
    private LedgerEntry() { }
    internal LedgerEntry(LedgerBucket bucket, EntryDirection direction, decimal amount)
    {
        if (amount <= 0) throw new DomainInvariantException("Ledger amount must be positive.");
        Id = Guid.NewGuid(); Bucket = bucket; Direction = direction; Amount = amount;
    }

    public Guid Id { get; private set; }
    public Guid JournalHeaderId { get; private set; }
    public LedgerBucket Bucket { get; private set; }
    public EntryDirection Direction { get; private set; }
    public decimal Amount { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public decimal SignedAmount => Amount * (int)Direction;
}
