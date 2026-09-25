using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Casso Xinvoice OpenAPI. No automatic retry of an issue POST: a missing response is a
/// potentially issued legal invoice, not proof that the request was rejected.
/// </summary>
public sealed class XinvoiceEInvoiceProvider(HttpClient httpClient, IPaymentSecretResolver secrets, bool draftOnly = false) : IEInvoiceProvider
{
    private const string DraftPrefix = "DRAFT:";
    private const string Api = "https://openapi.casso.vn/xinvoice/v1/";
    private const string TokenUrl = "https://openapi.casso.vn/oauth/token";
    private const string ManualReview = "Không rõ Xinvoice đã nhận yêu cầu. Đối soát trên Xinvoice theo mã đơn trước khi xử lý tiếp; không phát hành lại tự động.";

    public async Task<EInvoiceProviderResult> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        if (!string.IsNullOrWhiteSpace(request.ProviderTrackingCode))
            return await GetStatusAsync(request, snapshot, settings, cancellationToken);
        // A previous POST may have succeeded before the POS crashed or timed out. Xinvoice's
        // published API has no idempotency key or unique-reference lookup contract.
        if (request.State != EInvoiceState.Queued)
            return new(EInvoiceState.Unknown, SafeMessage: ManualReview);
        // Debug builds use draftOnly. Never grant the issue scope to a draft-only app.
        var payload = BuildIssuePayload(request, snapshot, settings);
        using var response = await SendAsync(HttpMethod.Post, draftOnly ? "invoices/draft" : "invoices/issue", settings.Invoice, payload, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        var invoice = json.RootElement.GetProperty("data");
        var id = invoice.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
        if (!Guid.TryParse(id, out _))
            return new(EInvoiceState.Unknown, SafeMessage: ManualReview);
        // The draft POST may only return an ID/status, not metadata. Save the ID so
        // subsequent checks cannot POST again, but never create an issued record here.
        if (draftOnly) return new(EInvoiceState.Submitting, DraftPrefix + id);
        return ParseInvoice(request, snapshot, settings, invoice, id!);
    }

    public async Task<EInvoiceProviderResult> GetStatusAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        var isDraft = request.ProviderTrackingCode?.StartsWith(DraftPrefix, StringComparison.Ordinal) == true;
        var trackedId = isDraft ? request.ProviderTrackingCode![DraftPrefix.Length..] : request.ProviderTrackingCode;
        if (!Guid.TryParse(trackedId, out var id))
            return new(EInvoiceState.Unknown, SafeMessage: ManualReview);
        using var response = await SendAsync(HttpMethod.Get, "invoices/" + id.ToString("D"), settings.Invoice, null, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return ParseInvoice(request, snapshot, settings, json.RootElement.GetProperty("data"), id.ToString("D"), isDraft || draftOnly);
    }

    internal static object BuildIssuePayload(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings)
    {
        // Do not guess tax treatment, discount allocation or fees. Those need an accountant-
        // approved mapping to Xinvoice's per-line tax/discount model before enabling them.
        if (snapshot.Items.Count is < 1 or > 500 || snapshot.Tax != 0m || snapshot.VatRate != 0m
            || snapshot.DiscountTotal != 0m || snapshot.Adjustments.Count != 0 || snapshot.ServiceCharges.Count != 0
            || snapshot.Items.Any(x => x.Quantity <= 0 || x.UnitPrice < 0m || string.IsNullOrWhiteSpace(x.Name))
            || snapshot.Total != snapshot.Items.Sum(x => x.LineTotal)
            || snapshot.Total != snapshot.Payments.Sum(x => x.Amount))
            throw new InvalidOperationException("Đơn có thuế, chiết khấu, phí hoặc tổng tiền chưa được kiểm chứng với Xinvoice; không phát hành tự động.");
        return new
        {
            seriesNotation = settings.Invoice.Serial.Trim(),
            buyerInfo = new
            {
                buyerName = NullIfEmpty(request.Buyer.Name),
                taxCode = NullIfEmpty(request.Buyer.TaxCode),
                address = NullIfEmpty(request.Buyer.Address),
                email = NullIfEmpty(request.Buyer.Email),
                phone = NullIfEmpty(request.Buyer.Phone)
            },
            metadata = new { posOrderCode = snapshot.OrderCode, posRequestId = request.Id },
            items = snapshot.Items.Select(x => new
            {
                itemName = x.Name.Trim(),
                unitOfMeasure = "phần",
                quantity = x.Quantity.ToString(CultureInfo.InvariantCulture),
                unitPrice = x.UnitPrice.ToString(CultureInfo.InvariantCulture),
                taxRate = "0%"
            }).ToArray()
        };
    }

