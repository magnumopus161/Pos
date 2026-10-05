using System.Text.Json;

namespace Pos.Core;

public enum LanQrPaymentIntentLoadStatus { None, Restored, Invalid, ServerMismatch }
public sealed record LanQrPaymentIntentLoadResult(LanQrPaymentIntentLoadStatus Status,
    LanCreateQrPaymentCommand? Command = null);

/// <summary>No local success, provider proof, amount, credentials or bearer may be persisted.</summary>
public interface ILanQrPaymentIntentStore
{
    Task SavePendingQrIntentAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default);
    Task<LanQrPaymentIntentLoadResult> LoadPendingQrIntentAsync(CancellationToken cancellationToken = default);
    Task ClearPendingQrIntentAsync(Guid commandId, CancellationToken cancellationToken = default);
}

/// <summary>Bounded, versioned codec. Invalid/mismatched payloads must never be overwritten or silently cleared.</summary>
public static class LanQrPaymentIntentCodec
{
    public const int MaximumLength = 4096;
    private sealed record Payload(int Version, string Endpoint, string Pin, LanCreateQrPaymentCommand Command);

    public static bool IsValid(LanCreateQrPaymentCommand? command) => command is not null
        && command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId)
        && command.BillId.Length <= 128 && !command.BillId.Any(char.IsControl)
        && command.ExpectedBillRevision > 0;

    public static string Encode(LanCreateQrPaymentCommand command, string endpoint, string pin)
    {
        if (!IsValid(command) || string.IsNullOrWhiteSpace(endpoint) || !ValidPin(pin))
            throw new ArgumentException("Invalid LAN QR intent or server binding.");
        var json = JsonSerializer.Serialize(new Payload(1, endpoint, pin, command));
        if (json.Length > MaximumLength) throw new ArgumentException("LAN QR intent payload is too large.");
        return json;
    }

    public static LanQrPaymentIntentLoadResult Decode(string? json, string endpoint, string pin)
    {
        if (json is null) return new(LanQrPaymentIntentLoadStatus.None);
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumLength)
            return new(LanQrPaymentIntentLoadStatus.Invalid);
        Payload? payload;
        try { payload = JsonSerializer.Deserialize<Payload>(json); }
        catch (JsonException) { return new(LanQrPaymentIntentLoadStatus.Invalid); }
        if (payload?.Version != 1 || !IsValid(payload.Command)
            || string.IsNullOrWhiteSpace(payload.Endpoint) || !ValidPin(payload.Pin))
            return new(LanQrPaymentIntentLoadStatus.Invalid);
        if (!string.Equals(endpoint, payload.Endpoint, StringComparison.Ordinal)
            || !string.Equals(pin, payload.Pin, StringComparison.OrdinalIgnoreCase))
            return new(LanQrPaymentIntentLoadStatus.ServerMismatch);
        return new(LanQrPaymentIntentLoadStatus.Restored, payload.Command);
    }

    private static bool ValidPin(string? pin) => pin is { Length: 64 } && pin.All(Uri.IsHexDigit);
}
