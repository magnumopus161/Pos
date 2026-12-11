using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record SelfOrderSessionRow(
    string Id,
    string TitleText,
    string RoutingText,
    string StatusLabel,
    bool CanRevoke);

public sealed partial record SelfOrderRequestRow(
    string Id,
    string OrderCode,
    string HeaderTitle,
    string MetaText,
    string StatusLabel,
    string LinesSummary,
    string TotalsSummary,
    string NextStepText,
    string RejectionReason,
    bool IsPending,
    bool CanOpenBills);

[ReactiveBindable]
public sealed partial class SelfOrdersModel : IDisposable
{
    private readonly ISelfOrderWorkflow _workflow;
    private readonly ISelfOrderLanHost _lanHost;
    private readonly IPosSession _auth;
    private readonly NavigationCoordinator _nav;
    private SelfOrderLanHostStatus _lanStatus = new(false, false, false, null, string.Empty, string.Empty);
    private int _disposed;

    public SelfOrdersModel(
        ISelfOrderWorkflow workflow,
        ISelfOrderLanHost lanHost,
        IPosSession auth,
        NavigationCoordinator nav)
    {
        _workflow = workflow ?? throw new ArgumentNullException(nameof(workflow));
        _lanHost = lanHost ?? throw new ArgumentNullException(nameof(lanHost));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _nav = nav ?? throw new ArgumentNullException(nameof(nav));
        _workflow.RequestsChanged += OnRequestsChanged;
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> LanEnabled => State<bool>.Value(this, () => false);
    public IState<bool> LanIsRunning => State<bool>.Value(this, () => false);
    public IState<string> LanBannerMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> LanBannerIsError => State<bool>.Value(this, () => false);

    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> IssuedUrl => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasIssuedUrl => State<bool>.Value(this, () => false);

    public IState<string> RejectTargetId => State<string>.Value(this, () => string.Empty);
    public IState<string> RejectTargetCode => State<string>.Value(this, () => string.Empty);
    public IState<string> RejectReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> IsRejectDialogOpen => State<bool>.Value(this, () => false);

    [Value] public IState<IImmutableList<SelfOrderSessionRow>> Sessions => State.Value(this, () => (IImmutableList<SelfOrderSessionRow>)ImmutableList<SelfOrderSessionRow>.Empty);
    [Value] public IState<IImmutableList<SelfOrderRequestRow>> Requests => State.Value(this, () => (IImmutableList<SelfOrderRequestRow>)ImmutableList<SelfOrderRequestRow>.Empty);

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
        await SetFeedbackAsync("Đã làm mới QR và yêu cầu khách.", isError: false, ct);
    }

    public async ValueTask IssueShopQrAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            await SyncLanStatusAsync(ct);
            var baseUrl = string.IsNullOrWhiteSpace(_lanStatus.PublicBaseUrl) ? "http://127.0.0.1:8080/" : _lanStatus.PublicBaseUrl;
            var issued = await _workflow.IssueShopAsync(SelfOrderRoutingMode.StaffApproval, baseUrl, ct).ConfigureAwait(false);
            await IssuedUrl.UpdateAsync(_ => issued.Url, ct);
            await HasIssuedUrl.SetAsync(true, ct);
            await SetFeedbackAsync("Đã phát hành QR cửa hàng mới.", isError: false, ct);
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

    public async ValueTask DismissIssuedQrAsync(CancellationToken ct = default)
    {
        await IssuedUrl.UpdateAsync(_ => string.Empty, ct);
        await HasIssuedUrl.SetAsync(false, ct);
    }

