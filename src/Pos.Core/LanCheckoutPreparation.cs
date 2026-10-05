namespace Pos.Core;

/// <summary>No client prices, cart, session, settings or identity are accepted.</summary>
public sealed record LanPrepareCheckoutCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string? ExpectedTableId = null, string? ExpectedTableRevision = null);

/// <summary>Configured methods are not implemented operation capabilities. No provider configuration is exposed.</summary>
public sealed record LanCheckoutCapabilities(bool CashEnabled, bool CardEnabled, bool QrEnabled,
    bool SplitCashQrEnabled, EdcMode CardMode,
    bool CanAdvanceCash = false, bool CanAdvanceCard = false, bool CanCreateQr = false,
    bool CanComplete = false);

/// <summary>Immutable preparation v1 projection, not a current-session read or payment authorization.</summary>
public sealed record LanPreparedCheckoutSession(string Id, int Version, PaymentSessionStatus Status,
    decimal Total, decimal Paid, decimal Remaining);

public enum LanCheckoutPreparationOutcome { Applied, Replayed, Missing, Conflict, ChangedIntent, Invalid }
public sealed record LanCheckoutPreparationResult(LanCheckoutPreparationOutcome Outcome,
    string? BillId = null, string? OrderCode = null, int? BillRevision = null,
    string? TableId = null, string? TableRevision = null,
    LanPreparedCheckoutSession? Session = null, LanCheckoutCapabilities? Capabilities = null);

/// <summary>Server-only boundary. Caller supplies freshly authorized bearer identity/open shift, never UI session wrappers.</summary>
public interface ILanCheckoutPreparationStore
{
    Task<LanCheckoutPreparationResult> PrepareCheckoutAsync(LanPrepareCheckoutCommand command,
        string actorId, string actorName, string shiftId);
    /// <summary>Exact read-only receipt lookup. Null is unresolved, not rejected. Never initializes or recovers sessions.</summary>
    Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command,
        string actorId, string shiftId);
}

public static class LanCheckoutPreparationValidation
{
    public static bool IsValid(LanPrepareCheckoutCommand? command) => command is not null &&
        command.CommandId != Guid.Empty && Token(command.BillId, 128) && command.ExpectedBillRevision is >= 1 and < int.MaxValue &&
        (command.ExpectedTableId is null && command.ExpectedTableRevision is null ||
         Token(command.ExpectedTableId, 128) && Token(command.ExpectedTableRevision, 128));

    private static bool Token(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maximum && value == value.Trim() && !value.Any(char.IsControl);
}
