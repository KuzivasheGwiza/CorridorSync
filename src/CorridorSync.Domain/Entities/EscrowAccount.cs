using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Entities;

public sealed class EscrowAccount
{
    private EscrowAccount() { }

    public EscrowAccount(Guid agentId, string currency, decimal availableBalance)
    {
        if (agentId == Guid.Empty) throw new DomainInvariantException("Agent is required.");
        if (currency.Length != 3) throw new DomainInvariantException("Currency must be ISO-4217.");
        if (availableBalance < 0) throw new DomainInvariantException("Opening balance cannot be negative.");
        Id = Guid.NewGuid();
        AgentId = agentId;
        Currency = currency.ToUpperInvariant();
        AvailableBalance = availableBalance;
    }

    public Guid Id { get; private set; }
    public Guid AgentId { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal AvailableBalance { get; private set; }
    public decimal HeldEscrowBalance { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Reserve(decimal amount)
    {
        if (amount <= 0) throw new DomainInvariantException("Reservation must be positive.");
        if (AvailableBalance < amount) throw new InsufficientEscrowException(AvailableBalance, amount);
        AvailableBalance -= amount;
        HeldEscrowBalance += amount;
    }

    public void Settle(decimal amount)
    {
        if (amount <= 0 || HeldEscrowBalance < amount)
            throw new DomainInvariantException("Invalid held-escrow settlement.");
        HeldEscrowBalance -= amount;
    }

    public void TopUp(decimal amount)
    {
        if (amount <= 0) throw new DomainInvariantException("Top-up must be positive.");
        AvailableBalance += amount;
    }

    public void Release(decimal amount)
    {
        Settle(amount);
        AvailableBalance += amount;
    }
}