    public async ValueTask RevokeSessionAsync(SelfOrderSessionRow row, CancellationToken ct = default)
    {
        try
        {
            await _workflow.RevokeAsync(row.Id, ct).ConfigureAwait(false);
            await SetFeedbackAsync("Đã thu hồi QR.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask AcceptRequestAsync(SelfOrderRequestRow row, CancellationToken ct = default)
    {
        if (_auth.User is not { } actor)
        {
            await SetFeedbackAsync("Cần đăng nhập tài khoản POS trước khi xác nhận.", isError: true, ct);
            return;
        }
        try
        {
            await _workflow.AcceptAsync(row.Id, actor.Id, _auth.WorkSession?.Id, ct).ConfigureAwait(false);
            await SetFeedbackAsync($"Đã xác nhận yêu cầu {row.OrderCode}.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
            await ReloadAsync(ct);
        }
    }

    public async ValueTask BeginRejectAsync(SelfOrderRequestRow row, CancellationToken ct = default)
    {
        await RejectTargetId.UpdateAsync(_ => row.Id, ct);
        await RejectTargetCode.UpdateAsync(_ => row.OrderCode, ct);
        await RejectReasonInput.UpdateAsync(_ => string.Empty, ct);
        await IsRejectDialogOpen.SetAsync(true, ct);
    }

    public async ValueTask CancelRejectAsync(CancellationToken ct = default)
    {
        await RejectTargetId.UpdateAsync(_ => string.Empty, ct);
        await RejectTargetCode.UpdateAsync(_ => string.Empty, ct);
        await RejectReasonInput.UpdateAsync(_ => string.Empty, ct);
        await IsRejectDialogOpen.SetAsync(false, ct);
    }

    public async ValueTask ConfirmRejectAsync(CancellationToken ct = default)
    {
        if (_auth.User is not { } actor)
        {
            await SetFeedbackAsync("Cần đăng nhập tài khoản POS trước khi từ chối.", isError: true, ct);
            return;
        }
        var targetId = await RejectTargetId ?? string.Empty;
        var reason = (await RejectReasonInput ?? string.Empty).Trim();
        try
        {
            await _workflow.RejectAsync(targetId, actor.Id, reason, ct).ConfigureAwait(false);
            await IsRejectDialogOpen.SetAsync(false, ct);
            await RejectTargetId.UpdateAsync(_ => string.Empty, ct);
            await RejectTargetCode.UpdateAsync(_ => string.Empty, ct);
            await RejectReasonInput.UpdateAsync(_ => string.Empty, ct);
            await SetFeedbackAsync("Đã từ chối yêu cầu QR.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask OpenBillsAsync(CancellationToken ct = default)
        => await _nav.ResolveAndNavigateAsync("/bills").ConfigureAwait(false);

    public async ValueTask OpenSettingsAsync(CancellationToken ct = default)
        => await _nav.ResolveAndNavigateAsync("/settings").ConfigureAwait(false);

    private void OnRequestsChanged(object? sender, EventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        _ = Task.Run(async () =>
        {
            try { await ReloadAsync(CancellationToken.None).ConfigureAwait(false); }
            catch { }
        });
    }

    private async Task SyncLanStatusAsync(CancellationToken ct)
    {
        _lanStatus = await _lanHost.StatusAsync(ct).ConfigureAwait(false);
        await LanEnabled.SetAsync(_lanStatus.Enabled, ct);
        await LanIsRunning.SetAsync(_lanStatus.IsRunning, ct);

        if (!_lanStatus.Enabled)
        {
            await LanBannerIsError.SetAsync(true, ct);
            await LanBannerMessage.UpdateAsync(_ => "LAN self-order đang tắt. Vào Cài đặt → QR tự gọi món qua LAN để bật rồi làm mới hoặc khởi động lại ứng dụng.", ct);
        }
        else if (!_lanStatus.IsRunning)
        {
            await LanBannerIsError.SetAsync(true, ct);
            await LanBannerMessage.UpdateAsync(_ => _lanStatus.StartError ?? "LAN host chưa sẵn sàng. Kiểm tra port và khởi động lại ứng dụng.", ct);
        }
        else
        {
            await LanBannerIsError.SetAsync(false, ct);
            await LanBannerMessage.UpdateAsync(_ => $"Máy chủ LAN: {_lanStatus.PublicBaseUrl}. Chỉ chia sẻ trong mạng cửa hàng tin cậy; không mở port trực tiếp ra Internet.", ct);
        }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        try
        {
            var sessions = await _workflow.SessionsAsync(ct).ConfigureAwait(false);
            await Sessions.UpdateAsync(_ => sessions.Select(s => new SelfOrderSessionRow(
                s.Id,
                "QR cửa hàng",
                "Khách chọn khu vực/bàn trên web · Nhân viên xác nhận",
                s.RevokedAt is not null ? "Đã thu hồi" : "Đang dùng",
                s.RevokedAt is null)).ToImmutableList(), ct);

            var requests = await _workflow.RequestsAsync(100, ct).ConfigureAwait(false);
            await Requests.UpdateAsync(_ => requests.Select(BuildRequestRow).ToImmutableList(), ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    private static SelfOrderRequestRow BuildRequestRow(SelfOrderRequest r)
    {
        var (linesSummary, vatPolicy) = ParseSnapshot(r.CartJson);
        var vatLabel = vatPolicy is null || Vat.ShowTransactionalRow(vatPolicy.Rate)
            ? $" · {(vatPolicy?.Mode == VatPricingMode.TaxInclusive ? "Đã gồm VAT" : "VAT")}: {Money.Format(r.Tax)}"
            : string.Empty;
        var totals = $"Tạm tính: {Money.Format(r.Subtotal)} · Giảm: {Money.Format(r.DiscountTotal)}{vatLabel} · Tổng: {Money.Format(r.Total)}";
        var canOpenBills = r.Status is SelfOrderRequestStatus.Accepted or SelfOrderRequestStatus.SentToKitchen;
        var nextStep = canOpenBills
            ? (r.Status == SelfOrderRequestStatus.SentToKitchen
                ? $"Món đã gửi bar/bếp. Mở danh sách bill và chọn {r.OrderCode} để thêm món hoặc thanh toán."
                : $"Bước tiếp theo: mở danh sách bill, chọn {r.OrderCode} để thêm món hoặc thanh toán.")
            : string.Empty;
        var statusLabel = r.Status switch
        {
            SelfOrderRequestStatus.Pending => "Chờ xác nhận",
            SelfOrderRequestStatus.Processing => "Đang xử lý",
            SelfOrderRequestStatus.Accepted or SelfOrderRequestStatus.SentToKitchen => "Đã vào bill",
            _ => "Đã từ chối"
        };

        return new SelfOrderRequestRow(
            r.Id,
            r.OrderCode,
            $"{r.OrderCode} · {r.TableName}",
            $"{r.Source} · {r.CreatedAt.ToLocalTime().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)}",
            statusLabel,
            linesSummary,
            totals,
            nextStep,
            string.IsNullOrWhiteSpace(r.RejectionReason) ? string.Empty : $"Lý do: {r.RejectionReason}",
            r.Status == SelfOrderRequestStatus.Pending,
            canOpenBills);
    }

    private static (string LinesSummary, VatPolicy? VatPolicy) ParseSnapshot(string cartJson)
    {
        try
        {
            var snap = JsonSerializer.Deserialize<OpenBillCartSnapshot>(cartJson);
            if (snap is null) return (string.Empty, null);
            var parts = snap.Lines.Select(line =>
            {
                var opts = line.SelectedOptions.Count > 0
                    ? " · " + string.Join(" · ", line.SelectedOptions.Select(o => o.ValueLabel))
                    : string.Empty;
                var note = string.IsNullOrWhiteSpace(line.Note) ? string.Empty : $" · “{line.Note}”";
                return $"{line.Quantity} × {line.Product.Name}{opts}{note}";
            });
            return (string.Join("\n", parts), new VatPolicy(snap.VatRate, snap.VatMode, snap.VatPolicyRevision));
        }
        catch (JsonException)
        {
            return (string.Empty, null);
        }
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            _workflow.RequestsChanged -= OnRequestsChanged;
    }
}
