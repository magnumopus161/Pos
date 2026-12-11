using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record WaiterDeviceRow(
    string Id,
    string TitleText,
    string MetaText,
    string StatusLabel,
    bool CanRevoke);

public sealed partial record WaiterAuditRow(
    string Id,
    string SummaryText);

[ReactiveBindable]
public sealed partial class WaiterDevicesModel
{
    private readonly ISelfOrderLanHost _lanHost;
    private readonly IWaiterWorkflow _waiter;
    private readonly IPosSession _auth;
    private SelfOrderLanHostStatus _lanStatus = new(false, false, false, null, string.Empty, string.Empty);

    public WaiterDevicesModel(ISelfOrderLanHost lanHost, IWaiterWorkflow waiter, IPosSession auth)
    {
        _lanHost = lanHost ?? throw new ArgumentNullException(nameof(lanHost));
        _waiter = waiter ?? throw new ArgumentNullException(nameof(waiter));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> LanIsRunning => State<bool>.Value(this, () => false);
    public IState<string> LanBannerMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> LanBannerIsError => State<bool>.Value(this, () => false);

    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> IssuedPairCode => State<string>.Value(this, () => string.Empty);
    public IState<string> IssuedPairUrl => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasIssuedPairing => State<bool>.Value(this, () => false);

    [Value] public IState<IImmutableList<WaiterDeviceRow>> Devices => State.Value(this, () => (IImmutableList<WaiterDeviceRow>)ImmutableList<WaiterDeviceRow>.Empty);
    [Value] public IState<IImmutableList<WaiterAuditRow>> AuditEntries => State.Value(this, () => (IImmutableList<WaiterAuditRow>)ImmutableList<WaiterAuditRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await _lanHost.StartAsync(ct).ConfigureAwait(false);
        await SyncLanStatusAsync(ct);
        await ReloadAsync(ct);
    }

    public async ValueTask RefreshAsync(CancellationToken ct = default)
    {
        await _lanHost.ReloadSettingsAsync(ct).ConfigureAwait(false);
        await SyncLanStatusAsync(ct);
        await ReloadAsync(ct);
        await SetFeedbackAsync("Đã làm mới thiết bị phục vụ LAN.", isError: false, ct);
    }

    public async ValueTask IssuePairingAsync(CancellationToken ct = default)
    {
        if (_auth.User is not { } actor)
        {
            await SetFeedbackAsync("Cần đăng nhập tài khoản quản trị để phát hành mã ghép thiết bị.", isError: true, ct);
            return;
        }
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            await SyncLanStatusAsync(ct);
            var issue = await _waiter.IssuePairingAsync(actor, ct).ConfigureAwait(false);
            var pairUrl = _lanStatus.WaiterPairUrl(issue.Code);
            await IssuedPairCode.UpdateAsync(_ => issue.Code, ct);
            await IssuedPairUrl.UpdateAsync(_ => pairUrl, ct);
            await HasIssuedPairing.SetAsync(true, ct);
            await SetFeedbackAsync("Đã phát hành mã ghép thiết bị phục vụ LAN.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask DismissPairingAsync(CancellationToken ct = default)
    {
        await IssuedPairCode.UpdateAsync(_ => string.Empty, ct);
        await IssuedPairUrl.UpdateAsync(_ => string.Empty, ct);
        await HasIssuedPairing.SetAsync(false, ct);
    }

    public async ValueTask RevokeDeviceAsync(WaiterDeviceRow row, CancellationToken ct = default)
    {
        if (_auth.User is not { } actor)
        {
            await SetFeedbackAsync("Cần đăng nhập tài khoản quản trị để thu hồi thiết bị.", isError: true, ct);
            return;
        }
        try
        {
            await _waiter.RevokeAsync(actor, row.Id, ct).ConfigureAwait(false);
            await SetFeedbackAsync("Đã thu hồi thiết bị phục vụ.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    private async Task SyncLanStatusAsync(CancellationToken ct)
    {
        _lanStatus = await _lanHost.StatusAsync(ct).ConfigureAwait(false);
        await LanIsRunning.SetAsync(_lanStatus.IsRunning, ct);

        if (!_lanStatus.IsRunning)
        {
            await LanBannerIsError.SetAsync(true, ct);
            await LanBannerMessage.UpdateAsync(_ => _lanStatus.StartError ?? "Không thể mở kết nối thiết bị. Kiểm tra port và firewall rồi khởi động lại ứng dụng.", ct);
        }
        else
        {
            await LanBannerIsError.SetAsync(false, ct);
            await LanBannerMessage.UpdateAsync(_ => $"Địa chỉ nhân viên: {_lanStatus.WaiterBaseUrl}. Thiết bị mất quyền ngay khi tài khoản/vai trò bị khóa hoặc phiên bị thu hồi.", ct);
        }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        if (_auth.User is not { } actor)
        {
            await Devices.UpdateAsync(_ => ImmutableList<WaiterDeviceRow>.Empty, ct);
            await AuditEntries.UpdateAsync(_ => ImmutableList<WaiterAuditRow>.Empty, ct);
            return;
        }
        try
        {
            var devices = await _waiter.DevicesAsync(actor, ct).ConfigureAwait(false);
            await Devices.UpdateAsync(_ => devices.Select(d => new WaiterDeviceRow(
                d.Id,
                $"{d.Name} · {d.UserDisplayName}",
                $"Ghép nối {d.PairedAt.ToLocalTime().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)} · hoạt động gần nhất {d.LastSeenAt.ToLocalTime().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)}",
                d.RevokedAt is not null ? "Đã thu hồi" : "Đang hoạt động",
                d.RevokedAt is null)).ToImmutableList(), ct);

            var audit = await _waiter.AuditAsync(actor, 20, ct).ConfigureAwait(false);
            await AuditEntries.UpdateAsync(_ => audit.Take(10).Select(a =>
            {
                var rev = a.Revision is null ? string.Empty : $" · bill r{a.Revision}";
                return new WaiterAuditRow(
                    a.Id,
                    $"{a.Action} · {a.OccurredAt.ToLocalTime().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)} · nhân viên {a.ActorId}{rev}");
            }).ToImmutableList(), ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
