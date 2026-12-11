using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// The session-based QR intent: the Client says how much cash the customer pays, and the Server derives the QR part
/// from its own stored session. The contract is bounded before anything reaches storage or a provider.
/// </summary>
public sealed class LanCreateSessionQrValidationTests
{
    private static LanCreateSessionQrCommand Command(decimal cashPart = 0m, string? bill = "bill-1",
        string sessionId = "0123456789abcdef0123456789abcdef", int billRevision = 2, int sessionVersion = 1) =>
        new(Guid.NewGuid(), bill!, billRevision, sessionId, sessionVersion, cashPart);

    [Fact]
    public void A_well_formed_intent_is_canonical()
    {
        var command = Command(10_000m);
        Assert.Equal(command, LanCreateSessionQrValidation.Normalize(command));
    }

    [Theory]
    [InlineData(0)]     // pure QR: the whole remaining is paid by transfer
    [InlineData(10_000)]
    [InlineData(1_000_000_000)]
    public void Valid_cash_parts_are_accepted(decimal cashPart) =>
        Assert.NotNull(LanCreateSessionQrValidation.Normalize(Command(cashPart)));

    private static LanSettleSessionQrCommand Settle(string? bill = "bill-1", string sessionId = "0123456789abcdef0123456789abcdef",
        int billRevision = 2, int sessionVersion = 1) =>
        new(Guid.NewGuid(), bill!, billRevision, sessionId, sessionVersion);

    [Fact]
    public void A_settlement_intent_carries_identity_only_and_is_bounded()
    {
        var command = Settle();
        Assert.Equal(command, LanCreateSessionQrValidation.Normalize(command));
        // No amount, funding claim or provider status is expressible: the Server asks the provider itself.
        Assert.Null(LanCreateSessionQrValidation.Normalize((LanSettleSessionQrCommand?)null));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle() with { CommandId = Guid.Empty }));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(bill: " ")));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(bill: new string('x', 129))));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(sessionId: "not-a-guid")));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(sessionId: Guid.Empty.ToString("N"))));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(billRevision: 0)));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Settle(sessionVersion: 0)));
    }

    [Fact]
    public void Malformed_intents_never_reach_storage()
    {
        Assert.Null(LanCreateSessionQrValidation.Normalize((LanCreateSessionQrCommand?)null));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command() with { CommandId = Guid.Empty }));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(bill: " ")));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(bill: new string('x', 129))));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(sessionId: "not-a-guid")));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(sessionId: Guid.Empty.ToString("N"))));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(billRevision: 0)));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(sessionVersion: 0)));
        // A negative or non-whole VND cash part is not an intent the Server can honour.
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(-1m)));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(1_500.5m)));
        Assert.Null(LanCreateSessionQrValidation.Normalize(Command(1_000_000_001m)));
        // Identity is required too: a request without an actor or a shift is refused before the store is called.
        Assert.False(LanCreateSessionQrValidation.IsIdentity("", "shift"));
        Assert.False(LanCreateSessionQrValidation.IsIdentity("actor", " "));
        Assert.True(LanCreateSessionQrValidation.IsIdentity("actor", "shift"));
    }
}