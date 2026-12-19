using CorridorSync.Domain.Entities;
using CorridorSync.Domain.Exceptions;

namespace CorridorSync.Domain.Tests;

public sealed class EscrowAccountTests
{
    [Fact]
    public void Mixed_settlement_and_release_only_spend_the_settled_amount()
    {
        var account = new EscrowAccount(Guid.NewGuid(), "USD", 100m);
        account.Reserve(80.1234m);
        account.TopUp(10m);
        account.Settle(40.0123m);
        account.Release(40.1111m);

        Assert.Equal(69.9877m, account.AvailableBalance);
        Assert.Equal(0m, account.HeldEscrowBalance);
    }

    [Fact]
    public void Rejected_second_reservation_preserves_the_first_hold()
    {
        var account = new EscrowAccount(Guid.NewGuid(), "USD", 100m);
        account.Reserve(75m);
        Assert.Throws<InsufficientEscrowException>(() => account.Reserve(25.0001m));
        Assert.Equal(25m, account.AvailableBalance);
        Assert.Equal(75m, account.HeldEscrowBalance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(51)]
    public void Invalid_release_or_settlement_cannot_change_either_balance(int amount)
    {
        var account = new EscrowAccount(Guid.NewGuid(), "USD", 100m);
        account.Reserve(50m);
        Assert.Throws<DomainInvariantException>(() => account.Release(amount));
        Assert.Throws<DomainInvariantException>(() => account.Settle(amount));
        Assert.Equal(50m, account.AvailableBalance);
        Assert.Equal(50m, account.HeldEscrowBalance);
    }

    [Fact]
    public void Repeated_release_cannot_credit_the_account_twice()
    {
        var account = new EscrowAccount(Guid.NewGuid(), "USD", 80m);
        account.Reserve(80m);
        account.Release(80m);
        Assert.Throws<DomainInvariantException>(() => account.Release(80m));
        Assert.Equal(80m, account.AvailableBalance);
        Assert.Equal(0m, account.HeldEscrowBalance);
    }
}