    private static string? NullIfEmpty(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static EInvoiceProviderResult ParseInvoice(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, JsonElement invoice, string id, bool draftOnly = false)
    {
        if (!invoice.TryGetProperty("id", out var returnedId) || !string.Equals(returnedId.GetString(), id, StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceState.Unknown, id, SafeMessage: "Xinvoice trả về ID hóa đơn không khớp; cần đối soát.");
        if (!invoice.TryGetProperty("metadata", out var metadata)
            || !metadata.TryGetProperty("posOrderCode", out var orderCode)
            || orderCode.GetString() != snapshot.OrderCode
            || !metadata.TryGetProperty("posRequestId", out var requestId)
            || requestId.GetString() != request.Id)
            return new(EInvoiceState.Unknown, id, SafeMessage: "Hóa đơn Xinvoice không khớp mã đơn/yêu cầu POS; cần đối soát.");
        var state = invoice.GetProperty("status").GetString();
        if (draftOnly)
        {
            // Even if someone issues the draft on the provider portal, POS must never mistake
            // a draft-only development request for a certified issued invoice.
            if (state != "draft")
                return new(EInvoiceState.Unknown, DraftPrefix + id, SafeMessage: "Nháp đổi trạng thái trên Xinvoice; đối soát thủ công, POS không xác nhận phát hành.");
            return new(EInvoiceState.Submitting, DraftPrefix + id);
        }
        if (state == "draft") return new(EInvoiceState.Submitting, DraftPrefix + id);
        if (state == "processing") return new(EInvoiceState.Submitting, id);
        if (state is "failed" or "invalid") return new(EInvoiceState.Failed, id, SafeMessage: "Xinvoice báo hóa đơn không hợp lệ hoặc phát hành thất bại; kiểm tra trên cổng Xinvoice.");
        if (state != "valid") return new(EInvoiceState.Unknown, id, SafeMessage: "Trạng thái Xinvoice chưa nhận diện; cần đối soát.");
        if (!invoice.TryGetProperty("summary", out var summary)
            || !summary.TryGetProperty("totalPayment", out var totalElement)
            || !decimal.TryParse(totalElement.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var total)
            || total != snapshot.Total)
            return new(EInvoiceState.Unknown, id, SafeMessage: "Tổng tiền Xinvoice không khớp chứng từ POS; cần đối soát.");
        var number = invoice.TryGetProperty("invoiceNumber", out var numberElement) ? numberElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(number)) return new(EInvoiceState.Submitting, id);
        var issued = invoice.TryGetProperty("serverIssuedAt", out var at) && DateTimeOffset.TryParse(at.GetString(), out var parsed)
            ? parsed : DateTimeOffset.UtcNow;
        return new(EInvoiceState.Issued, id, new EInvoiceRecord(request.Id, id, number, settings.Invoice.TemplateCode,
            settings.Invoice.Serial, issued, TaxAuthorityStatus: "valid"));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, EInvoiceConfiguration config, object? body, CancellationToken ct)
    {
        var appId = secrets.Resolve(config.ClientIdReference);
        var appSecret = secrets.Resolve(config.SecretReference);
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret))
            throw new InvalidOperationException("Thiếu app_id hoặc app_secret Xinvoice.");
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, TokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["app_id"] = appId, ["app_secret"] = appSecret })
        };
        using var tokenResponse = await httpClient.SendAsync(tokenRequest, ct);
        using var tokenJson = await ReadAsync(tokenResponse, ct);
        var token = tokenJson.RootElement.GetProperty("access_token").GetString();
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Xinvoice không cấp access_token.");
        using var request = new HttpRequestMessage(method, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await httpClient.SendAsync(request, ct);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Xinvoice HTTP " + (int)response.StatusCode + "; cần kiểm tra trên cổng nhà cung cấp.", null, response.StatusCode);
        var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (json.RootElement.TryGetProperty("code", out var code) && code.GetString() != "SUCCEED")
        {
            json.Dispose();
            throw new InvalidOperationException("Xinvoice không xác nhận thành công; cần đối soát yêu cầu.");
        }
        return json;
    }

    public Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Gửi lại HĐĐT qua Xinvoice chưa được xác nhận; dùng cổng Xinvoice.");

    public Task<EInvoiceCorrectionProviderResult> CorrectAsync(EInvoiceCorrectionWork correction, EInvoiceRecord original, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Xinvoice chưa xác nhận API điều chỉnh/thay thế. Xử lý thủ công với nhà cung cấp.");

    public Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(EInvoiceCorrectionWork correction, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Đối soát chứng từ điều chỉnh/thay thế trên cổng Xinvoice.");

    public async Task<EInvoiceProviderHealth> TestConfigurationAsync(ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate();
        using var response = await SendAsync(HttpMethod.Get, "invoices?size=1", settings.Invoice, null, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return new(true, "Đã kết nối Xinvoice. Kiểm tra ký hiệu và hồ sơ doanh nghiệp trên cổng trước khi phát hành.");
    }
}
