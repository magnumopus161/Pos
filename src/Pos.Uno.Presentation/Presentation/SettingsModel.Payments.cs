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
    public async ValueTask SavePaymentsAsync(CancellationToken ct = default)
    {
        await PaymentMessage.UpdateAsync(_ => string.Empty, ct);
        await PayOsApiKeyError.UpdateAsync(_ => string.Empty, ct);
        await PayOsChecksumKeyError.UpdateAsync(_ => string.Empty, ct);
        await PaymentAdminPasswordError.UpdateAsync(_ => string.Empty, ct);

        var cash = await CashEnabled;
        var qr = await QrEnabled;
        var card = await CardEnabled;
        var split = cash && qr && await SplitEnabled;
        await SplitEnabled.SetAsync(split, ct);

        var apiKey = await PayOsApiKeyInput ?? string.Empty;
        var checksumKey = await PayOsChecksumKeyInput ?? string.Empty;
        var adminPass = await PaymentAdminPasswordInput ?? string.Empty;
        var configured = await PayOsCredentialsConfigured;

        var entersAnySecret = !string.IsNullOrWhiteSpace(apiKey) || !string.IsNullOrWhiteSpace(checksumKey);
        var hasError = false;
        if ((qr && !configured && string.IsNullOrWhiteSpace(apiKey)) || (entersAnySecret && string.IsNullOrWhiteSpace(apiKey)))
        {
            await PayOsApiKeyError.UpdateAsync(_ => "Nhập API Key PayOS.", ct);
            hasError = true;
        }
        if ((qr && !configured && string.IsNullOrWhiteSpace(checksumKey)) || (entersAnySecret && string.IsNullOrWhiteSpace(checksumKey)))
        {
            await PayOsChecksumKeyError.UpdateAsync(_ => "Nhập Checksum Key PayOS.", ct);
            hasError = true;
        }
        if (string.IsNullOrWhiteSpace(adminPass))
        {
            await PaymentAdminPasswordError.UpdateAsync(_ => "Nhập mật khẩu quản trị viên để xác nhận.", ct);
            hasError = true;
        }
        if (hasError)
        {
            await PaymentError.SetAsync(true, ct);
            return;
        }

        try
        {
            if (!Enum.TryParse<EdcMode>(await EdcModeInput, out var edcMode))
                throw new InvalidOperationException("Chế độ EDC không hợp lệ.");

            await _paymentConfig.SaveAsync(new PaymentSettings(
                CashEnabled: cash,
                QrEnabled: qr,
                CardEnabled: card,
                SplitCashQrEnabled: split,
                CardMode: edcMode,
                QrProvider: QrProvider,
                AutoOpenCashDrawer: CashDrawerFeature.Enabled && await AutoOpenCashDrawer,
                ProviderApiBaseUrl: (await ProviderApiBaseUrl ?? string.Empty).Trim(),
                ProviderBankAccountId: (await ProviderBankAccountId ?? string.Empty).Trim(),
                ProviderBankCode: string.Empty,
                ProviderWebhookSecretReference: string.Empty),
                apiKey,
                checksumKey,
                adminPass,
                ct).ConfigureAwait(false);

            await PayOsCredentialsConfigured.SetAsync(await _paymentConfig.PayOsCredentialsConfiguredAsync(ct).ConfigureAwait(false), ct);
            await PaymentError.SetAsync(false, ct);
            await PaymentMessage.UpdateAsync(_ => "Đã lưu cấu hình thanh toán.", ct);
        }
        catch (UnauthorizedAccessException ex) when (ex.Message.Contains("Mật khẩu", StringComparison.OrdinalIgnoreCase))
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentAdminPasswordError.UpdateAsync(_ => ex.Message, ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await PayOsApiKeyInput.UpdateAsync(_ => string.Empty, ct);
            await PayOsChecksumKeyInput.UpdateAsync(_ => string.Empty, ct);
            await PaymentAdminPasswordInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask DeletePayOsCredentialsAsync(CancellationToken ct = default)
    {
        await PaymentMessage.UpdateAsync(_ => string.Empty, ct);
        await PaymentAdminPasswordError.UpdateAsync(_ => string.Empty, ct);
        var adminPass = await PaymentAdminPasswordInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(adminPass))
        {
            await PaymentAdminPasswordError.UpdateAsync(_ => "Nhập mật khẩu quản trị viên trước khi xóa credential.", ct);
            return;
        }
        try
        {
            await _paymentConfig.DeletePayOsCredentialsAsync(adminPass, ct).ConfigureAwait(false);
            await PayOsCredentialsConfigured.SetAsync(false, ct);
            await QrEnabled.SetAsync(false, ct);
            await SplitEnabled.SetAsync(false, ct);
            await PaymentError.SetAsync(false, ct);
            await PaymentMessage.UpdateAsync(_ => "Đã xóa thông tin kết nối PayOS khỏi máy này.", ct);
        }
        catch (UnauthorizedAccessException ex) when (ex.Message.Contains("Mật khẩu", StringComparison.OrdinalIgnoreCase))
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentAdminPasswordError.UpdateAsync(_ => ex.Message, ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await PaymentAdminPasswordInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask TestDrawerAsync(CancellationToken ct = default)
    {
        if (_auth.User is null || _auth.WorkSession is null) return;
        try
        {
            var result = await _cashDrawer.OpenAsync(string.Empty, _auth.User.Id, _auth.WorkSession.Id, CashDrawerReason.Test, ct).ConfigureAwait(false);
            await PaymentError.SetAsync(!result.Success, ct);
            await PaymentMessage.UpdateAsync(_ => result.Success ? "Két đã nhận lệnh mở thử." : $"Không mở được két: {result.Message}", ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask RefreshDetectedPrintersAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            _suggestedPrinterQueue = null;
            await HasSuggestedPrinter.SetAsync(false, ct);
            await DetectedPrintersSummary.UpdateAsync(_ => "Android hỗ trợ máy in USB (UsbCom), máy in mạng LAN / Wi-Fi (Tcp9100) hoặc xem trước file.", ct);
            return;
        }

        var queues = await Task.Run(Pos.Data.WindowsRawReceiptPrinter.ListInstalledQueues, ct).ConfigureAwait(false);
        var suggested = Pos.Data.WindowsRawReceiptPrinter.FindSuggestedReceiptQueue();
        _suggestedPrinterQueue = suggested;
        await HasSuggestedPrinter.SetAsync(!string.IsNullOrWhiteSpace(suggested), ct);
        await SuggestedPrinterButtonText.UpdateAsync(_ => string.IsNullOrWhiteSpace(suggested)
            ? string.Empty
            : $"Chọn nhanh: {suggested} (USB · 80 mm)", ct);
        await DetectedPrintersSummary.UpdateAsync(_ => queues.Count > 0
            ? $"Hàng đợi tìm thấy trên Windows: {string.Join(", ", queues)}"
            : "Chưa thấy máy in nào trên Windows. Hãy cắm cáp USB, bật nguồn máy in rồi bấm Tìm lại.", ct);
    }

    public async ValueTask ApplySuggestedPrinterAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_suggestedPrinterQueue))
        {
            await RefreshDetectedPrintersAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(_suggestedPrinterQueue))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Chưa tìm thấy máy in USB nào ngoài máy in PDF/XPS. Hãy kiểm tra cáp USB và driver máy in.", ct);
            return;
        }

        await ReceiptAdapter.UpdateAsync(_ => nameof(PrinterAdapterType.WindowsRaw), ct);
        await ReceiptDeviceName.UpdateAsync(_ => _suggestedPrinterQueue, ct);
        await PaperWidth.UpdateAsync(_ => "80", ct);
        await AutoPrint.SetAsync(true, ct);
        await ReceiptError.SetAsync(false, ct);
        await ReceiptMessage.UpdateAsync(_ => $"Đã điền sẵn '{_suggestedPrinterQueue}' (khổ 80 mm). Bấm 'Lưu máy in' rồi 'In thử bill' để kiểm tra giấy.", ct);
    }

    // Receipt, Label & E-Invoice
    public async ValueTask SaveReceiptInvoiceSettingsAsync(CancellationToken ct = default)
    {
        var seller = (await SellerName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(seller))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Tên cửa hàng là bắt buộc trên hóa đơn.", ct);
            return;
        }
        try
        {
            var receiptSettings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var labelSettings = await BuildLabelPrinterSettingsAsync().ConfigureAwait(false);
            await _settings.SetReceiptInvoiceSettingsAsync(receiptSettings).ConfigureAwait(false);
            await _settings.SetLabelPrinterSettingsAsync(labelSettings).ConfigureAwait(false);
            await LabelMessage.UpdateAsync(_ => "Đã lưu cấu hình in tem ly.", ct);
            await ReceiptError.SetAsync(false, ct);
            await ReceiptMessage.UpdateAsync(_ => "Đã lưu cấu hình máy in & HĐĐT.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask TestPrintAsync(CancellationToken ct = default)
    {
        await ReceiptMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var settings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var snapshot = new ReceiptSnapshot(
                "TEST-PRINT",
                DateTimeOffset.Now,
                settings.Seller,
                "Test",
                string.Empty,
                [],
                0m,
                0m,
                0m,
                0m,
                [],
                0m,
                [new ReceiptPaymentLine("In thử", 0m)],
                settings.Footer,
                settings.Printer.PaperWidth,
                Note: settings.Printer.AdapterType == PrinterAdapterType.FilePreview
                    ? "Bản in thử cấu hình máy in file-preview."
                    : $"Bản in thử máy in ({settings.Printer.DeviceName}).");
            var job = new PrintJob("print-test-" + Guid.NewGuid().ToString("N"), snapshot.OrderCode, "test:" + Guid.NewGuid().ToString("N"), PrintJobReason.Test, PrintJobState.Queued, 1, DateTimeOffset.Now, DateTimeOffset.Now);
            var result = await _printer.SendAsync(job, snapshot, settings.Printer, ct).ConfigureAwait(false);
            await ReceiptError.SetAsync(result.State != PrintJobState.Printed, ct);
            await ReceiptMessage.UpdateAsync(_ => result.State == PrintJobState.Printed
                ? (settings.Printer.AdapterType == PrinterAdapterType.FilePreview ? "Đã tạo bản in thử file preview." : "Đã gửi bản in thử đến máy in.")
                : $"In thử chưa thành công: {result.SafeMessage}", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => $"Không in thử được: {ex.Message}", ct);
        }
    }

    public async ValueTask SaveEInvoiceCredentialsAsync(CancellationToken ct = default)
    {
        var clientId = await InvoiceClientIdInput ?? string.Empty;
        var clientSecret = await InvoiceClientSecretInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Nhập đầy đủ Client ID và Client secret để lưu kết nối.", ct);
            return;
        }
        try
        {
            await _credentials.SaveAsync(EInvoiceClientIdReference, clientId.Trim(), ct).ConfigureAwait(false);
            await _credentials.SaveAsync(EInvoiceSecretReference, clientSecret, ct).ConfigureAwait(false);
            _invoiceClientIdReference = EInvoiceClientIdReference;
            _invoiceSecretReference = EInvoiceSecretReference;
            _invoiceVerifiedFingerprint = string.Empty;
            await InvoiceCredentialsConfigured.SetAsync(true, ct);
            await SandboxHealthy.SetAsync(false, ct);
            try { await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false); }
            catch (InvalidOperationException) { }
            await ReceiptError.SetAsync(false, ct);
            await ReceiptMessage.UpdateAsync(_ => "Đã lưu kết nối Xinvoice. Hãy kiểm tra trước khi phát hành.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
            await InvoiceCredentialsConfigured.SetAsync(AreEInvoiceCredentialsConfigured(), ct);
        }
        finally
        {
            await InvoiceClientIdInput.UpdateAsync(_ => string.Empty, ct);
            await InvoiceClientSecretInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask DeleteEInvoiceCredentialsAsync(CancellationToken ct = default)
    {
        try
        {
            await _credentials.DeleteAsync(EInvoiceClientIdReference, ct).ConfigureAwait(false);
            await _credentials.DeleteAsync(EInvoiceSecretReference, ct).ConfigureAwait(false);
            _invoiceClientIdReference = EInvoiceClientIdReference;
            _invoiceSecretReference = EInvoiceSecretReference;
            var stillConfigured = AreEInvoiceCredentialsConfigured();
            _invoiceVerifiedFingerprint = string.Empty;
            await InvoiceCredentialsConfigured.SetAsync(stillConfigured, ct);
            await SandboxHealthy.SetAsync(false, ct);
            try { await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false); }
            catch (InvalidOperationException) { }
            await ReceiptError.SetAsync(stillConfigured, ct);
            await ReceiptMessage.UpdateAsync(_ => stillConfigured
                ? "Đã xóa credential trong POS, nhưng máy vẫn còn credential cùng tên từ môi trường triển khai."
                : "Đã xóa credential Xinvoice khỏi máy POS.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask TestEInvoiceAsync(CancellationToken ct = default)
    {
        await ReceiptMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var settings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var result = await _einvoiceProvider.TestConfigurationAsync(settings, ct).ConfigureAwait(false);
            await SandboxHealthy.SetAsync(result.Healthy, ct);
            _invoiceVerifiedFingerprint = result.Healthy ? settings.Invoice.ConfigurationFingerprint() : string.Empty;
            await ReceiptError.SetAsync(!result.Healthy, ct);
            await ReceiptMessage.UpdateAsync(_ => result.SafeMessage, ct);
            if (result.Healthy)
                await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await SandboxHealthy.SetAsync(false, ct);
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private bool AreEInvoiceCredentialsConfigured()
    {
        var cRef = string.IsNullOrWhiteSpace(_invoiceClientIdReference) ? EInvoiceClientIdReference : _invoiceClientIdReference;
        var sRef = string.IsNullOrWhiteSpace(_invoiceSecretReference) ? EInvoiceSecretReference : _invoiceSecretReference;
        try { return _credentials.IsConfigured(cRef) && _credentials.IsConfigured(sRef); }
        catch { return false; }
    }

    private async Task<ReceiptInvoiceSettings> BuildReceiptInvoiceSettingsAsync()
    {
        var paperWidth = (await PaperWidth ?? string.Empty).Trim() == "58" ? Receipt.Width58 : Receipt.Width80;
        var mode = Enum.TryParse<EInvoiceMode>(await InvoiceMode, out var parsedMode) ? parsedMode : EInvoiceMode.Disabled;
        if (!Enum.TryParse<PrinterAdapterType>(await ReceiptAdapter, out var adapter)
            || adapter is not (PrinterAdapterType.FilePreview or PrinterAdapterType.Tcp9100 or PrinterAdapterType.WindowsRaw or PrinterAdapterType.UsbCom)
            || !int.TryParse(await ReceiptPort, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535
            || !int.TryParse(await ReceiptTimeout, CultureInfo.InvariantCulture, out var timeout) || timeout is < 1 or > 15)
            throw new InvalidOperationException("Cấu hình máy in hóa đơn không hợp lệ.");

        var devName = (await ReceiptDeviceName ?? string.Empty).Trim();
        var host = (await ReceiptHost ?? string.Empty).Trim();
        if (adapter == PrinterAdapterType.Tcp9100 && (string.IsNullOrWhiteSpace(devName) || Uri.CheckHostName(host) == UriHostNameType.Unknown))
            throw new InvalidOperationException("Tên hoặc địa chỉ máy in hóa đơn không hợp lệ.");
        if (adapter == PrinterAdapterType.WindowsRaw && string.IsNullOrWhiteSpace(devName))
            throw new InvalidOperationException("Nhập tên hàng đợi in Windows (ví dụ POS-80C) cho máy in hóa đơn.");
        if (adapter == PrinterAdapterType.UsbCom && !OperatingSystem.IsAndroid())
            throw new InvalidOperationException("Adapter USB Android chỉ dùng trên thiết bị Android.");

        var provider = await InvoiceProvider ?? "Sandbox";
        var taxCode = (await SellerTaxCode ?? string.Empty).Trim();
        return new ReceiptInvoiceSettings(
            new SellerSnapshot((await SellerName ?? string.Empty).Trim(), (await SellerAddress ?? string.Empty).Trim(), taxCode),
            new ReceiptFooterSettings(),
            new PrinterProfile(adapter, devName, host, port, paperWidth, 1258, 1, true, await AutoPrint, timeout),
            new EInvoiceConfiguration(
                Mode: mode,
                Provider: provider,
                SellerTaxCode: taxCode,
                SecretReference: provider != "Sandbox" ? EInvoiceSecretReference : _invoiceSecretReference.Trim(),
                SigningMode: string.Equals(provider, "Xinvoice", StringComparison.OrdinalIgnoreCase) ? EInvoiceSigningMode.ProviderManaged : EInvoiceSigningMode.NotRequired,
                TemplateCode: (await InvoiceTemplateCode ?? string.Empty).Trim(),
                Serial: (await InvoiceSerial ?? string.Empty).Trim(),
                SandboxHealthy: await SandboxHealthy,
                ApiBaseUrl: (await InvoiceApiBaseUrl ?? string.Empty).Trim(),
                ClientIdReference: provider != "Sandbox" ? EInvoiceClientIdReference : _invoiceClientIdReference.Trim(),
                ProviderAccountId: (await InvoiceProviderAccountId ?? string.Empty).Trim(),
                VerifiedConfigurationFingerprint: _invoiceVerifiedFingerprint));
    }

    private async Task<LabelPrinterSettings> BuildLabelPrinterSettingsAsync()
    {
        var copies = int.TryParse(await LabelCopies, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        if (!Enum.TryParse<LabelPrinterTransport>(await LabelTransport, out var transport)
            || !int.TryParse(await LabelPort, CultureInfo.InvariantCulture, out var port)
            || !int.TryParse(await LabelWidthMm, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(await LabelHeightMm, CultureInfo.InvariantCulture, out var height))
            throw new InvalidOperationException("Cấu hình máy in tem không hợp lệ.");

        return (_labelProfile with
        {
            Enabled = await LabelEnabled,
            DeviceName = (await LabelDeviceName ?? string.Empty).Trim(),
            Copies = copies,
            Transport = transport,
            Host = (await LabelHost ?? string.Empty).Trim(),
            Port = port,
            WidthMm = width,
            HeightMm = height
        }).Validate();
    }

    // Loyalty Policy
}
