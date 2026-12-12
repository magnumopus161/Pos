using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SupportDiagnosticsTests
{
    [Fact]
    public void Release_gate_fails_closed_for_skips_manual_evidence_and_dependencies()
    {
        var decision = ReleaseReadinessDecision.Evaluate(new ReleaseGateEvidence(0, 0, 0, 1, true, true, true, true, false, false));
        Assert.False(decision.CanRelease);
        Assert.Contains(decision.Blockers, x => x.Contains("skip"));
        Assert.Contains(decision.Blockers, x => x.Contains("thiết bị"));
        Assert.Contains(decision.Blockers, x => x.Contains("phụ thuộc"));
        Assert.True(ReleaseReadinessDecision.Evaluate(new(0, 0, 0, 0, true, true, true, true, true, true)).CanRelease);
    }

    [Fact]
    public async Task Rotating_log_and_bundle_redact_secrets_and_pii_while_retaining_correlation()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-support-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Admin", "admin", "StrongPass!1")).Success);
            Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
            Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
            var settings = new SqliteSettingsStore(database);
            await settings.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with
            {
                Seller = new SellerSnapshot("Quán", TaxCode: "0123456789"),
                Invoice = new EInvoiceConfiguration(SecretReference: "token=very-secret")
            });
            await settings.SetLabelPrinterSettingsAsync(new LabelPrinterSettings(Enabled: true));
            var protectedDirectory = Path.Combine(root, "protected-credentials");
            Directory.CreateDirectory(protectedDirectory);
            await File.WriteAllTextAsync(Path.Combine(protectedDirectory, "must-not-export.bin"), "protected-credential-payload");
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            await logs.WriteAsync("corr-123", "Test", "Failed", "token=abc user@example.com 0912345678");
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(Path.Combine(root, "receipts"), "Quán"),
                new ProfileCupLabelPrinter(Path.Combine(root, "labels")), new DisabledCashDrawer(), logs);

            Assert.Equal(HardwareTestState.Passed, (await service.TestReceiptPrinterAsync()).State);
            Assert.Equal(HardwareTestState.Passed, (await service.TestLabelPrinterAsync()).State);
            var bundle = await service.ExportBundleAsync();

            Assert.True(File.Exists(bundle.Path));
            using var archive = ZipFile.OpenRead(bundle.Path);
            var names = archive.Entries.Select(x => x.FullName).ToHashSet();
            Assert.Contains("manifest.json", names);
            Assert.Contains("configuration-redacted.json", names);
            Assert.Contains("support-events-redacted.jsonl", names);
            var text = string.Join("\n", archive.Entries.Select(Read));
            Assert.DoesNotContain("very-secret", text);
            Assert.DoesNotContain("protected-credential-payload", text);
            Assert.DoesNotContain(names, name => name.Contains("protected-credentials", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("user@example.com", text);
            Assert.DoesNotContain("0912345678", text);
            Assert.Contains("corr-123", text);
            Assert.Contains("[REDACTED]", text);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Diagnostics_reject_unauthenticated_access_before_network_or_export()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-support-denied-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var auth = new AuthSession(new SqliteUserStore(database), new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            var settings = new SqliteSettingsStore(database);
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(root, "Test"), new ProfileCupLabelPrinter(root), new DisabledCashDrawer(), logs);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TestNetworkEndpointAsync("127.0.0.1:1"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportBundleAsync());
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Network_test_has_bounded_attempts_and_reports_pass_and_failure()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-network-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            await auth.SetupAdministratorAsync("Admin", "admin", "StrongPass!1");
            await auth.LoginAsync("admin", "StrongPass!1");
            var settings = new SqliteSettingsStore(database);
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(root, "Test"), new ProfileCupLabelPrinter(root), new DisabledCashDrawer(), logs);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accept = listener.AcceptTcpClientAsync();
            var passed = await service.TestNetworkEndpointAsync($"127.0.0.1:{port}");
            using var accepted = await accept.WaitAsync(TimeSpan.FromSeconds(5));
            listener.Stop();

            Assert.Equal(HardwareTestState.Passed, passed.State);
            var failed = await service.TestNetworkEndpointAsync("127.0.0.1:1");
            Assert.Equal(HardwareTestState.Failed, failed.State);
            Assert.Equal(2, failed.Attempts);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Profile_receipt_printer_marks_reprint_and_repeats_copies()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var received = new List<byte>();
        var acceptTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            await using var stream = client.GetStream();
            var buffer = new byte[4096];
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                received.AddRange(buffer.AsSpan(0, read).ToArray());
            }
        });

        var root = Path.Combine(Path.GetTempPath(), "pos-tcp-reprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var printer = new ProfileReceiptPrinter(root, "Beans & Bills");
            var profile = new PrinterProfile(PrinterAdapterType.Tcp9100, "POS-80C", "127.0.0.1", port, Receipt.Width80, CodePage: 1258, Copies: 2);
            var cart = new Cart();
            cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
            var order = Order.From(cart, "ORD-REPRINT-TCP", DateTimeOffset.Now, PaymentMethod.Cash, 50_000m);
            var snapshot = ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Printer = profile });
            var job = new PrintJob("job-1", order.Code, "reprint:1", PrintJobReason.Reprint, PrintJobState.Queued, 0, DateTimeOffset.Now, DateTimeOffset.Now, ReprintCount: 2);

            var result = await printer.SendAsync(job, snapshot, profile);
            Assert.Equal(PrintJobState.Printed, result.State);

            await acceptTask.WaitAsync(TimeSpan.FromSeconds(5));
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            var text = System.Text.Encoding.GetEncoding(1258).GetString(received.ToArray()).Normalize(System.Text.NormalizationForm.FormC);
            var markerCount = text.Split("BẢN IN LẠI #2").Length - 1;
            Assert.Equal(2, markerCount);
            Assert.DoesNotContain("HOÁ ĐƠN BÁN HÀNG", text);
        }
        finally
        {
            listener.Stop();
            try { Directory.Delete(root, true); } catch { }
        }
    }

    [Fact]
    public void Windows_receipt_rasterizer_produces_gs_v_0_bitmap_with_vietnamese_pixels()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        cart.Add(new Product("Trà Đào Cam Sả", 45_000m, "Trà"));
        var order = Order.From(cart, "ORD-RASTER-80", DateTimeOffset.Now, PaymentMethod.Cash, 100_000m);

        foreach (var (paperWidth, expectedWidthBytes) in new[] { (Receipt.Width80, (byte)72), (Receipt.Width58, (byte)48) })
        {
            var profile = new PrinterProfile(PrinterAdapterType.WindowsRaw, "POS-80C", PaperWidth: paperWidth, FeedAndCut: true, OpenCashDrawer: true);
            var snapshot = ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Printer = profile });
            var job = new PrintJob("job-r", order.Code, "reprint:1", PrintJobReason.Reprint, PrintJobState.Queued, 0, DateTimeOffset.Now, DateTimeOffset.Now, ReprintCount: 1);

            Assert.True(WindowsRawReceiptPrinter.TryBuildWindowsRasterPayload(job, snapshot, profile, out var payload, out var error), error);
            Assert.Equal(EscPos.Init, payload.Take(2));
            // GS v 0 m xL xH
            Assert.Equal((byte)0x1D, payload[2]);
            Assert.Equal((byte)'v', payload[3]);
            Assert.Equal((byte)'0', payload[4]);
            Assert.Equal((byte)0, payload[5]);
            Assert.Equal(expectedWidthBytes, payload[6]);
            Assert.Equal((byte)0, payload[7]);

            var yL = payload[8];
            var yH = payload[9];
            var bandHeight = yL | (yH << 8);
            Assert.True(bandHeight > 100);
            var rasterBytes = payload.Skip(10).Take(expectedWidthBytes * bandHeight).ToArray();
            Assert.Contains(rasterBytes, b => b != 0);
            Assert.Equal(EscPos.OpenDrawer, payload.TakeLast(EscPos.OpenDrawer.Length));
        }
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
