using System.Collections.Immutable;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

// Each group keeps its own file; the model class itself is partial and the page binds all of them.
public sealed partial class SettingsModel
{
    public async ValueTask UpdateVatModeAsync(int modeIndex, CancellationToken ct = default)
    {
        await VatModeIndex.SetAsync(modeIndex == 1 ? 1 : 0, ct);
        await VatModeChangePending.SetAsync(false, ct);
        await UpdateVatExampleAsync(ct);
    }

    public async ValueTask UpdateVatExampleAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        var mode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        var rate = TryParseVatPercent(percentText, out var pct, out _) ? pct / 100m : 0.10m;
        const decimal price = 25_000m;
        var tax = Vat.Compute(price, rate, mode);
        var label = $"{Vat.ToPercentage(rate):0.##}%";
        var example = mode == VatPricingMode.TaxInclusive
            ? $"Ví dụ giá {Money.Format(price)}, VAT {label}: khách trả {Money.Format(price)}, trong đó VAT {Money.Format(tax)} và giá chưa thuế {Money.Format(price - tax)}."
            : $"Ví dụ giá {Money.Format(price)}, VAT {label}: cộng VAT {Money.Format(tax)}, khách trả {Money.Format(price + tax)}.";
        await VatExampleText.UpdateAsync(_ => example, ct);
    }

    // LAN Server: approve joining Client devices (no-op on Local / LAN-Client builds)
    public IState<bool> ShowClientPairing => State<bool>.Value(this, () => false);
    public IState<string> LanServerEndpointText => State<string>.Value(this, () => string.Empty);
    public IState<bool> LanPairingEnabled => State<bool>.Value(this, () => false);
    public IState<bool> HasPendingJoin => State<bool>.Value(this, () => false);
    public IState<string> PendingJoinText => State<string>.Value(this, () => string.Empty);
    public IState<string> ClientPairingMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> ClientPairingError => State<bool>.Value(this, () => false);
    private Guid? _pendingJoinId;

    /// <summary>Refreshes the server pairing surface; safe to call from a UI timer on every role.</summary>
    public async ValueTask RefreshClientPairingAsync(CancellationToken ct = default)
    {
        var canApprove = _lanServer.CanApproveJoins && _lanServer.IsRunning;
        await ShowClientPairing.SetAsync(canApprove, ct);
        if (!canApprove)
        {
            await HasPendingJoin.SetAsync(false, ct);
            _pendingJoinId = null;
            return;
        }

        await LanServerEndpointText.UpdateAsync(_ => _lanServer.Endpoint ?? string.Empty, ct);
        await LanPairingEnabled.SetAsync(_lanServer.PairingEnabled, ct);

        var pending = _lanServer.PendingJoin();
        _pendingJoinId = pending?.RequestId;
        await HasPendingJoin.SetAsync(pending is not null, ct);
        await PendingJoinText.UpdateAsync(
            _ => pending is null
                ? string.Empty
                : $"Thiết bị \"{pending.DeviceName}\" xin ghép nối lúc {pending.ReceivedAt.ToLocalTime():HH:mm:ss}.",
            ct);
    }

    public async ValueTask ApprovePendingJoinAsync(CancellationToken ct = default)
    {
        var id = _pendingJoinId;
        if (id is null)
        {
            await RefreshClientPairingAsync(ct);
            return;
        }

        var approved = _lanServer.ApproveJoin(id.Value);
        await ClientPairingError.SetAsync(!approved, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => approved ? "Đã cho phép thiết bị ghép nối máy chủ." : "Không thể cho phép thiết bị này; yêu cầu có thể đã hết hạn.",
            ct);
        await RefreshClientPairingAsync(ct);
    }

    public async ValueTask DenyPendingJoinAsync(CancellationToken ct = default)
    {
        var id = _pendingJoinId;
        if (id is null)
        {
            await RefreshClientPairingAsync(ct);
            return;
        }

        var denied = _lanServer.DenyJoin(id.Value);
        await ClientPairingError.SetAsync(false, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => denied ? "Đã từ chối thiết bị xin ghép nối." : "Yêu cầu ghép nối không còn hiệu lực.",
            ct);
        await RefreshClientPairingAsync(ct);
    }

    public async ValueTask SetLanPairingEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        var applied = _lanServer.SetPairingEnabled(enabled);
        await LanPairingEnabled.SetAsync(applied, ct);
        await ClientPairingError.SetAsync(!applied, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => applied
                ? (enabled ? "Đang cho phép ghép thiết bị mới." : "Đã tắt ghép thiết bị mới.")
                : "Không thể đổi trạng thái ghép nối trên thiết bị này.",
            ct);
    }

    public async ValueTask SaveVatAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        if (!TryParseVatPercent(percentText, out var pct, out var err))
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => err ?? "Mức VAT không hợp lệ.", ct);
            return;
        }
        var selectedMode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        if (selectedMode != _savedVatMode && !await VatModeChangePending)
        {
            await VatModeChangePending.SetAsync(true, ct);
            await VatError.SetAsync(false, ct);
            await VatMessage.UpdateAsync(_ => string.Empty, ct);
            return;
        }
        await PersistVatAsync(pct, selectedMode, ct);
    }

    public async ValueTask ConfirmVatModeChangeAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        if (!TryParseVatPercent(percentText, out var pct, out var err))
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => err ?? "Mức VAT không hợp lệ.", ct);
            await VatModeChangePending.SetAsync(false, ct);
            return;
        }
        var selectedMode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        await PersistVatAsync(pct, selectedMode, ct);
    }

    public async ValueTask CancelVatModeChangeAsync(CancellationToken ct = default)
    {
        await VatModeChangePending.SetAsync(false, ct);
        await VatModeIndex.SetAsync(_savedVatMode == VatPricingMode.TaxInclusive ? 1 : 0, ct);
        await UpdateVatExampleAsync(ct);
    }

    private async Task PersistVatAsync(decimal percentage, VatPricingMode mode, CancellationToken ct)
    {
        try
        {
            var saved = await _settings.SetVatPolicyAsync(Vat.FromPercentage(percentage), mode).ConfigureAwait(false);
            _savedVatMode = saved.Mode;
            await VatModeChangePending.SetAsync(false, ct);
            if (_cart.IsEmpty && _cart.OpenBillId is null && !_cart.IsPaymentLocked)
                _cart.SetVatPolicy(saved);
            await VatError.SetAsync(false, ct);
            await VatMessage.UpdateAsync(_ => "Đã lưu chính sách VAT cho toàn cửa hàng.", ct);
            await UpdateVatExampleAsync(ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => "Chưa lưu được chính sách VAT. " + ex.Message, ct);
        }
    }

    internal static bool TryParseVatPercent(string? text, out decimal percentage, out string? error)
    {
        percentage = 0m;
        error = null;
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0) { error = "Nhập mức VAT từ 0 đến 100%."; return false; }
        if (value.Contains(',') && value.Contains('.')) { error = "Chỉ dùng một dấu thập phân (dấu phẩy hoặc dấu chấm)."; return false; }
        var normalized = value.Replace(',', '.');
        if (normalized.Count(c => c == '.') > 1 || normalized.Any(c => !(char.IsAsciiDigit(c) || c == '.')))
        { error = "Mức VAT chỉ gồm chữ số và một dấu thập phân."; return false; }
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out percentage))
        { error = "Mức VAT không hợp lệ."; return false; }
        if (percentage is < 0m or > 100m) { error = "VAT phải nằm trong khoảng từ 0 đến 100%."; return false; }
        if (decimal.Round(percentage, 2) != percentage) { error = "VAT chỉ có tối đa 2 chữ số thập phân."; return false; }
        return true;
    }

    // Payments & Drawer
}
