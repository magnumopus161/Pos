using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pos.Core;

namespace Pos.Data;

/// <summary>Production-capable SePay eInvoice v1 adapter. Credentials are resolved only from environment references.</summary>
public sealed class SePayEInvoiceProvider(
    HttpClient httpClient,
    IPaymentSecretResolver secrets,
    TimeProvider? timeProvider = null) : IEInvoiceProvider
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string _accessToken = "";
    private DateTimeOffset _tokenExpiresAt;

    public async Task<EInvoiceProviderResult> IssueAsync(
        EInvoiceRequest request,
        ReceiptSnapshot snapshot,
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        ValidateSnapshot(snapshot);
        if (!string.IsNullOrWhiteSpace(request.ProviderTrackingCode))
            return await GetStatusAsync(request, snapshot, settings, cancellationToken);

        var referenceCode = StableReference(request.IdempotencyKey);
        if (request.State == EInvoiceState.Unknown)
        {
            var recovered = await FindExistingAsync(request, snapshot, settings, referenceCode, cancellationToken);
            if (recovered is not null) return recovered;
        }
        var payload = BuildPayload(referenceCode, request.Buyer, snapshot, settings);
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Post, "/v1/invoices/create", payload, cancellationToken);
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var data = RequiredObject(document.RootElement, "data");
        var trackingCode = RequiredString(data, "tracking_code");

        // Persist the tracking code before any poll. A crash/timeout can then reconcile this exact request
        // instead of creating another legal invoice with a new provider request.
        return new(EInvoiceState.Submitting, trackingCode);
    }

    public Task<EInvoiceProviderResult> GetStatusAsync(
        EInvoiceRequest request,
        ReceiptSnapshot snapshot,
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        if (string.IsNullOrWhiteSpace(request.ProviderTrackingCode))
            return Task.FromResult(new EInvoiceProviderResult(EInvoiceState.Unknown, SafeMessage: "Yêu cầu chưa có SePay tracking code; phải tra cứu theo reference trước khi phát hành lại."));
        return CheckAsync(request, snapshot, settings, request.ProviderTrackingCode.Trim(), cancellationToken);
    }

    public async Task<EInvoiceCorrectionProviderResult> CorrectAsync(
        EInvoiceCorrectionWork correction,
        EInvoiceRecord original,
        ReceiptSnapshot snapshot,
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        if (correction.Kind is null) throw new InvalidOperationException("Phải chọn điều chỉnh hoặc thay thế.");
        if (!string.IsNullOrWhiteSpace(correction.ProviderTrackingCode))
            return await GetCorrectionStatusAsync(correction, settings, cancellationToken);

        var correctionReference = StableReference("correction:" + correction.Id);
        if (correction.State == EInvoiceCorrectionState.Unknown)
        {
            using var existingResponse = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get,
                "/v1/invoices/" + Uri.EscapeDataString(correctionReference), null, cancellationToken);
            if (existingResponse.StatusCode != HttpStatusCode.NotFound)
            {
                using var existingDocument = await ReadSuccessAsync(existingResponse, cancellationToken);
                var existing = RequiredObject(existingDocument.RootElement, "data");
                if (String(existing, "status").Equals("issued", StringComparison.OrdinalIgnoreCase))
                    return new(EInvoiceCorrectionState.Completed, ProviderReference: correctionReference, InvoiceNumber: RequiredString(existing, "invoice_number"));
                return new(EInvoiceCorrectionState.Unknown, ProviderReference: correctionReference, SafeMessage: "SePay đã có cùng reference_code nhưng chứng từ sai sót chưa issued.");
            }
        }

        var operation = correction.Kind == EInvoiceCorrectionKind.Adjustment ? "adjust" : "replace";
        object payload;
        if (correction.Kind == EInvoiceCorrectionKind.Adjustment)
        {
            var taxPart = snapshot.Total == 0m ? 0m : Math.Round(correction.Amount * snapshot.Tax / snapshot.Total, 0, MidpointRounding.AwayFromZero);
            var beforeTax = correction.Amount - taxPart;
            payload = new
            {
                provider_account_id = settings.Invoice.ProviderAccountId.Trim(),
                original_invoice_reference_code = original.ProviderReference,
                reference_code = correctionReference,
                issued_date = _time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                adjustment_type = "decrease",
                notes = Safe(correction.Reason, 500),
                is_draft = false,
                items = new[]
                {
                    new
                    {
                        line_number = 1,
                        line_type = 1,
                        item_code = "FINANCIAL_CORRECTION",
                        item_name = "Điều chỉnh giảm theo giao dịch " + correction.FinancialCorrectionId,
                        unit = "lần",
                        quantity = 1,
                        unit_price = -beforeTax,
                        before_discount_and_tax_amount = -beforeTax,
                        tax_rate = Vat.ToPercentage(snapshot.VatRate),
                        tax_amount = -taxPart
                    }
                },
                total_amount = -correction.Amount
            };
        }
        else
        {
            var node = JsonSerializer.SerializeToNode(BuildPayload(
                correctionReference, correction.Buyer, snapshot, settings))!.AsObject();
            node["original_invoice_reference_code"] = original.ProviderReference;
            node["notes"] = Safe(correction.Reason, 500);
            node["total_amount"] = snapshot.Total - correction.Amount;
            var items = node["items"]!.AsArray();
            items.Add(JsonSerializer.SerializeToNode(new
            {
                line_number = items.Count + 1,
                line_type = 3,
                item_name = "Giảm do void/hoàn tiền " + correction.FinancialCorrectionId,
                before_discount_and_tax_amount = correction.Amount
            }));
            payload = node;
        }
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Post, "/v1/invoices/" + operation, payload, cancellationToken);
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var tracking = RequiredString(RequiredObject(document.RootElement, "data"), "tracking_code");
        return new(EInvoiceCorrectionState.Submitting, tracking);
    }

    public async Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(
        EInvoiceCorrectionWork correction,
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        settings.Invoice.Validate(requireHealthy: true);
        if (correction.Kind is null || string.IsNullOrWhiteSpace(correction.ProviderTrackingCode))
            return new(EInvoiceCorrectionState.Unknown, SafeMessage: "Yêu cầu sai sót chưa có tracking code.");
        var operation = correction.Kind == EInvoiceCorrectionKind.Adjustment ? "adjust" : "replace";
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get,
            $"/v1/invoices/{operation}/check/{Uri.EscapeDataString(correction.ProviderTrackingCode)}", null, cancellationToken);
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var data = RequiredObject(document.RootElement, "data");
        var status = String(data, "status");
        if (status.Equals("Pending", StringComparison.OrdinalIgnoreCase) || status.Equals("Processing", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceCorrectionState.Submitting, correction.ProviderTrackingCode);
        if (status.Equals("Failed", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceCorrectionState.Failed, correction.ProviderTrackingCode, SafeMessage: Safe(String(data, "message", "error_message")));
        if (!status.Equals("Success", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceCorrectionState.Unknown, correction.ProviderTrackingCode, SafeMessage: "SePay trả trạng thái xử lý sai sót không nhận diện được.");
        var invoice = RequiredObject(data, "invoice");
        return new(EInvoiceCorrectionState.Completed, correction.ProviderTrackingCode,
            FirstNonBlank(String(invoice, "reference_code"), String(data, "reference_code")),
            RequiredString(invoice, "invoice_number"));
    }

    public async Task<EInvoiceDelivery> SendToBuyerAsync(
        EInvoiceRecord record,
        EInvoiceDeliveryChannel channel,
        string destination,
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        var masked = Mask(destination);
        if (channel != EInvoiceDeliveryChannel.Email || string.IsNullOrWhiteSpace(destination))
        {
            var message = channel == EInvoiceDeliveryChannel.Sms ? "SePay eInvoice v1 chưa công bố API gửi SMS." : "Thiếu email nhận HĐĐT.";
            return new(record.RequestId, channel, masked, EInvoiceDeliveryState.Failed, 1, _time.GetUtcNow(), message);
        }
        settings.Invoice.Validate(requireHealthy: true);
        var path = "/v1/email-logs?reference_code=" + Uri.EscapeDataString(record.ProviderReference)
            + "&to_email=" + Uri.EscapeDataString(destination.Trim()) + "&per_page=20";
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get, path, null, cancellationToken);
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var data = RequiredObject(document.RootElement, "data");
        if (!data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            throw new JsonException("SePay thiếu danh sách email logs.");
        var matching = items.EnumerateArray().FirstOrDefault(item =>
            string.Equals(String(item, "reference_code"), record.ProviderReference, StringComparison.OrdinalIgnoreCase)
            && string.Equals(String(item, "to_email"), destination.Trim(), StringComparison.OrdinalIgnoreCase));
        if (matching.ValueKind == JsonValueKind.Undefined)
            return new(record.RequestId, channel, masked, EInvoiceDeliveryState.Pending, 1, _time.GetUtcNow(), "SePay chưa ghi nhận lần gửi email.");
        var status = String(matching, "status");
        return status.Equals("sent", StringComparison.OrdinalIgnoreCase)
            ? new(record.RequestId, channel, masked, EInvoiceDeliveryState.Delivered, 1, _time.GetUtcNow())
            : status is "pending" or "sending" or "retrying"
                ? new(record.RequestId, channel, masked, EInvoiceDeliveryState.Pending, 1, _time.GetUtcNow())
                : new(record.RequestId, channel, masked, EInvoiceDeliveryState.Failed, 1, _time.GetUtcNow(), "SePay báo gửi email thất bại.");
    }

    public async Task<EInvoiceProviderHealth> TestConfigurationAsync(
        ReceiptInvoiceSettings settings,
        CancellationToken cancellationToken = default)
    {
        try
        {
            settings.Invoice.Validate();
            var path = "/v1/provider-accounts/" + Uri.EscapeDataString(settings.Invoice.ProviderAccountId.Trim());
            using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get, path, null, cancellationToken);
            using var document = await ReadSuccessAsync(response, cancellationToken);
            var data = RequiredObject(document.RootElement, "data");
            if (!string.Equals(String(data, "id"), settings.Invoice.ProviderAccountId.Trim(), StringComparison.OrdinalIgnoreCase))
                return new(false, "SePay trả provider account không khớp cấu hình.", settings.Invoice.ProviderAccountId);
            if (data.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.False)
                return new(false, "Tài khoản HĐĐT SePay đang ngừng hoạt động.", settings.Invoice.ProviderAccountId);

            if (string.IsNullOrWhiteSpace(String(data, "tax_authority_approved_date")))
                return new(false, "Provider account chưa có ngày được cơ quan thuế chấp thuận.", settings.Invoice.ProviderAccountId);

            var matchingTemplate = data.TryGetProperty("templates", out var templates)
                && templates.ValueKind == JsonValueKind.Array
                && templates.EnumerateArray().Any(template =>
                    string.Equals(String(template, "template_code"), settings.Invoice.TemplateCode.Trim(), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(String(template, "invoice_series"), settings.Invoice.Serial.Trim(), StringComparison.OrdinalIgnoreCase));
            return matchingTemplate
                ? new(true, "Kết nối SePay thành công; provider account, mẫu số và ký hiệu đang hoạt động.", settings.Invoice.ProviderAccountId)
                : new(false, "Kết nối được SePay nhưng mẫu số/ký hiệu không thuộc provider account đã chọn.", settings.Invoice.ProviderAccountId);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            return new(false, Safe(ex.Message), settings.Invoice.ProviderAccountId);
        }
    }

    private async Task<EInvoiceProviderResult?> FindExistingAsync(
        EInvoiceRequest request,
        ReceiptSnapshot snapshot,
        ReceiptInvoiceSettings settings,
        string referenceCode,
        CancellationToken cancellationToken)
    {
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get,
            "/v1/invoices/" + Uri.EscapeDataString(referenceCode), null, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var detail = RequiredObject(document.RootElement, "data");
        if (!detail.TryGetProperty("total_amount", out var totalValue) || !totalValue.TryGetDecimal(out var providerTotal) || providerTotal != snapshot.Total)
            throw new InvalidOperationException("Tổng tiền HĐĐT SePay không khớp đơn đã thanh toán.");
        var status = String(detail, "status");
        if (!status.Equals("issued", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceState.Unknown, SafeMessage: "SePay đã có cùng reference_code nhưng hóa đơn chưa ở trạng thái issued.");
        var invoiceNumber = RequiredString(detail, "invoice_number");
        var pdfUrl = SafeUrl(String(detail, "pdf_url"));
        var xmlUrl = SafeUrl(String(detail, "xml_url"));
        var record = new EInvoiceRecord(request.Id, referenceCode, invoiceNumber,
            FirstNonBlank(String(detail, "template_code"), settings.Invoice.TemplateCode),
            FirstNonBlank(String(detail, "invoice_series"), settings.Invoice.Serial),
            ParseDate(String(detail, "issued_date", "invoice_date")) ?? _time.GetUtcNow(),
            pdfUrl, pdfUrl, FirstNonBlank(String(detail, "tax_authority_status"), "Issued"), pdfUrl, xmlUrl);
        return new(EInvoiceState.Issued, Record: record);
    }

    private async Task<EInvoiceProviderResult> CheckAsync(
        EInvoiceRequest request,
        ReceiptSnapshot snapshot,
        ReceiptInvoiceSettings settings,
        string trackingCode,
        CancellationToken cancellationToken)
    {
        using var response = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get,
            "/v1/invoices/create/check/" + Uri.EscapeDataString(trackingCode), null, cancellationToken);
        using var document = await ReadSuccessAsync(response, cancellationToken);
        var data = RequiredObject(document.RootElement, "data");
        var status = String(data, "status");
        if (status.Equals("Pending", StringComparison.OrdinalIgnoreCase)
            || status.Equals("Processing", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceState.Submitting, trackingCode);
        if (status.Equals("Failed", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceState.Failed, trackingCode, SafeMessage: Safe(String(data, "message", "error_message")));
        if (!status.Equals("Success", StringComparison.OrdinalIgnoreCase))
            return new(EInvoiceState.Unknown, trackingCode, SafeMessage: "SePay trả trạng thái HĐĐT không nhận diện được.");

        var invoice = RequiredObject(data, "invoice");
        var providerReference = FirstNonBlank(String(invoice, "reference_code"), String(data, "reference_code"));
        var invoiceNumber = RequiredString(invoice, "invoice_number");
        if (string.IsNullOrWhiteSpace(providerReference)) providerReference = StableReference(request.IdempotencyKey);
        if (!string.Equals(providerReference, StableReference(request.IdempotencyKey), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SePay trả reference_code không khớp yêu cầu idempotent.");
        using (var detailResponse = await SendAuthorizedAsync(settings.Invoice, HttpMethod.Get,
                   "/v1/invoices/" + Uri.EscapeDataString(providerReference), null, cancellationToken))
        using (var detailDocument = await ReadSuccessAsync(detailResponse, cancellationToken))
        {
            var detail = RequiredObject(detailDocument.RootElement, "data");
            if (!detail.TryGetProperty("total_amount", out var totalValue) || !totalValue.TryGetDecimal(out var providerTotal) || providerTotal != snapshot.Total)
                throw new InvalidOperationException("Tổng tiền HĐĐT SePay không khớp đơn đã thanh toán.");
        }
        var pdfUrl = SafeUrl(String(invoice, "pdf_url"));
        var xmlUrl = SafeUrl(String(invoice, "xml_url"));
        var issuedAt = ParseDate(String(invoice, "issued_date", "invoice_date")) ?? _time.GetUtcNow();
        var record = new EInvoiceRecord(
            request.Id,
            providerReference,
            invoiceNumber,
            FirstNonBlank(String(invoice, "template_code"), settings.Invoice.TemplateCode),
            FirstNonBlank(String(invoice, "invoice_series"), settings.Invoice.Serial),
            issuedAt,
            pdfUrl,
            pdfUrl,
            FirstNonBlank(String(invoice, "tax_authority_status"), "Issued"),
            pdfUrl,
            xmlUrl);
        return new(EInvoiceState.Issued, trackingCode, record);
    }

    private object BuildPayload(string referenceCode, BuyerInfo buyer, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings)
    {
        var now = _time.GetLocalNow();
        var taxRate = Vat.ToPercentage(snapshot.VatRate);
        var items = new List<object>();
        var line = 1;
        foreach (var item in snapshot.Items)
        {
            var optionText = item.Options.Count == 0 ? "" : " (" + string.Join(", ", item.Options.Select(option => option.ValueLabel)) + ")";
            items.Add(new
            {
                line_number = line++,
                line_type = 1,
                item_code = Safe(item.ProductId, 50),
                item_name = Safe(item.Name + optionText, 500),
                unit = "món",
                quantity = item.Quantity,
                unit_price = item.UnitPrice,
                tax_rate = taxRate
            });
        }
        if (snapshot.DiscountTotal > 0m)
        {
            items.Add(new
            {
                line_number = line++,
                line_type = 3,
                item_name = "Chiết khấu thương mại",
                tax_rate = taxRate,
                before_discount_and_tax_amount = snapshot.DiscountTotal
            });
        }
        foreach (var charge in snapshot.ServiceCharges.Where(charge => charge.Amount > 0m))
        {
            items.Add(new
            {
                line_number = line++,
                line_type = 1,
                item_code = Safe(charge.RuleCode, 50),
                item_name = Safe("Phụ thu " + charge.RuleName, 500),
                unit = "lần",
                quantity = 1,
                unit_price = charge.Amount,
                tax_rate = charge.VatTreatment == ServiceChargeVatTreatment.Taxable ? taxRate : 0m
            });
        }

        return new
        {
            template_code = settings.Invoice.TemplateCode.Trim(),
            invoice_series = settings.Invoice.Serial.Trim(),
            issued_date = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            currency = "VND",
            provider_account_id = settings.Invoice.ProviderAccountId.Trim(),
            reference_code = referenceCode,
            payment_method = PaymentMethod(snapshot.Payments),
            is_draft = false,
            buyer = new
            {
                type = string.IsNullOrWhiteSpace(buyer.TaxCode) ? "personal" : "company",
                name = string.IsNullOrWhiteSpace(buyer.Name) ? "Khách lẻ" : buyer.Name.Trim(),
                tax_code = buyer.TaxCode.Trim(),
                address = buyer.Address.Trim(),
                email = buyer.Email.Trim(),
                phone = buyer.Phone.Trim()
            },
            items
        };
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        EInvoiceConfiguration configuration,
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var token = await TokenAsync(configuration, attempt > 0, cancellationToken);
            using var request = new HttpRequestMessage(method, configuration.ApiBaseUrl.TrimEnd('/') + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode != HttpStatusCode.Unauthorized || attempt > 0) return response;
            response.Dispose();
            _accessToken = "";
        }
        throw new HttpRequestException("SePay từ chối xác thực.");
    }

    private async Task<string> TokenAsync(EInvoiceConfiguration configuration, bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!forceRefresh && !string.IsNullOrWhiteSpace(_accessToken) && _tokenExpiresAt > _time.GetUtcNow().AddMinutes(1))
            return _accessToken;
        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && !string.IsNullOrWhiteSpace(_accessToken) && _tokenExpiresAt > _time.GetUtcNow().AddMinutes(1))
                return _accessToken;
            var clientId = secrets.Resolve(configuration.ClientIdReference);
            var clientSecret = secrets.Resolve(configuration.SecretReference);
            using var request = new HttpRequestMessage(HttpMethod.Post, configuration.ApiBaseUrl.TrimEnd('/') + "/v1/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":" + clientSecret)));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var response = await httpClient.SendAsync(request, timeout.Token);
            using var document = await ReadSuccessAsync(response, timeout.Token);
            var data = RequiredObject(document.RootElement, "data");
            _accessToken = RequiredString(data, "access_token");
            var expires = data.TryGetProperty("expires_in", out var expiresValue) && expiresValue.TryGetInt32(out var seconds) ? seconds : 3600;
            _tokenExpiresAt = _time.GetUtcNow().AddSeconds(Math.Max(60, expires));
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static async Task<JsonDocument> ReadSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        JsonDocument document;
        try { document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken); }
        catch (JsonException) { throw new HttpRequestException($"SePay trả dữ liệu không hợp lệ (HTTP {(int)response.StatusCode})."); }
        if (!response.IsSuccessStatusCode)
        {
            var message = Safe(String(document.RootElement, "message", "error"));
            document.Dispose();
            throw new HttpRequestException(string.IsNullOrWhiteSpace(message) ? $"SePay API lỗi HTTP {(int)response.StatusCode}." : message, null, response.StatusCode);
        }
        if (document.RootElement.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
        {
            var message = Safe(String(document.RootElement, "message", "error"));
            document.Dispose();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(message) ? "SePay từ chối yêu cầu HĐĐT." : message);
        }
        return document;
    }

    private static void ValidateSnapshot(ReceiptSnapshot snapshot)
    {
        if (snapshot.Items.Count == 0) throw new InvalidOperationException("HĐĐT phải có ít nhất một dòng hàng hóa/dịch vụ.");
        if (snapshot.Total <= 0m || snapshot.Payments.Sum(payment => payment.Amount) != snapshot.Total)
            throw new InvalidOperationException("Tổng HĐĐT và thanh toán không khớp.");
        var taxRate = Vat.ToPercentage(snapshot.VatRate);
        if (taxRate is not (0m or 5m or 8m or 10m))
            throw new InvalidOperationException("SePay chỉ chấp nhận VAT 0%, 5%, 8% hoặc 10% cho cấu hình POS hiện tại.");
    }

    private static string PaymentMethod(IReadOnlyList<ReceiptPaymentLine> payments)
    {
        var cash = payments.Any(payment => payment.Label.Contains("mặt", StringComparison.OrdinalIgnoreCase));
        var nonCash = payments.Any(payment => !payment.Label.Contains("mặt", StringComparison.OrdinalIgnoreCase));
        return cash && nonCash ? "TM/CK" : cash ? "TM" : "CK";
    }

    private static string StableReference(string idempotencyKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey));
        return new Guid(hash.AsSpan(0, 16)).ToString();
    }

    private static JsonElement RequiredObject(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Object
            ? property
            : throw new JsonException($"SePay thiếu object {name}.");

    private static string RequiredString(JsonElement value, string name)
    {
        var result = String(value, name);
        return string.IsNullOrWhiteSpace(result) ? throw new JsonException($"SePay thiếu trường {name}.") : result;
    }

    private static string String(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) return "";
        foreach (var name in names)
            if (value.TryGetProperty(name, out var property) && property.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
                return property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : property.ToString();
        return "";
    }

    private static DateTimeOffset? ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed) ? parsed : null;

    private static string SafeUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.ToString() : "";

    private static string FirstNonBlank(string first, string second) => string.IsNullOrWhiteSpace(first) ? second.Trim() : first.Trim();
    private static string Safe(string value, int maximum = 200) => string.IsNullOrWhiteSpace(value) ? "" : value.Trim().Length <= maximum ? value.Trim() : value.Trim()[..maximum];

    private static string Mask(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Contains('@'))
        {
            var parts = trimmed.Split('@', 2);
            return (parts[0].Length <= 2 ? "**" : parts[0][..2] + "***") + "@" + parts[1];
        }
        return trimmed.Length <= 4 ? "****" : "***" + trimmed[^4..];
    }
}
