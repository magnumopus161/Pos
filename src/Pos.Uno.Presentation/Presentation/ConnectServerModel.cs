using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record LanCandidateRow(
    string AbsoluteUri,
    string DisplayLabel,
    bool IsSelected);

[ReactiveBindable]
public sealed partial class ConnectServerModel : IDisposable
{
    private readonly IUnoLanClientEnrollment _enrollment;
    private readonly NavigationCoordinator _nav;
    private readonly CancellationTokenSource _stop = new();
    private IReadOnlyList<LanDiscoveryCandidate> _rawCandidates = [];

    public ConnectServerModel(IUnoLanClientEnrollment enrollment, NavigationCoordinator nav)
    {
        _enrollment = enrollment ?? throw new ArgumentNullException(nameof(enrollment));
        _nav = nav ?? throw new ArgumentNullException(nameof(nav));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> IsWaitingApproval => State<bool>.Value(this, () => false);
    public IState<string> EndpointInput => State<string>.Value(this, () => string.Empty);
    public IState<string> EndpointError => State<string>.Value(this, () => string.Empty);
    public IState<string> NoticeMessage => State<string>.Value(this, () => string.Empty);
    public IState<string> ErrorMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> IsEnrolled => State<bool>.Value(this, () => false);
    public IState<string> EnrolledSummaryText => State<string>.Value(this, () => string.Empty);

    [Value] public IState<IImmutableList<LanCandidateRow>> Candidates => State.Value(this, () => (IImmutableList<LanCandidateRow>)ImmutableList<LanCandidateRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await LoadEnrollmentStateAsync(ct);
        await SearchAsync(ct);
    }

    public async ValueTask LoadEnrollmentStateAsync(CancellationToken ct = default)
    {
        var existing = await _enrollment.GetEnrollmentAsync(ct).ConfigureAwait(false);
        if (existing is null)
        {
            await IsEnrolled.SetAsync(false, ct);
            await EnrolledSummaryText.UpdateAsync(_ => string.Empty, ct);
            return;
        }

        await IsEnrolled.SetAsync(true, ct);
        await EnrolledSummaryText.UpdateAsync(_ =>
            $"Đã ghép nối với {existing.Endpoint} (chứng chỉ {existing.CertificateSha256[..Math.Min(12, existing.CertificateSha256.Length)]}… lúc {existing.EnrolledAt.ToLocalTime().ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)}).", ct);

        if (string.IsNullOrWhiteSpace(await EndpointInput))
            await EndpointInput.UpdateAsync(_ => existing.Endpoint, ct);
    }

    public async ValueTask SearchAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
            var result = await LanDiscovery.DiscoverAsync(
                LanDiscoveryRole.Client,
                UnoLanNetworkPolicy.IsPrivateOrLoopback,
                cancellationToken: linked.Token).ConfigureAwait(false);

            _rawCandidates = result.Candidates;
            var current = (await EndpointInput ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(current) && _rawCandidates.Count == 1)
            {
                current = _rawCandidates[0].Endpoint.AbsoluteUri;
                await EndpointInput.UpdateAsync(_ => current, ct);
                await EndpointError.UpdateAsync(_ => string.Empty, ct);
            }

            await PublishCandidatesAsync(current, ct);
            await NoticeMessage.UpdateAsync(_ => _rawCandidates.Count switch
            {
                0 => "Chưa tìm thấy máy chủ. Kiểm tra Server đang chạy, hai máy cùng mạng và mạng không chặn kết nối giữa các thiết bị.",
                1 => "Đã tìm thấy máy chủ. Bấm Xin kết nối máy chủ để quản trị viên xác nhận trên Server.",
                _ => "Chọn đúng máy chủ của cửa hàng rồi bấm Xin kết nối máy chủ."
            }, ct);
        }
        catch (OperationCanceledException)
        {
            // Ignore navigation/disposal cancellation.
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask SelectCandidateAsync(LanCandidateRow row, CancellationToken ct = default)
    {
        await EndpointInput.UpdateAsync(_ => row.AbsoluteUri, ct);
        await EndpointError.UpdateAsync(_ => string.Empty, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await PublishCandidatesAsync(row.AbsoluteUri, ct);
    }

    public async ValueTask PairOneTapAsync(CancellationToken ct = default)
    {
        var endpoint = (await EndpointInput ?? string.Empty).Trim();
        var valid = LanDiscovery.TryValidateEndpoint(endpoint, UnoLanNetworkPolicy.IsPrivateOrLoopback, out _);
        if (!valid)
        {
            await EndpointError.UpdateAsync(_ => "Chọn máy chủ tìm thấy trong mạng hoặc nhập địa chỉ HTTPS nội bộ hợp lệ.", ct);
            return;
        }

        await EndpointError.UpdateAsync(_ => string.Empty, ct);
        if (await IsBusy)
        {
            // Never swallow an explicit operator action: a silent no-op looks like a broken button.
            await ErrorMessage.UpdateAsync(_ => "Đang tìm máy chủ trong mạng. Đợi vài giây rồi bấm lại.", ct);
            return;
        }
        await IsBusy.SetAsync(true, ct);
        await IsWaitingApproval.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await NoticeMessage.UpdateAsync(_ => string.Empty, ct);

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
            using var transport = new UnoLanPairingTransport(endpoint);
            var join = await transport.PairJoinAsync(DeviceName(), linked.Token).ConfigureAwait(false);
            switch (join.Outcome)
            {
                case UnoPairJoinOutcome.NoWindow:
                    await ErrorMessage.UpdateAsync(_ => "Máy chủ chưa bật cho phép thêm thiết bị. Trên Server: Cài đặt → Ghép máy Client → Cho phép ghép thiết bị mới.", ct);
                    return;
                case UnoPairJoinOutcome.Denied:
                    await ErrorMessage.UpdateAsync(_ => "Máy chủ đã từ chối thiết bị này. Hãy hỏi quản trị viên rồi thử lại.", ct);
                    return;
                case UnoPairJoinOutcome.Expired:
                    await ErrorMessage.UpdateAsync(_ => "Yêu cầu ghép máy đã hết hạn. Hãy gửi lại yêu cầu để quản trị viên xác nhận.", ct);
                    return;
                case UnoPairJoinOutcome.Failed:
                    await ErrorMessage.UpdateAsync(_ => "Không thể xác nhận máy chủ. Kiểm tra kết nối rồi thử lại; tài khoản chưa được gửi đi.", ct);
                    return;
            }

            var enrollment = join.Enrollment!;
            var saved = await _enrollment.ConfigureAsync(enrollment.Endpoint, enrollment.CertificateSha256, linked.Token).ConfigureAwait(false);
            if (!saved.Success)
            {
                await ErrorMessage.UpdateAsync(_ => saved.Error ?? "Không thể lưu cấu hình ghép nối.", ct);
                return;
            }

            await LoadEnrollmentStateAsync(ct);
            await NoticeMessage.UpdateAsync(_ => "Đã ghép nối máy chủ thành công.", ct);
            await _nav.ResolveAndNavigateAsync("/login").ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await ErrorMessage.UpdateAsync(_ => "Kết nối hết thời gian. Hãy gửi lại yêu cầu để quản trị viên xác nhận.", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or ArgumentException or InvalidOperationException)
        {
            await ErrorMessage.UpdateAsync(_ => "Không thể xác nhận máy chủ. Kiểm tra kết nối rồi thử lại; tài khoản chưa được gửi đi.", ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
            await IsWaitingApproval.SetAsync(false, ct);
        }
    }

    public async ValueTask ResetEnrollmentAsync(CancellationToken ct = default)
    {
        var result = await _enrollment.ResetAsync(ct).ConfigureAwait(false);
        if (!result.Success)
        {
            await ErrorMessage.UpdateAsync(_ => result.Error ?? "Không thể xóa cấu hình máy chủ.", ct);
            return;
        }
        await IsEnrolled.SetAsync(false, ct);
        await EnrolledSummaryText.UpdateAsync(_ => string.Empty, ct);
        await NoticeMessage.UpdateAsync(_ => "Đã xóa cấu hình kết nối máy chủ LAN.", ct);
    }

    public async ValueTask GoToLoginAsync(CancellationToken ct = default)
        => await _nav.ResolveAndNavigateAsync("/").ConfigureAwait(false);

    private async Task PublishCandidatesAsync(string selectedUri, CancellationToken ct)
    {
        await Candidates.UpdateAsync(_ => _rawCandidates.Select(c => new LanCandidateRow(
            c.Endpoint.AbsoluteUri,
            $"{c.DisplayName} · {c.Endpoint.Host}",
            string.Equals(c.Endpoint.AbsoluteUri, selectedUri, StringComparison.OrdinalIgnoreCase))).ToImmutableList(), ct);
    }

    private static string DeviceName()
    {
        try
        {
            return string.IsNullOrWhiteSpace(Environment.MachineName) ? "Máy khách" : Environment.MachineName.Trim();
        }
        catch
        {
            return "Máy khách";
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
