using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanCheckoutTenderTests
{
    private static PaymentSession Resolve(LanCheckoutTender tender) => LanCheckoutTenderResolver.Resolve(
        tender, 100000, "LAN-ORDER", "actor", "Cashier", "shift", "server-snapshot", DateTimeOffset.UtcNow);

    [Theory]
    [InlineData(100000, 120000, 0, null)]
    [InlineData(0, 0, 100000, "EDC-1")]
    [InlineData(40000, 50000, 60000, " EDC-1 ")]
    public void Valid_allocation_uses_server_total_and_actor(int cash, int tendered, int card, string? reference)
    {
        var session = Resolve(new(cash, tendered, card, reference));
        Assert.Equal(100000m, session.Total);
        Assert.Equal(100000m, session.PaidAmount);
        Assert.Equal(0m, session.Remaining);
        Assert.Equal("actor", session.CashierId);
        Assert.Equal("shift", session.WorkSessionId);
        Assert.Equal("server-snapshot", session.SnapshotKey);
        Assert.All(session.Lines, line => Assert.Equal(PaymentLineStatus.Succeeded, line.Status));
        if (card > 0)
        {
            var line = Assert.Single(session.Lines, l => l.Method == PaymentMethod.Card);
            Assert.Equal("EDC-1", line.Reference);
            Assert.Equal(PaymentConfirmationSource.Manual, line.ConfirmationSource);
        }
        if (cash > 0)
            Assert.Equal(tendered - cash, Assert.Single(session.Lines, l => l.Method == PaymentMethod.Cash).Change);
    }

    [Theory]
    [InlineData(40000, 50000, 50000, "EDC")]
    [InlineData(40000, 50000, 70000, "EDC")]
    [InlineData(40000, 30000, 60000, "EDC")]
    [InlineData(0, 1, 100000, "EDC")]
    [InlineData(0, 0, 100000, " ")]
    [InlineData(100000, 100000, 0, "EDC")]
    [InlineData(0, 0, 100000, "EDC\n1")]
    public void Invalid_allocation_or_reference_is_rejected(int cash, int tendered, int card, string reference) =>
        Assert.Throws<InvalidOperationException>(() => Resolve(new(cash, tendered, card, reference)));

    [Fact]
    public void Oversized_reference_and_hostile_decimal_are_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(new(0, 0, 100000, new string('x', 129))));
        Assert.ThrowsAny<Exception>(() => Resolve(new(decimal.MaxValue, decimal.MaxValue, decimal.MaxValue, "EDC")));
        Assert.ThrowsAny<Exception>(() => Resolve(new(-1, 0, 100001, "EDC")));
        Assert.ThrowsAny<Exception>(() => Resolve(new(0.5m, 1, 99999.5m, "EDC")));
    }
}
