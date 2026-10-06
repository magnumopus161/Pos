using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pos.Core;

public sealed partial class LanPinnedClient
{
    /// <summary>Upper bound for one shared-service request or reply body.</summary>
    public const int MaxServiceBodyBytes = 16 * 1024 * 1024;

    internal const string ServiceUnavailableMessage =
        "Không kết nối được máy chủ POS. Kiểm tra mạng LAN rồi thử lại; dữ liệu chưa được thay đổi trên máy này.";

    /// <summary>
    /// Executes one shared service call on the pinned Server. A lost reply is reported as an
    /// <see cref="IOException"/> (outcome unknown), never as success.
    /// </summary>
    public async Task<JsonElement?> InvokeServiceAsync(LanServiceCall call, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(call);
        var token = CurrentToken ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/services")
        { Content = JsonContent.Create(call, options: LanRemoteServiceJson.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try { response = await _serviceHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false); }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken))
        {
            throw new IOException(ServiceUnavailableMessage, error);
        }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ClearTokenOnUnauthorized(response, token);
                throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
            }
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new UnauthorizedAccessException("Máy chủ từ chối thao tác này cho tài khoản/ca hiện tại.");
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new NotSupportedException("Máy chủ chưa hỗ trợ thao tác này. Cập nhật máy chủ và máy khách cùng phiên bản.");
            if (!response.IsSuccessStatusCode)
                throw new IOException(ServiceUnavailableMessage);
            if (response.Content.Headers.ContentLength is > MaxServiceBodyBytes)
                throw new InvalidDataException("Phản hồi từ máy chủ quá lớn.");
            LanServiceReply? reply;
            try { reply = await response.Content.ReadFromJsonAsync<LanServiceReply>(LanRemoteServiceJson.Options, cancellationToken).ConfigureAwait(false); }
            catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken))
            {
                throw new IOException(ServiceUnavailableMessage, error);
            }
            if (reply is null) throw new IOException(ServiceUnavailableMessage);
            if (reply.Fault is { } fault) throw LanRemoteServiceFaults.ToException(fault);
            return reply.Value;
        }
    }
}
