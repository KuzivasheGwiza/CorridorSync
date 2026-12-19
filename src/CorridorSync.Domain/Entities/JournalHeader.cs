using CorridorSync.Domain.Enums;

namespace CorridorSync.Domain.Entities;

public sealed class JournalHeader
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? ShipmentId { get; private set; }
    public Guid EscrowAccountId { get; private set; }
    public JournalType JournalType { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public List<LedgerEntry> Entries { get; private set; } = [];

    public static JournalHeader Balanced(Guid accountId, Guid? shipmentId, JournalType type,
        string currency, LedgerBucket debit, LedgerBucket credit, decimal amount) => new()
    {
        EscrowAccountId = accountId, ShipmentId = shipmentId, JournalType = type, Currency = currency,
        Entries =
        [
            new LedgerEntry(debit, EntryDirection.Debit, amount),
            new LedgerEntry(credit, EntryDirection.Credit, amount)
        ]
    };
}
