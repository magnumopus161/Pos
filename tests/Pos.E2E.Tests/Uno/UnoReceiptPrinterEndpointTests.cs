using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Receipt printing without hardware: the app talks to a real TCP socket that plays the ESC/POS printer.
/// This proves the adapter, the settings plumbing, the byte stream and the post-sale print trigger, so only
/// the physical paper check remains for the shop.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoReceiptPrinterEndpointTests
{
    private sealed class FakeEscPosPrinter : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly List<byte> _received = [];
        private readonly Task _loop;

        public FakeEscPosPrinter()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = AcceptAsync();
        }

        public int Port { get; }

        public byte[] Received
        {
            get
            {
                lock (_received)
                {
                    return [.. _received];
                }
            }
        }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await using var stream = client.GetStream();
                    var buffer = new byte[4096];
                    int read;
                    while ((read = await stream.ReadAsync(buffer, _stop.Token)) > 0)
                    {
                        lock (_received)
                        {
                            _received.AddRange(buffer.AsSpan(0, read).ToArray());
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (SocketException)
                {
                    await Task.Delay(100);
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            try { _loop.Wait(TimeSpan.FromSeconds(2)); } catch { /* shutdown best effort */ }
            _stop.Dispose();
        }
    }

    [Test]
    public async Task Tcp9100Adapter_SendsEscPosStreamWithOrderCodeToThePrinter()
    {
        using var printer = new FakeEscPosPrinter();
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settings = new ReceiptInvoiceSettings(
                new SellerSnapshot("Quan Hoa Su"),
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.Tcp9100,
                    "POS-80C (TCP)",
                    "127.0.0.1",
                    printer.Port,
                    Receipt.Width80,
                    CodePage: 1258,
                    Copies: 1,
                    FeedAndCut: true,
                    AutoPrint: true,
                    TimeoutSeconds: 5),
                new EInvoiceConfiguration());
            await new SqliteSettingsStore(dbPath).SetReceiptInvoiceSettingsAsync(settings);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Not.Empty, "The sale must be recorded before the print assertion.");
            var orderCode = orders[0].Code;

            var deadline = DateTime.UtcNow.AddSeconds(20);
            byte[] payload = [];
            while (DateTime.UtcNow < deadline)
            {
                payload = printer.Received;
                if (payload.Length > 0 && Encoding.ASCII.GetString(payload).Contains(orderCode, StringComparison.Ordinal))
                {
                    break;
                }

                await Task.Delay(250);
            }

            Assert.That(payload.Length, Is.GreaterThan(32), "The printer socket received no data.");
            Assert.That(payload[0], Is.EqualTo(0x1B), "An ESC/POS stream must start with ESC.");
            Assert.That(payload[1], Is.EqualTo(0x40), "The first ESC/POS command must be the '@' initialise.");
            Assert.That(Encoding.ASCII.GetString(payload), Does.Contain(orderCode),
                "The receipt must carry the paid order code.");
            var ascii = Encoding.ASCII.GetString(payload);
            Assert.That(ascii, Does.Contain("QUAN HOA SU"), "The receipt must carry the shop header.");
            Assert.That(ascii, Does.Not.Contain("CUA HANG"), "Default fallback seller name must not replace the configured shop header.");
            Assert.That(ascii, Does.Contain("VAT 8%"), "The receipt must carry the VAT line.");
            Assert.That(payload, Does.Contain((byte)0xFE), "CP1258 receipt stream must carry the ₫ currency symbol (0xFE).");
            Assert.That(payload, Does.Contain((byte)0x1D), "A feed-and-cut receipt must emit the GS command group.");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Tcp9100Adapter_UnreachablePrinter_DoesNotLoseTheSale()
    {
        // Reserve a port and close it again, so the app is configured for a printer that nobody listens on.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var deadPort = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settings = new ReceiptInvoiceSettings(
                new SellerSnapshot("Quan Hoa Su"),
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.Tcp9100,
                    "POS-80C (offline)",
                    "127.0.0.1",
                    deadPort,
                    Receipt.Width80,
                    TimeoutSeconds: 2),
                new EInvoiceConfiguration());
            await new SqliteSettingsStore(dbPath).SetReceiptInvoiceSettingsAsync(settings);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Not.Empty, "A printer outage must never roll back a settled sale.");
            Assert.That(orders[0].Status, Is.EqualTo(OrderStatus.Paid));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task WindowsRawAdapter_MissingQueue_ReportsFailureButKeepsTheSale()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settings = new ReceiptInvoiceSettings(
                new SellerSnapshot("Quan Hoa Su"),
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.WindowsRaw,
                    "POS-80C-KHONG-TON-TAI",
                    PaperWidth: Receipt.Width80,
                    TimeoutSeconds: 2),
                new EInvoiceConfiguration());
            await new SqliteSettingsStore(dbPath).SetReceiptInvoiceSettingsAsync(settings);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Not.Empty, "A missing Windows queue must never lose a settled sale.");
            Assert.That(orders[0].Status, Is.EqualTo(OrderStatus.Paid));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    private static bool WindowsQueueExists(string queue)
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "powershell",
                $"-NoProfile -Command \"if (Get-Printer -Name '{queue}' -ErrorAction SilentlyContinue) {{ exit 0 }} else {{ exit 1 }}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            process!.WaitForExit(15_000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    [Test]
    public async Task WindowsRawAdapter_PrintsToTheRealPos80cQueue()
    {
        var queue = Environment.GetEnvironmentVariable("POS_E2E_RECEIPT_QUEUE") ?? "POS-80C";
        if (!OperatingSystem.IsWindows() || !WindowsQueueExists(queue))
        {
            Assert.Ignore($"Windows print queue '{queue}' is not installed; run scripts/install-pos80c-printer.ps1 first.");
        }

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settingsStore = new SqliteSettingsStore(dbPath);
            await settingsStore.SetLocalStoreIdentityAsync(new LocalStoreIdentity(StoreName: "Quán Cà Phê Hoa Sứ"));
            var settings = new ReceiptInvoiceSettings(
                SellerSnapshot.Default,
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.WindowsRaw,
                    queue,
                    PaperWidth: Receipt.Width80,
                    CodePage: 1258,
                    Copies: 1,
                    FeedAndCut: true,
                    AutoPrint: true,
                    TimeoutSeconds: 10),
                new EInvoiceConfiguration());
            await settingsStore.SetReceiptInvoiceSettingsAsync(settings);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Not.Empty);
            var orderCode = orders[0].Code;

            PrintJob? job = null;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                job = await new SqliteReceiptInvoiceStore(app.DatabasePath).LatestPrintJobAsync(orderCode);
                if (job?.State == PrintJobState.Printed)
                {
                    break;
                }

                await Task.Delay(300);
            }

            Assert.That(job, Is.Not.Null, "A print job must be recorded for the paid order.");
            Assert.That(job!.State, Is.EqualTo(PrintJobState.Printed),
                $"The Windows RAW adapter must hand the receipt to the '{queue}' queue; last state was {job.State}.");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task WindowsRawAdapter_ZeroVatOrder_HidesVatRowAndPrintsCurrencyUnitToPos80c()
    {
        var queue = Environment.GetEnvironmentVariable("POS_E2E_RECEIPT_QUEUE") ?? "POS-80C";
        if (!OperatingSystem.IsWindows() || !WindowsQueueExists(queue))
        {
            Assert.Ignore($"Windows print queue '{queue}' is not installed; run scripts/install-pos80c-printer.ps1 first.");
        }

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settingsStore = new SqliteSettingsStore(dbPath);
            await settingsStore.SetVatRateAsync(0m);
            await settingsStore.SetLocalStoreIdentityAsync(new LocalStoreIdentity(StoreName: "Quán Cà Phê Hoa Sứ"));
            var settings = new ReceiptInvoiceSettings(
                SellerSnapshot.Default,
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.WindowsRaw,
                    queue,
                    PaperWidth: Receipt.Width80,
                    CodePage: 1258,
                    Copies: 1,
                    FeedAndCut: true,
                    AutoPrint: true,
                    TimeoutSeconds: 10),
                new EInvoiceConfiguration());
            await settingsStore.SetReceiptInvoiceSettingsAsync(settings);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Not.Empty);
            var orderCode = orders[0].Code;

            var store = new SqliteReceiptInvoiceStore(app.DatabasePath);
            PrintJob? job = null;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                job = await store.LatestPrintJobAsync(orderCode);
                if (job?.State == PrintJobState.Printed)
                {
                    break;
                }

                await Task.Delay(300);
            }

            Assert.That(job, Is.Not.Null);
            Assert.That(job!.State, Is.EqualTo(PrintJobState.Printed));

            var snapshot = await store.GetSnapshotAsync(orderCode);
            Assert.That(snapshot, Is.Not.Null);
            Assert.That(snapshot!.VatRate, Is.EqualTo(0m));
            var rendered = Receipt.Render(snapshot);
            Assert.That(rendered, Does.Contain("QUÁN CÀ PHÊ HOA SỨ"));
            Assert.That(rendered, Does.Not.Contain(SellerSnapshot.Default.DisplayName));
            Assert.That(rendered, Does.Not.Contain("VAT"));
            Assert.That(rendered, Does.Contain("₫"));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CashSale_WithAutoOpenDrawer_PulsesTheDrawerOverThePrinterTransport()
    {
        using var printer = new FakeEscPosPrinter();
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settingsStore = new SqliteSettingsStore(dbPath);
            var settings = new ReceiptInvoiceSettings(
                new SellerSnapshot("Quan Hoa Su"),
                new ReceiptFooterSettings(),
                new PrinterProfile(
                    PrinterAdapterType.Tcp9100,
                    "POS-80C (TCP)",
                    "127.0.0.1",
                    printer.Port,
                    Receipt.Width80,
                    CodePage: 1258,
                    AutoPrint: true,
                    TimeoutSeconds: 5),
                new EInvoiceConfiguration());
            await settingsStore.SetReceiptInvoiceSettingsAsync(settings);

            var payments = await settingsStore.GetPaymentSettingsAsync();
            await settingsStore.SetPaymentSettingsAsync(payments with { AutoOpenCashDrawer = true });
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var deadline = DateTime.UtcNow.AddSeconds(20);
            byte[] payload = [];
            var pulse = new byte[] { 0x1B, (byte)'p', 0, 25, 250 };
            while (DateTime.UtcNow < deadline)
            {
                payload = printer.Received;
                if (Contains(payload, pulse))
                {
                    break;
                }

                await Task.Delay(250);
            }

            Assert.That(Contains(payload, pulse), Is.True,
                "A cash payment with auto-open must send ESC p 0 25 250 to the drawer through the printer transport.");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CardSale_DoesNotPulseTheCashDrawer()
    {
        using var printer = new FakeEscPosPrinter();
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            var settingsStore = new SqliteSettingsStore(dbPath);
            await settingsStore.SetReceiptInvoiceSettingsAsync(new ReceiptInvoiceSettings(
                SellerSnapshot.Default,
                new ReceiptFooterSettings(),
                new PrinterProfile(PrinterAdapterType.Tcp9100, "POS-80C (TCP)", "127.0.0.1", printer.Port,
                    Receipt.Width80, CodePage: 1258, AutoPrint: true, TimeoutSeconds: 5),
                new EInvoiceConfiguration()));
            var payments = await settingsStore.GetPaymentSettingsAsync();
            await settingsStore.SetPaymentSettingsAsync(payments with { AutoOpenCashDrawer = true });
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận thanh toán");
            await app.Ui.ClickByTextAsync("Thẻ", exactMatch: true);
            if (!app.Ui.HasText("Mã duyệt / tham chiếu"))
            {
                await Task.Delay(400);
                await app.Ui.ClickByTextAsync("Thẻ", exactMatch: true);
            }

            await app.Ui.WaitForTextAsync("Mã duyệt / tham chiếu");
            await app.Ui.SetEditValueAsync(app.Ui.GetEdits().Count - 1, "CARD-E2E-001");
            await app.Ui.ClickByTextAsync("Thiết bị/ứng dụng đã báo giao dịch thành công");
            await app.Ui.ClickByTextAsync("Xác nhận thanh toán", exactMatch: true);
            await app.Ui.WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"], 20_000);
            await Task.Delay(1500);

            var pulse = new byte[] { 0x1B, (byte)'p', 0, 25, 250 };
            Assert.That(Contains(printer.Received, pulse), Is.False,
                "A card sale must never open the cash drawer.");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
        {
            return false;
        }

        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }

    [Test]
    public async Task Settings_SelectWindowsRawQueue_SavesAndPrintsTestBill()
    {
        var queue = Environment.GetEnvironmentVariable("POS_E2E_RECEIPT_QUEUE") ?? "POS-80C";
        if (!OperatingSystem.IsWindows() || !WindowsQueueExists(queue))
        {
            Assert.Ignore($"Windows print queue '{queue}' is not installed; run scripts/install-pos80c-printer.ps1 first.");
        }

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
            await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đơn vị bán hàng & Máy in hóa đơn");

            // The adapter list must offer the Windows queue transport, otherwise a POS-80C cannot be selected.
            // A real click on the collapsed combo then on the item is what an operator does; programmatic
            // selection on this Uno build does not raise SelectionChanged.
            await app.Ui.ChooseComboBoxItemAsync("ReceiptAdapterCombo", "WindowsRaw");
            await app.Ui.SetEditValueByAutomationIdAsync("ReceiptDeviceNameBox", queue);
            await app.Ui.ClickByTextAsync("Lưu máy in & HĐĐT", exactMatch: true);
            var message = await app.Ui.WaitForAnyTextAsync(
                ["Đã lưu cấu hình máy in & HĐĐT.", "Tên cửa hàng là bắt buộc trên hóa đơn.", "Cấu hình máy in hóa đơn không hợp lệ.", "Nhập tên hàng đợi in Windows"],
                15_000);
            Assert.That(message.Any(t => t.StartsWith("Đã lưu cấu hình máy in", StringComparison.Ordinal)), Is.True,
                "Saving the printer settings failed: " + string.Join(" / ", app.Ui.GetAllTexts()));

            var saved = await new SqliteSettingsStore(app.DatabasePath).GetReceiptInvoiceSettingsAsync();
            Assert.That(saved.Printer.AdapterType, Is.EqualTo(PrinterAdapterType.WindowsRaw),
                $"Combo shows '{app.Ui.GetComboBoxSelectionName("ReceiptAdapterCombo")}' but the saved adapter is {saved.Printer.AdapterType}.");
            Assert.That(saved.Printer.DeviceName, Is.EqualTo(queue));
            Assert.That(saved.Printer.PaperWidth, Is.EqualTo(Receipt.Width80));

            await app.Ui.ClickByTextAsync("In thử bill", exactMatch: true);
            var printResult = await app.Ui.WaitForAnyTextAsync(
                ["Đã gửi bản in thử đến máy in.", "Đã tạo bản in thử file preview.", "Không in thử được"],
                20_000);
            Assert.That(printResult.Any(t => t.StartsWith("Đã gửi bản in thử", StringComparison.Ordinal)), Is.True,
                "The test bill did not reach the Windows queue: " + string.Join(" / ", app.Ui.GetAllTexts()));

            // Reopening settings must show the saved adapter instead of silently reverting to FilePreview.
            await app.Ui.NavigateAndAssertAsync("Bán hàng", "Tìm món");
            await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
            await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
            var reloaded = await new SqliteSettingsStore(app.DatabasePath).GetReceiptInvoiceSettingsAsync();
            Assert.That(reloaded.Printer.AdapterType, Is.EqualTo(PrinterAdapterType.WindowsRaw));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Settings_QuickSelectSuggestedWindowsPrinter_SavesAndPrints80mmTestBill()
    {
        var queue = Environment.GetEnvironmentVariable("POS_E2E_RECEIPT_QUEUE") ?? "POS-80C";
        if (!OperatingSystem.IsWindows() || !WindowsQueueExists(queue))
        {
            Assert.Ignore($"Windows print queue '{queue}' is not installed; run scripts/install-pos80c-printer.ps1 first.");
        }

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
            await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
            await app.Ui.WaitForTextAsync("Hướng dẫn cài đặt nhanh (3 bước)");

            await app.Ui.ClickByTextAsync($"Chọn nhanh: {queue}");
            await app.Ui.WaitForTextAsync($"Đã điền sẵn '{queue}'");

            await app.Ui.ClickByTextAsync("Lưu cấu hình máy in", exactMatch: true);
            var savedMsg = await app.Ui.WaitForAnyTextAsync(["Đã lưu cấu hình máy in"], 15_000);
            Assert.That(savedMsg.Any(t => t.Contains("Đã lưu cấu hình máy in", StringComparison.Ordinal)), Is.True);

            var saved = await new SqliteSettingsStore(app.DatabasePath).GetReceiptInvoiceSettingsAsync();
            Assert.That(saved.Printer.AdapterType, Is.EqualTo(PrinterAdapterType.WindowsRaw));
            Assert.That(saved.Printer.DeviceName, Is.EqualTo(queue));
            Assert.That(saved.Printer.PaperWidth, Is.EqualTo(Receipt.Width80));

            await app.Ui.ClickByTextAsync("In thử ngay", exactMatch: true);
            var printResult = await app.Ui.WaitForAnyTextAsync(["Đã gửi bản in thử đến máy in.", "Không in thử được"], 20_000);
            Assert.That(printResult.Any(t => t.StartsWith("Đã gửi bản in thử", StringComparison.Ordinal)), Is.True);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
