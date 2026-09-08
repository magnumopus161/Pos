Conduct a review of CONTENT.
Look for what's missing, not only what's wrong.
Find at least ten issues to fix or improve.
Output a Markdown list of findings only — no severity, priority, or ranking.
If the content is empty, stop and say so.
If you have zero findings, re-check and keep thinking; do not stop with an empty list.

CONTENT:
diff --git a/_bmad-output/feature-matrix.md b/_bmad-output/feature-matrix.md
index 5a7944b..11c160b 100644
--- a/_bmad-output/feature-matrix.md
+++ b/_bmad-output/feature-matrix.md
@@ -19,7 +19,7 @@ _Last updated: 2026-09-07_
 | 2 | P0-GATE | US-16 Void/refund + US-18 crash recovery/idempotency | US-16 Done / US-18 Specified | US-16 correction transaction and retries are verified; US-18 crash fault-point coverage remains a separate blocker |
 | 3 | P0-GATE | US-17 Cash ledger | Done | Expected cash reconciles opening/paid-in/out/sale/refund/change/reversal/closing movements |
 | 4 | P0-GATE conditional | US-19 Production e-invoice | Specified | Required for customers in applicable e-invoice scope; real provider certified/reconciled |
-| 5 | P0-GATE | US-20 Installer/update/license + US-21 hardware/support | Specified | Signed install/upgrade retains data; supported devices and diagnostics verified |
+| 5 | P0-GATE | US-20 Installer/update/license + US-21 hardware/support | US-20 Specified / US-21 In progress | Signed install/upgrade retains data; supported devices and diagnostics verified |
 | 6 | P0-GATE | US-22 release gate | Specified | No critical known issue; release, migration, recovery, security and hardware evidence approved |
 | Continuous from now | P0-GATE | US-30 Documentation/UAT/configuration | Specified | Every Done/Partial feature has verified test, user, deployment/config and support documentation |
 | After gates | P1 | US-7–US-11 completion; US-23–US-27 | Partial / Specified | Back-office and growth workflows complete with reversal/recovery behavior |
@@ -71,7 +71,7 @@ _Last updated: 2026-09-07_
 | Crash recovery and end-to-end idempotency | FnB roadmap US-18; CAP-18 | Payment/open-bill persistence exists in subsets; `tests/Pos.E2E.Tests/COVERAGE.md` says current-shift/cart crash recovery is unproven | Specified | **P0-GATE #2.** Requires recovered shift/cart/open bill/payment, unknown-payment resolution and fault-injection before/during/after commit. |
 | Production e-invoice provider and reconciliation | FnB roadmap US-19; CAP-19 | `IEInvoiceProvider`; `SandboxEInvoiceProvider`; invoice request/record/delivery persistence | Specified | **Conditional P0-GATE.** Mandatory for target customers subject to e-invoice requirements. Needs real provider certification, secrets, retry/status, correction and reconciliation. |
 | Signed installer, safe update/rollback and licensing | FnB roadmap US-20; CAP-20 | `src/Pos.App/Pos.App.csproj` currently has template application ID and `WindowsPackageType=None` | Specified | **P0-GATE #5.** Requires signed artifact, product identity, data-preserving install/upgrade, migration backup/rollback, channels and offline license grace. |
-| Hardware certification and support diagnostics | FnB roadmap US-21; CAP-21 | Printer/label preview and transport foundations exist; no complete compatibility matrix/diagnostic bundle identified | Specified | **P0-GATE #5.** Test actual receipt/label/drawer/network devices, publish only verified compatibility, add redacted diagnostics and runbooks. |
+| Hardware certification and support diagnostics | FnB roadmap US-21; CAP-21 | `_bmad-output/implementation-artifacts/spec-fnb-us-21-hardware-support-diagnostics.md`; `src/Pos.Core/HardwareSupport.cs`; `src/Pos.Data/LocalHardwareSupportService.cs`; `src/Pos.App/Components/Pages/HardwareSupport.razor`; `tests/Pos.Core.Tests/HardwareSupportTests.cs`; `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs`; `docs/deployment/HARDWARE-COMPATIBILITY.md`; `docs/support/DIAGNOSTIC-BUNDLE.md` | In progress | Permissioned bounded receipt/label/drawer/TCP probes, correlation logs with retention, allowlisted redacted ZIP export, restart persistence, runbooks and go-live checklist are implemented. Real focused WebView evidence: `us21-hardware-support.trx` (3 passed, 0 skipped). Physical receipt/label/drawer models remain `Not certified` pending independent onsite sign-off, so this P0 gate is not Done. |
 | Release quality and security gate | FnB roadmap US-22; CAP-22; `tests/Pos.E2E.Tests/COVERAGE.md` | Focused/historical suite evidence exists; unresolved keyboard, narrow/native layout and intermittent Blazor findings remain documented | Specified | **P0-GATE #6.** Requires no Sev-1/2, non-skipped release suite, migration/restore/native/hardware/security evidence and rollback rehearsal. |
 | Reservations, waitlist and deposits | FnB roadmap US-23; CAP-23 | Dining tables and customers exist; booking/deposit workflow not identified | Specified | P1 after cash/adjustment ledger. Deposit is a liability until applied/forfeited/refunded, not immediate sales revenue. |
 | Price books, service charge and scheduled/channel pricing | FnB roadmap US-24; CAP-24 | Base catalog price, options, discounts and VAT exist | Specified | P1. Requires effective rules, deterministic conflicts, VAT/discount ordering, snapshots and permissioned override. |
diff --git a/src/Pos.App/Components/Layout/NavMenu.razor b/src/Pos.App/Components/Layout/NavMenu.razor
index dd7e07a..90b12ff 100644
--- a/src/Pos.App/Components/Layout/NavMenu.razor
+++ b/src/Pos.App/Components/Layout/NavMenu.razor
@@ -91,6 +91,7 @@
         new("Quản lý món", "layout-grid", "/menu-management", "menu-management", false, PosPermission.CatalogManage),
         new("Kho", "folder", "/inventory", "inventory", false, PosPermission.SettingsManage),
         new("Cài đặt", "settings", "/settings", "settings", false, PosPermission.SettingsManage),
+        new("Kiểm tra thiết bị", "stethoscope", "/hardware-support", "hardware-support", false, PosPermission.SettingsManage),
         new("Sao lưu dữ liệu", "database-backup", "/data-protection", "data-protection", false, PosPermission.DataBackupManage),
         new("Tài khoản", "user", "/users", "users", false, PosPermission.UsersManage),
     ];
diff --git a/src/Pos.App/MauiProgram.cs b/src/Pos.App/MauiProgram.cs
index 5484ff2..cb714f9 100644
--- a/src/Pos.App/MauiProgram.cs
+++ b/src/Pos.App/MauiProgram.cs
@@ -132,6 +132,17 @@ public static class MauiProgram
 		builder.Services.AddSingleton<DisabledCashDrawer>();
 		builder.Services.AddSingleton<ICashDrawer>(sp => new AuthorizedCashDrawer(
 			sp.GetRequiredService<DisabledCashDrawer>(), sp.GetRequiredService<AuthSession>()));
+		builder.Services.AddSingleton<INetworkEndpointProbe, TcpNetworkEndpointProbe>();
+		builder.Services.AddSingleton<LocalHardwareSupportService>(sp => new LocalHardwareSupportService(
+			dataDir,
+			sp.GetRequiredService<ISettingsStore>(),
+			sp.GetRequiredService<IReceiptPrinter>(),
+			sp.GetRequiredService<ICupLabelPrinter>(),
+			sp.GetRequiredService<ICashDrawer>(),
+			sp.GetRequiredService<INetworkEndpointProbe>(),
+			sp.GetRequiredService<AuthSession>()));
+		builder.Services.AddSingleton<IHardwareSupportService>(sp => new AuthorizedHardwareSupportService(
+			sp.GetRequiredService<LocalHardwareSupportService>(), sp.GetRequiredService<AuthSession>()));
 		builder.Services.AddSingleton<IEInvoiceProvider, SandboxEInvoiceProvider>();
 		builder.Services.AddSingleton<IReceiptCompletionService, ReceiptCompletionService>();
 
diff --git a/src/Pos.App/wwwroot/index.html b/src/Pos.App/wwwroot/index.html
index 6028f96..92f0dce 100644
--- a/src/Pos.App/wwwroot/index.html
+++ b/src/Pos.App/wwwroot/index.html
@@ -68,6 +68,16 @@
             link.click();
             URL.revokeObjectURL(url);
         };
+        window.pos.downloadBase64 = (fileName, content, mimeType) => {
+            const bytes = Uint8Array.from(atob(content), character => character.charCodeAt(0));
+            const blob = new Blob([bytes], { type: mimeType });
+            const url = URL.createObjectURL(blob);
+            const link = document.createElement('a');
+            link.href = url;
+            link.download = fileName;
+            link.click();
+            URL.revokeObjectURL(url);
+        };
         window.pos.openDialog = (id) => {
 const dialog = document.getElementById(id);
 if (dialog && typeof dialog.showModal === 'function' && !dialog.open) dialog.showModal();
diff --git a/src/Pos.Core/AuthorizedStores.cs b/src/Pos.Core/AuthorizedStores.cs
index 612a8e7..d8eec1b 100644
--- a/src/Pos.Core/AuthorizedStores.cs
+++ b/src/Pos.Core/AuthorizedStores.cs
@@ -552,3 +552,26 @@ public sealed class AuthorizedOrderStore(IOrderStore inner, AuthSession auth) :
         if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
     }
 }
+
+public sealed class AuthorizedHardwareSupportService(IHardwareSupportService inner, AuthSession auth) : IHardwareSupportService
+{
+    public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.TestReceiptPrinterAsync(cancellationToken));
+    public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.TestLabelPrinterAsync(cancellationToken));
+    public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.TestCashDrawerAsync(cancellationToken));
+    public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.TestNetworkEndpointAsync(endpoint, cancellationToken));
+    public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.RecentResultsAsync(cancellationToken));
+    public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) =>
+        Authorized(() => inner.ExportDiagnosticsAsync(cancellationToken));
+
+    private Task<T> Authorized<T>(Func<Task<T>> operation)
+    {
+        if (!auth.HasPermission(PosPermission.SettingsManage))
+            throw new UnauthorizedAccessException("Tài khoản không có quyền kiểm tra thiết bị và xuất chẩn đoán.");
+        return operation();
+    }
+}
diff --git a/tests/Pos.App.Tests/AccessibilityAuditTests.cs b/tests/Pos.App.Tests/AccessibilityAuditTests.cs
index b423746..9686aff 100644
--- a/tests/Pos.App.Tests/AccessibilityAuditTests.cs
+++ b/tests/Pos.App.Tests/AccessibilityAuditTests.cs
@@ -33,6 +33,7 @@ public sealed class AccessibilityAuditTests : BunitContext
         { "daily revenue report", ctx => ctx.Render<Pos.App.Components.Pages.DailyRevenueReport>().Nodes },
         { "close shift", ctx => ctx.Render<CloseShift>().Nodes },
         { "settings", ctx => ctx.Render<Settings>().Nodes },
+        { "hardware support", ctx => ctx.Render<HardwareSupport>().Nodes },
         { "user management", ctx => ctx.Render<UserManagement>().Nodes },
         { "order detail dialog", ctx => ctx.Render<OrderDetailDialog>(p => p.Add(c => c.Id, "detail").Add(c => c.Order, SampleOrder())).Nodes }
     };
@@ -126,6 +127,7 @@ public sealed class AccessibilityAuditTests : BunitContext
         Services.AddSingleton<IKitchenTicketStore>(new EmptyKitchenTicketStore());
         Services.AddSingleton<IReceiptPrinter>(new PrinterFake());
         Services.AddSingleton<ICashDrawer>(new AccessibilityCashDrawer());
+        Services.AddSingleton<IHardwareSupportService>(new AccessibilityHardwareSupportService());
         Services.AddSingleton<IWorkSessionReportStore>(new WorkSessionReportStoreFake(new WorkSessionReport("session-a11y", "admin", "Quản trị", UserRole.Administrator, DateOnly.FromDateTime(DateTime.Now), WorkShift.Morning, 0, DateTimeOffset.Now)));
         Services.AddSingleton<ICloseShiftService>(new AccessibilityCloseShiftService(auth));
         Services.AddSingleton<IDailyRevenueReportService>(new AccessibilityRevenueService());
@@ -350,6 +352,17 @@ public sealed class AccessibilityAuditTests : BunitContext
             Task.FromResult(new CashDrawerResult(true));
     }
 
+    private sealed class AccessibilityHardwareSupportService : IHardwareSupportService
+    {
+        public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.ReceiptPrinter);
+        public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.LabelPrinter);
+        public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.CashDrawer);
+        public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => Result(HardwareProbeKind.NetworkEndpoint);
+        public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HardwareProbeResult>>([]);
+        public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DiagnosticBundle("test.zip", []));
+        private static Task<HardwareProbeResult> Result(HardwareProbeKind kind) => Task.FromResult(new HardwareProbeResult(kind, HardwareProbeStatus.Succeeded, "OK", "a11y", DateTimeOffset.Now, 1));
+    }
+
     private sealed class AccessibilityCloseShiftService(AuthSession auth) : ICloseShiftService
     {
         public Task<CloseShiftDraft> DraftCurrentAsync(CancellationToken cancellationToken = default)
diff --git a/tests/Pos.App.Tests/RedesignedSurfacesTests.cs b/tests/Pos.App.Tests/RedesignedSurfacesTests.cs
index df128c2..26cd6b6 100644
--- a/tests/Pos.App.Tests/RedesignedSurfacesTests.cs
+++ b/tests/Pos.App.Tests/RedesignedSurfacesTests.cs
@@ -8,6 +8,40 @@ using Pos.Core;
 
 namespace Pos.App.Tests;
 
+public sealed class HardwareSupportPageTests : BunitContext
+{
+    [Fact]
+    public void Probe_result_is_rendered_with_correlation_id_and_retry_remains_available()
+    {
+        var service = new HardwareSupportServiceFake();
+        Services.AddSingleton<IHardwareSupportService>(service);
+        var cut = Render<HardwareSupport>();
+
+        cut.FindAll("button").Single(button => button.TextContent.Contains("In thử hóa đơn")).Click();
+
+        cut.WaitForAssertion(() =>
+        {
+            Assert.Contains("Máy in hóa đơn đã nhận bản in kiểm tra", cut.Markup);
+            Assert.Contains("corr-test-01", cut.Markup);
+            Assert.False(cut.FindAll("button").Single(button => button.TextContent.Contains("In thử hóa đơn")).HasAttribute("disabled"));
+        });
+        Assert.Equal(1, service.ReceiptCalls);
+    }
+
+    private sealed class HardwareSupportServiceFake : IHardwareSupportService
+    {
+        private readonly HardwareProbeResult _result = new(HardwareProbeKind.ReceiptPrinter, HardwareProbeStatus.Succeeded,
+            "Máy in hóa đơn đã nhận bản in kiểm tra.", "corr-test-01", DateTimeOffset.Now, 2);
+        public int ReceiptCalls { get; private set; }
+        public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) { ReceiptCalls++; return Task.FromResult(_result); }
+        public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.LabelPrinter });
+        public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.CashDrawer });
+        public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.NetworkEndpoint });
+        public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HardwareProbeResult>>(ReceiptCalls == 0 ? [] : [_result]);
+        public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DiagnosticBundle("test.zip", []));
+    }
+}
+
 public sealed class PromotionManagementTests : BunitContext
 {
     public PromotionManagementTests() => JSInterop.SetupVoid("pos.closeDialog", _ => true);
diff --git a/tests/Pos.E2E.Tests/COVERAGE.md b/tests/Pos.E2E.Tests/COVERAGE.md
index 3d25f19..9cb5c05 100644
--- a/tests/Pos.E2E.Tests/COVERAGE.md
+++ b/tests/Pos.E2E.Tests/COVERAGE.md
@@ -20,6 +20,7 @@ Latest complete real-app gate: `TestResults/repair-all-pages-green.trx` — **20
 | Menu `/menu-management` | catalog/option/combo groups; `Menu_combined_filters_clear_to_defaults_and_restore_first_page` | Restore archived entities |
 | Inventory `/inventory` | optional inventory FnB test covers ingredient edit/count, supplier fields/receipt, product+option recipes, hard block and override; Core accounting matrix covers reversal/snapshots | Multi-line receipt convenience UI |
 | Settings `/settings` | `WebViewSettingsTests`, FnB roadmap including loyalty policy, adjustment and order reversal | Additional permission-denial combinations |
+| Hardware support `/hardware-support` | `WebViewHardwareSupportTests` covers bounded receipt/label/drawer/network outcomes, retry, restart logs, permission denial, diagnostic export and narrow layout | Physical receipt/label/drawer certification and native device disconnect/recovery remain manual onsite evidence |
 | Users `/users` | `WebViewUserTests` | In-use role deletion |
 | Access denied `/access-denied` | navigation/permission groups | All claim permutations |
 | Not found | surface audit | Back-navigation behavior |
@@ -53,6 +54,12 @@ The style inventory is evidence, not yet a full cross-page typography or visual
 
 ### Execution evidence
 
+#### US-21 hardware support and diagnostics
+- `TestResults/us21-hardware-support.trx`: **3 passed / 0 failed / 0 skipped**. Real WebView flows verify receipt preview success, disabled label and unconfigured drawer states, safe retryable network failure, unique correlation evidence across process restart, cashier navigation/direct-route denial, diagnostic export and 390 × 844 layout.
+- Focused Core hardware-support tests: **4 passed / 0 failed / 0 skipped**. They verify no order mutation, timeout/retry, restart persistence, log rotation, allowlisted ZIP redaction and authorization before I/O.
+- App suite: **74 passed / 0 failed / 0 skipped**; app and E2E project builds succeed with **0 warnings / 0 errors**.
+- This is software evidence only. No physical model is certified; independent onsite hardware/checklist sign-off remains a P0 release gate.
+
 #### Promotions, filters and accounting repair
 - `TestResults/us6-us11-focused-final.trx`: **3 passed / 0 failed / 0 skipped**. Real WebView flows verify customer history after the new ledger controls, persisted item-count earn timing, loyalty adjustment/order reversal, ingredient edit/count, supplier receipt fields, product+option recipe authoring, out-of-stock hard block, and authorized negative-stock override.
 - Core suite: **202 passed / 0 failed / 0 skipped** and App suite: **69 passed / 0 failed / 0 skipped** after durable inventory sale snapshots, idempotent stock/loyalty reversals, perpetual valuation and margin reliability gating.

diff --git a/_bmad-output/implementation-artifacts/deferred-work.md b/_bmad-output/implementation-artifacts/deferred-work.md
new file mode 100644
index 0000000..99d7489
--- /dev/null
+++ b/_bmad-output/implementation-artifacts/deferred-work.md
@@ -0,0 +1,3 @@
+- source_spec: none
+  summary: Implement US-22 quality, security, and release acceptance gate after US-21.
+  evidence: Split from the current request because US-22 is independently shippable and depends partly on hardware/support evidence produced by US-21.

diff --git a/_bmad-output/implementation-artifacts/spec-fnb-us-21-hardware-support-diagnostics.md b/_bmad-output/implementation-artifacts/spec-fnb-us-21-hardware-support-diagnostics.md
new file mode 100644
index 0000000..ae4ec13
--- /dev/null
+++ b/_bmad-output/implementation-artifacts/spec-fnb-us-21-hardware-support-diagnostics.md
@@ -0,0 +1,84 @@
+---
+title: 'US-21 Hardware checks and support diagnostics'
+type: 'feature'
+created: '2026-09-07'
+status: 'in-review'
+baseline_commit: '7337bbc4bc0da7e11de5baf6aa32fb426d6a0c09'
+review_loop_iteration: 0
+context:
+  - 'AGENTS.md'
+  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md'
+---
+
+<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">
+
+## Intent
+
+**Problem:** Deployment and support staff cannot verify receipt/label printers, cash drawers, or network endpoints from one protected workflow, and cannot export a privacy-safe diagnostic package. Hardware support therefore lacks repeatable evidence and safe escalation data.
+
+**Approach:** Add a permission-protected support page backed by a testable hardware-diagnostics service. Provide bounded device probes, correlation-based rotating support logs, a redacted diagnostic ZIP, and truthful hardware/checklist documentation without claiming certification for untested physical devices.
+
+## Boundaries & Constraints
+
+**Always:** Reuse existing receipt, label, drawer, settings, authentication, and SQLite abstractions. Every probe has a finite timeout, safe Vietnamese result, correlation ID, and bounded retry controlled by the user. Diagnostic export is allowlist-based, masks sensitive configuration and PII, requires `SettingsManage`, and never mutates orders or payments. Use Shadcn components and the established compact flat visual system. Add real focused WebView E2E and update the feature matrix and US-21 operational documentation.
+
+**Ask First:** Adding a new physical printer/drawer driver, opening a production firewall rule, changing device protocols, or declaring a physical model certified without signed onsite evidence.
+
+**Never:** Store/export passwords, tokens, full customer/tax/contact data, raw database contents, or internal production endpoints. Never treat file-preview, loopback, automated tests, skipped tests, or a button click as physical hardware certification. Never create an order/payment merely to test a device.
+
+## I/O & Edge-Case Matrix
+
+| Scenario | Input / State | Expected Output / Behavior | Error Handling |
+|----------|--------------|---------------------------|----------------|
+| Device test succeeds | Configured adapter/endpoint responds within timeout | Named test reports success with duration and correlation ID; one redacted log entry is retained | N/A |
+| Device unavailable | Missing config, refusal, timeout, or adapter exception | Clear safe failure/unsupported result; UI remains retryable and no sale data changes | Secrets/endpoints and exception internals are excluded |
+| Diagnostic export | Authorized user requests bundle | ZIP contains version/build/schema, allowlisted masked configuration, probe summary, and retained redacted logs | Partial files are removed; export failure is logged safely |
+| Unauthorized access | User lacks `SettingsManage` | Route and service operations are denied | No probe or bundle is produced |
+| Log retention boundary | Log exceeds configured count/size/age policy | Old files are removed while current correlation evidence remains | Rotation failure does not crash sales flow |
+
+</frozen-after-approval>
+
+## Code Map
+
+- `src/Pos.Core/ReceiptCompletion.cs`, `EscPos.cs`, `CupLabels.cs`, `Payment.cs` -- existing printer profiles/results and receipt, label, drawer interfaces; probes must not create financial records.
+- `src/Pos.Data/FilePreviewReceiptPrinter.cs`, `ProfileCupLabelPrinter.cs` -- existing safe receipt preview and bounded TCP label transport reuse points.
+- `src/Pos.App/Components/Pages/Settings.razor` -- current separate receipt/drawer test actions and persisted label/network configuration.
+- `src/Pos.App/MauiProgram.cs` -- device registrations and canonical data directory composition root.
+- `src/Pos.Data/LocalDataProtectionService.cs` -- ZIP/checksum/safe-error patterns and current schema-version source.
+- `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs` -- permission catalogue and authorization-wrapper conventions.
+- `tests/Pos.E2E.Tests/WebViewSettingsTests.cs`, `WebViewFeatureFixture.cs` -- authenticated real-WebView setup and settings/support interaction patterns.
+- `_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md:283` -- authoritative US-21 acceptance criteria.
+
+## Tasks & Acceptance
+
+**Execution:**
+- [x] `src/Pos.Core/HardwareSupport.cs` -- define probe, compatibility evidence, diagnostic manifest, logging, and service contracts with validation/redaction boundaries.
+- [x] `src/Pos.Data/LocalHardwareSupportService.cs` -- implement bounded receipt/label/drawer/network probes, finite retry, correlation logging, ZIP export, allowlisted configuration, schema/build metadata, and log rotation.
+- [x] `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.App/MauiProgram.cs` -- require `SettingsManage` at the service boundary and register production dependencies.
+- [x] `src/Pos.App/Components/Pages/HardwareSupport.razor`, `Components/Layout/NavMenu.razor` -- add compact protected test/export UI with clear configured, unsupported, success, timeout, and retry states.
+- [x] `tests/Pos.Core.Tests/HardwareSupportTests.cs`, `tests/Pos.App.Tests/RedesignedSurfacesTests.cs`, `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs` -- cover all matrix cases, permission denial, no financial mutation, restart-safe logs, export redaction, and narrow viewport.
+- [x] `docs/deployment/HARDWARE-COMPATIBILITY.md`, `GO-LIVE-CHECKLIST.md`, `CONFIGURATION.md`; `docs/support/DIAGNOSTIC-BUNDLE.md`, `RUNBOOKS.md`; `docs/testing/features/US-21-HARDWARE-SUPPORT.md`; `docs/README.md` -- publish truthful certification status, onsite checklist, operator/support procedures, config defaults, and evidence mapping.
+- [x] `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md` -- record implemented software evidence and explicitly retain physical certification as an external gate until signed.
+
+**Acceptance Criteria:**
+- Given an authorized deployment user, when each device or endpoint test runs, then it completes within its timeout, reports a safe result and correlation ID, and can be retried without creating or changing an order/payment.
+- Given failures and successful probes across restart, when support exports diagnostics, then the bundle contains version/build/schema, masked allowlisted configuration and rotated correlated logs, and automated inspection finds no seeded secret or PII values.
+- Given an unauthorized user, when they navigate directly or invoke the service, then access is denied and no hardware call or artifact occurs.
+- Given an untested physical model, when compatibility documentation and UI status are reviewed, then it is labelled `Not certified`; only model/date/version evidence signed during onsite acceptance can change that status.
+
+## Spec Change Log
+
+## Design Notes
+
+Keep probe execution separate from adapter implementation: the orchestrator classifies results and enforces timeout/retry/redaction while existing adapters perform I/O. Generate diagnostics from an explicit DTO allowlist rather than serializing settings or exceptions. Use one correlation ID per user action across UI result, log line, and bundle manifest.
+
+## Verification
+
+**Commands:**
+- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter HardwareSupport` -- all service, timeout, rotation, authorization, and redaction tests pass.
+- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- component/design contracts pass.
+- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewHardwareSupportTests --logger "trx;LogFileName=us21-hardware-support.trx"` -- real WebView tests pass with zero skipped.
+- `dotnet build src/Pos.App/Pos.App.csproj --no-restore` -- succeeds without errors.
+
+**Manual checks (if no CLI):**
+- A deployment/support person must execute `GO-LIVE-CHECKLIST.md` on each actual device model and record model, driver/firmware, connection, app version, date, tester, and result before certification.

diff --git a/docs/README.md b/docs/README.md
new file mode 100644
index 0000000..cd8d22f
--- /dev/null
+++ b/docs/README.md
@@ -0,0 +1,18 @@
+# Beans & Bills POS documentation
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Product Operations · **Last reviewed:** 2026-09-07
+
+## Canonical guides
+
+- [Manager guide](user/MANAGER-GUIDE.md)
+- [US-21 manual test](testing/features/US-21-HARDWARE-SUPPORT.md)
+- [Windows installation](deployment/INSTALL-WINDOWS.md)
+- [Configuration catalog](deployment/CONFIGURATION.md)
+- [Update and rollback](deployment/UPDATE-ROLLBACK.md)
+- [Backup and restore](deployment/BACKUP-RESTORE.md)
+- [Hardware compatibility](deployment/HARDWARE-COMPATIBILITY.md)
+- [Go-live checklist](deployment/GO-LIVE-CHECKLIST.md)
+- [Support runbooks](support/RUNBOOKS.md)
+- [Diagnostic bundle](support/DIAGNOSTIC-BUNDLE.md)
+
+A passing automated test does not certify physical hardware. Certification requires the signed onsite evidence described in the compatibility matrix and go-live checklist.

diff --git a/docs/deployment/BACKUP-RESTORE.md b/docs/deployment/BACKUP-RESTORE.md
new file mode 100644
index 0000000..5500d03
--- /dev/null
+++ b/docs/deployment/BACKUP-RESTORE.md
@@ -0,0 +1,7 @@
+# Backup and restore
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07
+
+Use **Sao lưu dữ liệu** with the required permission. Create backups before updates or device deployment, validate package checksum/readability, protect the destination, and periodically restore into a clean test profile. Never overwrite live data without the confirmation workflow and a safety backup.
+
+US-21 does not change the database or backup format. Support logs and exported diagnostic ZIPs are operational artifacts, not business backup content; retain or delete them under support/privacy policy. After restore verify app/schema compatibility, administrator login, latest order/payment/report, one device probe and a fresh backup. RPO/RTO are not yet contractually defined and must be agreed before GA.

diff --git a/docs/deployment/CONFIGURATION.md b/docs/deployment/CONFIGURATION.md
new file mode 100644
index 0000000..8f5eadb
--- /dev/null
+++ b/docs/deployment/CONFIGURATION.md
@@ -0,0 +1,20 @@
+# Canonical configuration catalog
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last verified:** 2026-09-07
+
+This is the canonical source for runtime configuration. Never place production credentials in tickets, logs, screenshots, or diagnostic bundles.
+
+| Key/name | Source | Purpose | Type / allowed values | Default | Required when | Scope | Sensitive | Restart required | Safe example | Validation / error | Introduced |
+|---|---|---|---|---|---|---|---|---|---|---|---|
+| Receipt printer adapter | UI: Cài đặt | Receipt transport | `FilePreview`, `WindowsRaw`, `Tcp9100`, `UsbCom` where implemented | `FilePreview` | Printing receipts | Machine | No | No | `FilePreview` | Unsupported adapters must not report success | Existing |
+| Receipt paper width | UI: Cài đặt | ESC/POS layout | `58` or `80` | `58` | Receipt printing | Shop | No | No | `58` | Rejected outside supported widths | Existing |
+| Label enabled | UI: Cài đặt | Enable cup labels | Boolean | `false` | Label printing | Shop | No | No | `false` | Disabled probe reports `Chưa cấu hình` | Existing |
+| Label transport | UI: Cài đặt | Label output | `FilePreview`, `TsplTcp` | `FilePreview` | Label enabled | Machine | No | No | `FilePreview` | Invalid enum rejected | Existing |
+| Label host / port | UI: Cài đặt | TSPL TCP destination | Hostname/IP; port `1..65535` | host empty; port `9100` | `TsplTcp` | Machine | Endpoint is restricted | No | `printer.example.test:9100` | Invalid address/port rejected; host masked in diagnostics | Existing |
+| Support network host / port | UI: Kiểm tra thiết bị | One-time TCP reachability probe | Hostname/IP; port `1..65535` | host empty; port `9100` | Manual endpoint test | User action | Endpoint is restricted | No; not persisted | `device.example.test:9100` | Invalid input returns safe failure; value is never logged | US-21 |
+| Support probe timeout | Code constant | Bound hardware calls | 5 seconds | 5 seconds | Every probe | App | No | App update | `5 seconds` | Timeout returns a retryable safe result | US-21 |
+| Support log retention | Code policy | Bound diagnostic logs | 5 files, 256 KiB/file, 14 days | As listed | Support probes | Machine | Logs are redacted | App update | N/A | Old files are deleted during append | US-21 |
+| `--e2e-data` | Command line, DEBUG only | Isolated automated-test data | Directory path | unset | WebView E2E | Test process | Treat as restricted | Process start | `--e2e-data=C:\temp\pos-e2e` | Ignored outside DEBUG | Existing |
+| `POS_RUN_WEBVIEW_E2E` | Environment, test only | Permit real WebView tests | `1` to run | unset | WebView evidence | Test process | No | Test process | `1` | Unset tests are skipped and not passing evidence | Existing |
+
+No new secret-store field, installer property, production environment variable, provider portal setting, or firewall rule is introduced by US-21.

diff --git a/docs/deployment/GO-LIVE-CHECKLIST.md b/docs/deployment/GO-LIVE-CHECKLIST.md
new file mode 100644
index 0000000..36e9a53
--- /dev/null
+++ b/docs/deployment/GO-LIVE-CHECKLIST.md
@@ -0,0 +1,31 @@
+# Store go-live checklist
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment lead · **Last verified:** 2026-09-07
+
+Record pass/fail, tester, timestamp and evidence for every applicable item. A person other than the feature author must dry-run this checklist on a clean machine/profile/database before General Availability.
+
+## Preflight
+
+- [ ] Confirm supported Windows/runtime/WebView prerequisites, signed artifact identity and checksum.
+- [ ] Confirm data/log/backup paths, write permissions, free disk space and approved firewall rules.
+- [ ] Create and validate a backup; confirm no payment is in progress.
+- [ ] Configure seller/tax/VAT, menu/options/combos, users/permissions, shifts and payment methods.
+- [ ] Configure invoice/provider and inventory toggles where applicable; no real secret appears in screenshots.
+
+## Device acceptance
+
+- [ ] Open **Kiểm tra thiết bị** with a `SettingsManage` account.
+- [ ] Receipt: verify exact model/driver/connection, 58/80 mm layout, Vietnamese text, feed/cut and two prints.
+- [ ] Label: verify exact model/firmware, connection, size, Vietnamese font, options/note, alignment and two labels.
+- [ ] Drawer: verify exact drawer/printer wiring and one test pulse; confirm a failed/disconnected state is reported safely.
+- [ ] Network: verify a valid endpoint, then disconnected/timeout behavior and recovery. Do not record the endpoint in evidence.
+- [ ] Record correlation IDs and add exact models to `HARDWARE-COMPATIBILITY.md`; untested models remain `Not certified`.
+
+## Operational readiness
+
+- [ ] Run UAT for login/shift, sale/payment, receipt, close shift, refund/void, backup/restore and enabled optional features.
+- [ ] Export a diagnostic bundle; inspect that no token, tax/customer contact, database content or endpoint is present.
+- [ ] Train cashier, manager and support contacts; record sign-off and known limitations.
+- [ ] Confirm support escalation contact, rollback decision owner/time, and recovery media.
+
+**Decision:** Go / No-go: ____ · Tester: ____ · Approver: ____ · Date/time: ____ · App version: ____ · Evidence: ____

diff --git a/docs/deployment/HARDWARE-COMPATIBILITY.md b/docs/deployment/HARDWARE-COMPATIBILITY.md
new file mode 100644
index 0000000..d0d983b
--- /dev/null
+++ b/docs/deployment/HARDWARE-COMPATIBILITY.md
@@ -0,0 +1,17 @@
+# Hardware compatibility matrix
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment QA · **Last verified:** 2026-09-07
+
+`Certified` requires recorded physical output/motion, model, firmware/driver, connection, media, app version, date, tester, and evidence link. Similar models are not implied compatible.
+
+| Device | Model | Driver / firmware | Connection | Media / encoding | App version | Date | Result | Evidence |
+|---|---|---|---|---|---|---|---|---|
+| Receipt preview | Built-in file adapter | N/A | Local file | 58/80 mm layout; CP1258 fallback | development | 2026-09-07 | Software verified; **Not certified as physical hardware** | `HardwareSupportTests`, `WebViewHardwareSupportTests` |
+| Label preview | Built-in file adapter | N/A | Local file | Configured width/height | development | 2026-09-07 | Software verified; **Not certified as physical hardware** | Existing label renderer tests |
+| Receipt printer | No physical model tested | Not recorded | Not recorded | Not recorded | N/A | N/A | **Not certified** | Required onsite |
+| TSPL label printer | No physical model tested | Not recorded | TCP | 40–100 × 40–150 mm; UTF-8 requirement | N/A | N/A | **Not certified** | Required onsite |
+| Cash drawer | No physical model tested | Not recorded | Adapter dependent | N/A | N/A | N/A | **Not certified** | Required onsite |
+
+## Certification record template
+
+Copy one row per exact model/configuration. Attach a redacted photo or signed test sheet. Verify two successful tests, one disconnect/timeout and recovery, correct Vietnamese content, cut/feed or label alignment, and drawer motion. Record any firewall or OS permission separately; never put private endpoints in this repository.

diff --git a/docs/deployment/INSTALL-WINDOWS.md b/docs/deployment/INSTALL-WINDOWS.md
new file mode 100644
index 0000000..0474b0d
--- /dev/null
+++ b/docs/deployment/INSTALL-WINDOWS.md
@@ -0,0 +1,9 @@
+# Windows installation
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07
+
+Prerequisites: supported Windows architecture, .NET/Windows App SDK dependencies packaged by the release, current WebView2, writable per-user app-data directory, and sufficient disk for database, previews, support logs and backups. Verify publisher signature, product/version identity and artifact checksum before installation.
+
+Install using the approved signed release procedure; unattended installation is not currently documented or supported. On first run create the administrator, configure shop/payment/devices, open a test shift, run the go-live checklist and validate a backup. Approve only required device TCP ports; never commit private endpoints.
+
+US-21 adds `<app-data>/logs/support` with at most five 256 KiB rotated files and no database migration. Uninstall data-retention behavior depends on the signed installer and must be confirmed in release UAT; do not promise deletion. Back up before uninstalling and obtain explicit approval before removing app data.

diff --git a/docs/deployment/UPDATE-ROLLBACK.md b/docs/deployment/UPDATE-ROLLBACK.md
new file mode 100644
index 0000000..6f73f33
--- /dev/null
+++ b/docs/deployment/UPDATE-ROLLBACK.md
@@ -0,0 +1,9 @@
+# Update and rollback
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07
+
+Before update: stop new sales, ensure no payment/print/invoice operation is in progress, confirm disk space, record app/schema version, and create plus validate a backup. Apply only a signed artifact from the approved channel.
+
+US-21 introduces no database schema change. After update verify login, open shift, latest paid order/report, one file-preview device test, correlation persistence after restart, diagnostic export redaction and backup creation. Existing device profiles remain unchanged.
+
+Rollback only to an app version explicitly compatible with schema 1 and restore neither database nor app data blindly. If install or startup is interrupted, preserve app data and logs, stop sales, and escalate. The rollback decision owner and deadline must be recorded in the go-live checklist. Pilot/stable channel automation is not currently supported and remains a release limitation.

diff --git a/docs/support/DIAGNOSTIC-BUNDLE.md b/docs/support/DIAGNOSTIC-BUNDLE.md
new file mode 100644
index 0000000..453b274
--- /dev/null
+++ b/docs/support/DIAGNOSTIC-BUNDLE.md
@@ -0,0 +1,20 @@
+# Diagnostic bundle
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Support · **Last verified:** 2026-09-07
+
+## Create and inspect
+
+1. Sign in with `SettingsManage` and open **Kiểm tra thiết bị**.
+2. Reproduce one bounded test and copy its 12-character correlation ID.
+3. Select **Xuất gói chẩn đoán** and save the ZIP to an approved temporary location.
+4. Before sending, inspect `manifest.json`, `system.json`, `configuration.json`, `recent-probes.json` and `logs/`.
+5. Confirm it contains build/schema/OS, masked adapter configuration, correlated results and retained logs only.
+6. Delete the transmitted local copy after the support case closes according to shop policy.
+
+## Redaction contract
+
+The exporter uses an allowlist; it does not serialize settings objects or exceptions. It excludes database contents, orders, payments, customer identity/contact, seller address/tax/phone, invoice secret references, QR accounts, usernames, device hostnames/IPs and raw endpoints. Configured endpoints appear only as `***:<port>`.
+
+Logs retain at most five files, rotate at 256 KiB and expire after 14 days during the next append. Each line is one JSON probe result with kind, safe status/message, correlation ID, start time and duration.
+
+If inspection finds restricted data, **do not send the bundle**. Delete it, preserve only the correlation ID, and escalate as a privacy incident.

diff --git a/docs/support/RUNBOOKS.md b/docs/support/RUNBOOKS.md
new file mode 100644
index 0000000..dcfb58b
--- /dev/null
+++ b/docs/support/RUNBOOKS.md
@@ -0,0 +1,29 @@
+# Support runbooks
+
+**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Support · **Last verified:** 2026-09-07
+
+For every incident record app version, device model, safe status, time and correlation ID. Never request a database, password, token, customer contact, tax details or private endpoint through an unsecured channel.
+
+## Receipt or label does not print
+
+**Impact:** sale may be paid while physical output is uncertain. **Safe checks:** confirm the paid order exists, paper/media, power, cable/network and exact saved profile; run one marked test. **Do not:** repeat payment or repeatedly print without checking output. If status is timeout/unknown, inspect the device queue before one controlled retry. Stop after two uncertain attempts; export a redacted bundle and escalate. Confirm recovery with one test and one supervised reprint.
+
+## Cash drawer does not open
+
+Confirm an authorized user and open shift, adapter/wiring and printer power. Run **Thử mở két** once. Never force the drawer or fabricate a payment. If `Chưa cấu hình`, deployment must configure a supported adapter; if uncertain after one retry, escalate. Confirm physical motion and record the model/configuration.
+
+## Network endpoint unavailable
+
+Confirm approved hostname/IP and port without copying them into tickets. Test once, check local network/firewall/device power, then retry once. A successful TCP connection proves reachability only—not printer output or provider success. Stop if changing firewall/routing would be required and escalate to the authorized administrator.
+
+## Payment or invoice Pending/Unknown
+
+Do not charge or issue again. Search the provider/device using the existing safe reference, then use the product status/recovery flow. Escalate if state remains unknown; include correlation/reference only as allowed, never credentials.
+
+## Crash, power loss, database/migration/restore or disk failure
+
+Stop new sales if state is uncertain. Preserve the data directory, confirm free disk, and use the backup/restore guide. Do not delete SQLite journals, downgrade the schema blindly or replace the live database with an unvalidated copy. Escalate with app/schema version and redacted diagnostics. After recovery, verify login, shift, latest paid order, reports and backup.
+
+## End-of-shift discrepancy
+
+Do not rewrite paid orders or ledger entries. Recount cash, inspect authorized immutable movements and record the approved correction/reason. Escalate unresolved differences to the manager and confirm the close-shift report afterward.

diff --git a/docs/testing/features/US-21-HARDWARE-SUPPORT.md b/docs/testing/features/US-21-HARDWARE-SUPPORT.md
new file mode 100644
index 0000000..9ffbb4a
--- /dev/null
+++ b/docs/testing/features/US-21-HARDWARE-SUPPORT.md
@@ -0,0 +1,37 @@
+# US-21 manual feature test — hardware support and diagnostics
+
+**Capability:** US-21 · **App:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment QA · **Last verified:** 2026-09-07
+
+**Scope:** protected receipt/label/drawer/network tests, correlation logs, retention and redacted export. **Out of scope:** declaring any untested physical model certified or adding new drivers.
+
+## Preconditions and test data
+
+Use Windows with WebView runtime, a clean test database/profile, administrator and cashier accounts, an open test shift, approved test devices and non-production endpoints. Use only synthetic names and no real token, tax/customer contact or private screenshot.
+
+## Tests
+
+1. **Happy path:** as administrator, open **Kiểm tra thiết bị**. Test file-preview receipt and enabled file-preview label; verify marked output, success, duration and unique correlation IDs. For each onsite device, verify physical output/motion against `HARDWARE-COMPATIBILITY.md`.
+2. **Invalid/boundary:** submit empty/invalid host and ports `0`, `65536`, and nonnumeric text. Expect a safe error, no endpoint in result/log and no order/payment change.
+3. **Unavailable/retry:** disconnect each device or use a controlled unavailable endpoint. Expect failure/timeout within five seconds. Restore it and retry once; expect a new correlation ID and successful recovery where hardware supports it.
+4. **Disabled/unsupported:** disable labels and use the unconfigured drawer adapter. Expect `Chưa cấu hình`, never false success.
+5. **Permission denial:** sign in as cashier without `SettingsManage`; the navigation link is absent and direct `/hardware-support` navigation redirects to access denied. No artifact or device call occurs.
+6. **Persistence:** produce results, restart the app, return to the page and verify retained correlation rows.
+7. **Export/privacy:** seed synthetic sentinel values in seller phone, invoice secret and endpoint. Export the ZIP and inspect every entry; none may appear. Verify manifest hashes/lengths, version/schema, masked configuration and relevant correlation IDs.
+8. **Retention:** exceed 256 KiB and five files or age files beyond 14 days in a test profile; run another probe and verify rotation/deletion while current evidence remains.
+9. **Narrow viewport:** at 390 × 844 verify headings, labels, buttons, results and certification warning remain readable without horizontal clipping.
+10. **Downstream effects/cleanup:** verify order/payment/report/cash/stock/loyalty/invoice counts are unchanged. Remove test output, exported ZIP and test profile after evidence is retained safely.
+
+## Automated mapping
+
+- `tests/Pos.Core.Tests/HardwareSupportTests.cs`: success/configuration failure, no financial mutation, timeout/retry/restart, rotation/export redaction, permission boundary.
+- `tests/Pos.App.Tests/AccessibilityAuditTests.cs`: static accessibility and shared controls.
+- `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs`: real WebView actions, restart state, export and narrow layout.
+- Command/evidence: focused tests listed in the implementation spec; latest TRX is `tests/Pos.E2E.Tests/TestResults/us21-hardware-support.trx` after execution.
+
+## Manual/hardware evidence
+
+Not yet executed on physical hardware. Tester/date/models/results: **Pending**. Until signed evidence is attached, all physical models remain `Not certified`; US-21 cannot be used as a physical-device GA sign-off.
+
+## Operational impact
+
+Receipt/label tests create marked preview/device output only. There is no order, payment, report, cash ledger, stock, loyalty, invoice, backup format or database schema mutation. Deployment gains a protected route and local redacted logs. Update/rollback and backup payload compatibility are unchanged.

diff --git a/docs/user/MANAGER-GUIDE.md b/docs/user/MANAGER-GUIDE.md
new file mode 100644
index 0000000..14e8fc3
--- /dev/null
+++ b/docs/user/MANAGER-GUIDE.md
@@ -0,0 +1,15 @@
+# Manager guide — device checks
+
+**Applies to:** development build after `7337bbc` · **Owner:** Product Operations · **Last reviewed:** 2026-09-07
+
+Users with `SettingsManage` can open **Kiểm tra thiết bị** from navigation.
+
+- **In thử hóa đơn / In thử tem:** produces clearly marked test output and never creates a sale.
+- **Thử mở két:** requires an open shift. `Chưa cấu hình` means deployment action is required; it is not success.
+- **Kiểm tra mạng:** enter the approved hostname/IP and port. The value is not saved or included in diagnostics. TCP success proves reachability only.
+- Each result has a correlation ID. Give that ID—not customer data or credentials—to support.
+- **Xuất gói chẩn đoán:** creates a redacted ZIP. Inspect it before transferring and delete the temporary copy when the case closes.
+
+Retry a failed/timeout test once after checking power, media, cable and approved network settings. Do not repeat payments, repeatedly print uncertain jobs, change firewall rules, or force a drawer. Escalate after the controlled retry using `docs/support/RUNBOOKS.md`.
+
+A software success or file preview does not certify hardware. Physical devices remain `Not certified` until the deployment checklist is signed.

diff --git a/src/Pos.App/Components/Pages/HardwareSupport.razor b/src/Pos.App/Components/Pages/HardwareSupport.razor
new file mode 100644
index 0000000..fe72d5e
--- /dev/null
+++ b/src/Pos.App/Components/Pages/HardwareSupport.razor
@@ -0,0 +1,164 @@
+@page "/hardware-support"
+@attribute [RequirePermission(PosPermission.SettingsManage)]
+@inject IHardwareSupportService SupportService
+@inject IJSRuntime JS
+
+<div class="flex h-full flex-col bg-background text-foreground">
+    <header class="shrink-0 border-b border-border bg-card px-4 py-5 sm:px-6">
+        <div class="mx-auto flex max-w-6xl flex-col justify-between gap-3 sm:flex-row sm:items-end">
+            <div>
+                <Badge Variant="outline" Class="mb-2 w-fit"><Icon Name="stethoscope" /> Triển khai &amp; hỗ trợ</Badge>
+                <h1 class="font-display text-2xl font-bold tracking-tight sm:text-3xl">Kiểm tra thiết bị</h1>
+                <p class="mt-1 text-sm text-muted-foreground">Kiểm tra có thời hạn, nhật ký theo mã đối chiếu và gói chẩn đoán đã che dữ liệu nhạy cảm.</p>
+            </div>
+            <Button Variant="outline" OnClick="ExportAsync" Disabled="@_busy"><Icon Name="download" />Xuất gói chẩn đoán</Button>
+        </div>
+    </header>
+
+    <main class="min-h-0 flex-1 overflow-y-auto px-4 py-5 sm:px-6">
+        <div class="mx-auto grid max-w-6xl gap-3 lg:grid-cols-2">
+            @if (_message is not null)
+            {
+                <Alert Variant="@(_error ? "destructive" : "default")" Class="lg:col-span-2"><AlertDescription>@_message</AlertDescription></Alert>
+            }
+
+            <Card Size="sm" Class="gap-0 shadow-none">
+                <CardHeader Class="border-b border-border"><CardTitle>Máy in hóa đơn</CardTitle><CardDescription>Tạo bản in kiểm tra, không tạo order hoặc payment.</CardDescription></CardHeader>
+                <CardContent Class="pt-4"><p class="text-sm text-muted-foreground">Dùng cấu hình máy in hóa đơn hiện tại. File preview chỉ xác nhận luồng phần mềm, không chứng nhận máy thật.</p></CardContent>
+                <CardFooter Class="justify-end border-t pt-3"><Button OnClick="@(() => ProbeAsync(HardwareProbeKind.ReceiptPrinter))" Disabled="@_busy"><Icon Name="printer" />In thử hóa đơn</Button></CardFooter>
+            </Card>
+
+            <Card Size="sm" Class="gap-0 shadow-none">
+                <CardHeader Class="border-b border-border"><CardTitle>Máy in tem</CardTitle><CardDescription>Gửi một tem đánh dấu rõ là dữ liệu kiểm tra.</CardDescription></CardHeader>
+                <CardContent Class="pt-4"><p class="text-sm text-muted-foreground">Cấu hình phải được bật tại Cài đặt. Kết nối TCP tự dừng sau 5 giây.</p></CardContent>
+                <CardFooter Class="justify-end border-t pt-3"><Button OnClick="@(() => ProbeAsync(HardwareProbeKind.LabelPrinter))" Disabled="@_busy"><Icon Name="tag" />In thử tem</Button></CardFooter>
+            </Card>
+
+            <Card Size="sm" Class="gap-0 shadow-none">
+                <CardHeader Class="border-b border-border"><CardTitle>Két tiền</CardTitle><CardDescription>Yêu cầu quyền quản lý và một ca đang mở.</CardDescription></CardHeader>
+                <CardContent Class="pt-4"><p class="text-sm text-muted-foreground">Adapter chưa cấu hình sẽ trả về trạng thái rõ ràng thay vì giả lập thành công.</p></CardContent>
+                <CardFooter Class="justify-end border-t pt-3"><Button OnClick="@(() => ProbeAsync(HardwareProbeKind.CashDrawer))" Disabled="@_busy"><Icon Name="archive-restore" />Thử mở két</Button></CardFooter>
+            </Card>
+
+            <Card Size="sm" Class="gap-0 shadow-none">
+                <CardHeader Class="border-b border-border"><CardTitle>Điểm mạng TCP</CardTitle><CardDescription>Chỉ kiểm tra khả năng kết nối; địa chỉ không được ghi vào log hoặc bundle.</CardDescription></CardHeader>
+                <CardContent Class="grid gap-3 pt-4 sm:grid-cols-[1fr_8rem]">
+                    <Field><FieldLabel For="support-network-host">Tên máy / IP</FieldLabel><Input id="support-network-host" @bind-Value="_host" Placeholder="printer.local" /></Field>
+                    <Field><FieldLabel For="support-network-port">Cổng</FieldLabel><Input id="support-network-port" type="number" min="1" max="65535" @bind-Value="_port" /></Field>
+                </CardContent>
+                <CardFooter Class="justify-end border-t pt-3"><Button OnClick="TestNetworkAsync" Disabled="@_busy"><Icon Name="wifi" />Kiểm tra mạng</Button></CardFooter>
+            </Card>
+
+            <Card Size="sm" Class="gap-0 shadow-none lg:col-span-2">
+                <CardHeader Class="border-b border-border"><CardTitle>Kết quả gần đây</CardTitle><CardDescription>Mã đối chiếu liên kết kết quả trên màn hình với nhật ký hỗ trợ đã xoay vòng.</CardDescription></CardHeader>
+                <CardContent Class="pt-4">
+                    @if (_results.Count == 0)
+                    {
+                        <p class="text-sm text-muted-foreground">Chưa có lần kiểm tra nào.</p>
+                    }
+                    else
+                    {
+                        <div class="space-y-2" aria-label="Kết quả kiểm tra thiết bị">
+                            @foreach (var result in _results)
+                            {
+                                <div class="flex flex-col justify-between gap-2 rounded-md border border-border px-3 py-2 text-sm sm:flex-row sm:items-center">
+                                    <div><strong>@KindLabel(result.Kind)</strong><p class="text-xs text-muted-foreground">@result.Message</p></div>
+                                    <div class="flex items-center gap-2"><Badge Variant="outline">@StatusLabel(result.Status)</Badge><code class="text-xs">@result.CorrelationId</code><span class="text-xs text-muted-foreground">@result.DurationMilliseconds ms</span></div>
+                                </div>
+                            }
+                        </div>
+                    }
+                </CardContent>
+            </Card>
+
+            <Alert Class="lg:col-span-2"><AlertDescription>Model chưa có biên bản kiểm thử vật lý phải giữ trạng thái <strong>Not certified</strong>. Hoàn tất checklist go-live trước khi bàn giao cửa hàng.</AlertDescription></Alert>
+        </div>
+    </main>
+</div>
+
+@code {
+    private bool _busy;
+    private bool _error;
+    private string? _message;
+    private string _host = "";
+    private string _port = "9100";
+    private IReadOnlyList<HardwareProbeResult> _results = [];
+
+    protected override async Task OnInitializedAsync() => _results = await SupportService.RecentResultsAsync();
+
+    private async Task ProbeAsync(HardwareProbeKind kind)
+    {
+        await RunAsync(async () => kind switch
+        {
+            HardwareProbeKind.ReceiptPrinter => await SupportService.TestReceiptPrinterAsync(),
+            HardwareProbeKind.LabelPrinter => await SupportService.TestLabelPrinterAsync(),
+            _ => await SupportService.TestCashDrawerAsync()
+        });
+    }
+
+    private async Task TestNetworkAsync()
+    {
+        if (!int.TryParse(_port, out var port))
+        {
+            _error = true;
+            _message = "Cổng kiểm tra phải là số từ 1 đến 65535.";
+            return;
+        }
+        await RunAsync(() => SupportService.TestNetworkEndpointAsync(new NetworkEndpoint(_host, port)));
+    }
+
+    private async Task RunAsync(Func<Task<HardwareProbeResult>> action)
+    {
+        if (_busy) return;
+        _busy = true;
+        try
+        {
+            var result = await action();
+            _error = !result.Success;
+            _message = $"{result.Message} Mã đối chiếu: {result.CorrelationId}.";
+            _results = await SupportService.RecentResultsAsync();
+        }
+        catch (Exception ex)
+        {
+            _error = true;
+            _message = ex is UnauthorizedAccessException ? ex.Message : "Không thể thực hiện kiểm tra. Hãy thử lại hoặc liên hệ hỗ trợ.";
+        }
+        finally { _busy = false; }
+    }
+
+    private async Task ExportAsync()
+    {
+        if (_busy) return;
+        _busy = true;
+        try
+        {
+            var bundle = await SupportService.ExportDiagnosticsAsync();
+            await JS.InvokeVoidAsync("pos.downloadBase64", bundle.FileName, Convert.ToBase64String(bundle.Content), "application/zip");
+            _error = false;
+            _message = "Đã tạo gói chẩn đoán đã che dữ liệu nhạy cảm.";
+        }
+        catch (Exception ex)
+        {
+            _error = true;
+            _message = ex is UnauthorizedAccessException ? ex.Message : "Không thể tạo gói chẩn đoán.";
+        }
+        finally { _busy = false; }
+    }
+
+    private static string KindLabel(HardwareProbeKind kind) => kind switch
+    {
+        HardwareProbeKind.ReceiptPrinter => "Máy in hóa đơn",
+        HardwareProbeKind.LabelPrinter => "Máy in tem",
+        HardwareProbeKind.CashDrawer => "Két tiền",
+        _ => "Điểm mạng TCP"
+    };
+
+    private static string StatusLabel(HardwareProbeStatus status) => status switch
+    {
+        HardwareProbeStatus.Succeeded => "Thành công",
+        HardwareProbeStatus.NotConfigured => "Chưa cấu hình",
+        HardwareProbeStatus.TimedOut => "Hết thời gian",
+        HardwareProbeStatus.Unsupported => "Không hỗ trợ",
+        _ => "Thất bại"
+    };
+}

diff --git a/src/Pos.Core/HardwareSupport.cs b/src/Pos.Core/HardwareSupport.cs
new file mode 100644
index 0000000..6e3a75e
--- /dev/null
+++ b/src/Pos.Core/HardwareSupport.cs
@@ -0,0 +1,42 @@
+namespace Pos.Core;
+
+public enum HardwareProbeKind { ReceiptPrinter, LabelPrinter, CashDrawer, NetworkEndpoint }
+public enum HardwareProbeStatus { Succeeded, Failed, NotConfigured, TimedOut, Unsupported }
+
+public sealed record NetworkEndpoint(string Host, int Port)
+{
+    public NetworkEndpoint Validate()
+    {
+        if (Uri.CheckHostName(Host.Trim()) == UriHostNameType.Unknown || Port is < 1 or > 65535)
+            throw new InvalidOperationException("Địa chỉ hoặc cổng kiểm tra không hợp lệ.");
+        return this with { Host = Host.Trim() };
+    }
+}
+
+public sealed record HardwareProbeResult(
+    HardwareProbeKind Kind,
+    HardwareProbeStatus Status,
+    string Message,
+    string CorrelationId,
+    DateTimeOffset StartedAt,
+    long DurationMilliseconds)
+{
+    public bool Success => Status == HardwareProbeStatus.Succeeded;
+}
+
+public sealed record DiagnosticBundle(string FileName, byte[] Content);
+
+public interface IHardwareSupportService
+{
+    Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default);
+    Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default);
+    Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default);
+    Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default);
+    Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default);
+    Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default);
+}
+
+public interface INetworkEndpointProbe
+{
+    Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default);
+}

diff --git a/src/Pos.Data/LocalHardwareSupportService.cs b/src/Pos.Data/LocalHardwareSupportService.cs
new file mode 100644
index 0000000..a2f5f46
--- /dev/null
+++ b/src/Pos.Data/LocalHardwareSupportService.cs
@@ -0,0 +1,230 @@
+using System.Diagnostics;
+using System.IO.Compression;
+using System.Net.Sockets;
+using System.Reflection;
+using System.Runtime.InteropServices;
+using System.Security.Cryptography;
+using System.Text;
+using System.Text.Json;
+using Pos.Core;
+
+namespace Pos.Data;
+
+public sealed class TcpNetworkEndpointProbe : INetworkEndpointProbe
+{
+    public async Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default)
+    {
+        endpoint = endpoint.Validate();
+        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
+        linked.CancelAfter(timeout);
+        using var client = new TcpClient();
+        await client.ConnectAsync(endpoint.Host, endpoint.Port, linked.Token);
+    }
+}
+
+public sealed class LocalHardwareSupportService : IHardwareSupportService
+{
+    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
+    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
+    private readonly string _logDirectory;
+    private readonly ISettingsStore _settings;
+    private readonly IReceiptPrinter _receiptPrinter;
+    private readonly ICupLabelPrinter _labelPrinter;
+    private readonly ICashDrawer _cashDrawer;
+    private readonly INetworkEndpointProbe _network;
+    private readonly AuthSession _auth;
+    private readonly SemaphoreSlim _logGate = new(1, 1);
+
+    public LocalHardwareSupportService(string dataDirectory, ISettingsStore settings, IReceiptPrinter receiptPrinter,
+        ICupLabelPrinter labelPrinter, ICashDrawer cashDrawer, INetworkEndpointProbe network, AuthSession auth)
+    {
+        _logDirectory = Path.Combine(dataDirectory, "logs", "support");
+        _settings = settings;
+        _receiptPrinter = receiptPrinter;
+        _labelPrinter = labelPrinter;
+        _cashDrawer = cashDrawer;
+        _network = network;
+        _auth = auth;
+    }
+
+    public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
+        HardwareProbeKind.ReceiptPrinter,
+        async token =>
+        {
+            var settings = await _settings.GetReceiptInvoiceSettingsAsync();
+            if (settings.Printer.AdapterType != PrinterAdapterType.FilePreview && _receiptPrinter is FilePreviewReceiptPrinter)
+                return (HardwareProbeStatus.Unsupported, "Adapter máy in hóa đơn đã chọn chưa có transport runtime tương ứng.");
+            var now = DateTimeOffset.Now;
+            var snapshot = new ReceiptSnapshot("TEST-THIET-BI", now, new SellerSnapshot("Beans & Bills"), "Hỗ trợ", "", [],
+                0m, 0m, 0m, 0m, [], 0m, [new ReceiptPaymentLine("In thử", 0m)], settings.Footer,
+                settings.Printer.PaperWidth, Note: "Bản in kiểm tra thiết bị; không phải hóa đơn bán hàng.");
+            var job = new PrintJob("probe-" + Guid.NewGuid().ToString("N"), snapshot.OrderCode,
+                "probe:" + Guid.NewGuid().ToString("N"), PrintJobReason.Test, PrintJobState.Queued, 1, now, now);
+            var result = await _receiptPrinter.SendAsync(job, snapshot, settings.Printer, token);
+            return result.State == PrintJobState.Printed
+                ? (HardwareProbeStatus.Succeeded, "Máy in hóa đơn đã nhận bản in kiểm tra.")
+                : (HardwareProbeStatus.Failed, "Máy in hóa đơn chưa xác nhận bản in.");
+        }, cancellationToken);
+
+    public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
+        HardwareProbeKind.LabelPrinter,
+        async token =>
+        {
+            var settings = await _settings.GetLabelPrinterSettingsAsync();
+            if (!settings.Enabled)
+                return (HardwareProbeStatus.NotConfigured, "Máy in tem đang tắt hoặc chưa được cấu hình.");
+            var now = DateTimeOffset.Now;
+            await _labelPrinter.PrintAsync([new CupLabel("TEST-THIET-BI", 1, 1, "Tem kiểm tra", 1, [], "Không phải đơn hàng", "Mang đi", now)], settings, token);
+            return (HardwareProbeStatus.Succeeded, "Máy in tem đã nhận tem kiểm tra.");
+        }, cancellationToken);
+
+    public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => RunAsync(
+        HardwareProbeKind.CashDrawer,
+        async token =>
+        {
+            if (_auth.User is null || _auth.WorkSession is null)
+                return (HardwareProbeStatus.NotConfigured, "Cần đăng nhập và mở ca trước khi thử két tiền.");
+            var result = await _cashDrawer.OpenAsync("", _auth.User.Id, _auth.WorkSession.Id, CashDrawerReason.Test, token);
+            return result.Success
+                ? (HardwareProbeStatus.Succeeded, "Két tiền đã nhận lệnh mở thử.")
+                : (result.Code == "NOT_CONFIGURED" ? HardwareProbeStatus.NotConfigured : HardwareProbeStatus.Failed,
+                    result.Code == "NOT_CONFIGURED" ? "Két tiền chưa được cấu hình." : "Két tiền chưa xác nhận lệnh mở.");
+        }, cancellationToken);
+
+    public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => RunAsync(
+        HardwareProbeKind.NetworkEndpoint,
+        async token =>
+        {
+            await _network.ConnectAsync(endpoint.Validate(), ProbeTimeout, token);
+            return (HardwareProbeStatus.Succeeded, "Điểm mạng đã chấp nhận kết nối TCP.");
+        }, cancellationToken);
+
+    public async Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default)
+    {
+        if (!Directory.Exists(_logDirectory)) return [];
+        var results = new List<HardwareProbeResult>();
+        foreach (var path in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc))
+        {
+            foreach (var line in (await File.ReadAllLinesAsync(path, cancellationToken)).Reverse())
+            {
+                try
+                {
+                    var result = JsonSerializer.Deserialize<HardwareProbeResult>(line, JsonOptions);
+                    if (result is not null) results.Add(result);
+                }
+                catch (JsonException) { }
+                if (results.Count == 20) return results;
+            }
+        }
+        return results;
+    }
+
+    public async Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default)
+    {
+        var receipt = await _settings.GetReceiptInvoiceSettingsAsync();
+        var label = await _settings.GetLabelPrinterSettingsAsync();
+        var files = new Dictionary<string, byte[]>
+        {
+            ["system.json"] = Json(new
+            {
+                appVersion = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
+                    ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown",
+                schemaVersion = LocalDataProtectionService.CurrentSchemaVersion,
+                os = RuntimeInformation.OSDescription,
+                architecture = RuntimeInformation.ProcessArchitecture.ToString(),
+                exportedAt = DateTimeOffset.Now
+            }),
+            ["configuration.json"] = Json(new
+            {
+                receiptPrinter = new { adapter = receipt.Printer.AdapterType.ToString(), receipt.Printer.PaperWidth, receipt.Printer.Copies, receipt.Printer.AutoPrint, receipt.Printer.OpenCashDrawer },
+                labelPrinter = new { label.Enabled, transport = label.Transport.ToString(), label.Copies, label.WidthMm, label.HeightMm, endpoint = MaskEndpoint(label.Host, label.Port) },
+                cashDrawer = new { adapter = "Runtime adapter; verify status with a bounded probe" }
+            }),
+            ["recent-probes.json"] = Json(await RecentResultsAsync(cancellationToken))
+        };
+
+        if (Directory.Exists(_logDirectory))
+            foreach (var path in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc).Take(5))
+                files["logs/" + Path.GetFileName(path)] = await File.ReadAllBytesAsync(path, cancellationToken);
+
+        files["manifest.json"] = Json(new
+        {
+            formatVersion = 1,
+            redaction = "allowlist-v1",
+            files = files.Select(x => new { path = x.Key, sha256 = Convert.ToHexString(SHA256.HashData(x.Value)).ToLowerInvariant(), length = x.Value.Length }).ToArray()
+        });
+
+        await using var output = new MemoryStream();
+        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
+            foreach (var file in files)
+            {
+                var entry = archive.CreateEntry(file.Key, CompressionLevel.SmallestSize);
+                await using var stream = entry.Open();
+                await stream.WriteAsync(file.Value, cancellationToken);
+            }
+        return new DiagnosticBundle($"beans-bills-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip", output.ToArray());
+    }
+
+    private async Task<HardwareProbeResult> RunAsync(HardwareProbeKind kind,
+        Func<CancellationToken, Task<(HardwareProbeStatus Status, string Message)>> operation,
+        CancellationToken cancellationToken)
+    {
+        var started = DateTimeOffset.Now;
+        var stopwatch = Stopwatch.StartNew();
+        var correlationId = Guid.NewGuid().ToString("N")[..12];
+        HardwareProbeStatus status;
+        string message;
+        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
+        linked.CancelAfter(ProbeTimeout);
+        try
+        {
+            (status, message) = await operation(linked.Token);
+        }
+        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
+        {
+            status = HardwareProbeStatus.TimedOut;
+            message = "Thiết bị không phản hồi trong 5 giây.";
+        }
+        catch (NotSupportedException)
+        {
+            status = HardwareProbeStatus.Unsupported;
+            message = "Adapter hiện tại không hỗ trợ thao tác kiểm tra này.";
+        }
+        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException or ArgumentException)
+        {
+            status = HardwareProbeStatus.Failed;
+            message = "Không thể hoàn tất kiểm tra thiết bị.";
+        }
+        var result = new HardwareProbeResult(kind, status, message, correlationId, started, stopwatch.ElapsedMilliseconds);
+        await AppendLogAsync(result, cancellationToken);
+        return result;
+    }
+
+    private async Task AppendLogAsync(HardwareProbeResult result, CancellationToken cancellationToken)
+    {
+        await _logGate.WaitAsync(cancellationToken);
+        try
+        {
+            Directory.CreateDirectory(_logDirectory);
+            RotateLogs();
+            await File.AppendAllTextAsync(Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log"),
+                JsonSerializer.Serialize(result) + Environment.NewLine, Encoding.UTF8, cancellationToken);
+        }
+        finally { _logGate.Release(); }
+    }
+
+    private void RotateLogs()
+    {
+        var current = Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log");
+        if (File.Exists(current) && new FileInfo(current).Length >= 256 * 1024)
+            File.Move(current, Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd-HHmmssfff}.log"));
+        var cutoff = DateTime.UtcNow.AddDays(-14);
+        foreach (var old in Directory.GetFiles(_logDirectory, "support-*.log").Where(path => File.GetLastWriteTimeUtc(path) < cutoff))
+            File.Delete(old);
+        foreach (var excess in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc).Skip(5))
+            File.Delete(excess);
+    }
+
+    private static byte[] Json<T>(T value) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
+    private static string MaskEndpoint(string host, int port) => string.IsNullOrWhiteSpace(host) ? "Not configured" : $"***:{port}";
+}

diff --git a/tests/Pos.Core.Tests/HardwareSupportTests.cs b/tests/Pos.Core.Tests/HardwareSupportTests.cs
new file mode 100644
index 0000000..4b3ad2c
--- /dev/null
+++ b/tests/Pos.Core.Tests/HardwareSupportTests.cs
@@ -0,0 +1,189 @@
+using System.IO.Compression;
+using System.Text;
+using Pos.Core;
+using Pos.Data;
+
+namespace Pos.Core.Tests;
+
+public sealed class HardwareSupportTests
+{
+    [Fact]
+    public async Task Probes_report_success_or_configuration_failure_without_order_mutation()
+    {
+        using var context = await Context.CreateAsync();
+        var service = context.Service(new SuccessfulNetworkProbe());
+
+        var receipt = await service.TestReceiptPrinterAsync();
+        var label = await service.TestLabelPrinterAsync();
+        var drawer = await service.TestCashDrawerAsync();
+        var network = await service.TestNetworkEndpointAsync(new NetworkEndpoint("localhost", 9100));
+
+        Assert.Equal(HardwareProbeStatus.Succeeded, receipt.Status);
+        Assert.Equal(HardwareProbeStatus.NotConfigured, label.Status);
+        Assert.Equal(HardwareProbeStatus.NotConfigured, drawer.Status);
+        Assert.Equal(HardwareProbeStatus.Succeeded, network.Status);
+        Assert.All(new[] { receipt, label, drawer, network }, result => Assert.Equal(12, result.CorrelationId.Length));
+        Assert.Equal(1, context.Receipt.Calls);
+        Assert.Equal(0, context.Label.Calls);
+        Assert.Empty(await new SqliteOrderStore(context.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
+    }
+
+    [Fact]
+    public async Task Timeout_is_safe_retryable_and_persisted_across_service_restart()
+    {
+        using var context = await Context.CreateAsync();
+        var first = context.Service(new CancelledNetworkProbe());
+        var timedOut = await first.TestNetworkEndpointAsync(new NetworkEndpoint("test.invalid", 9100));
+        var retried = await first.TestNetworkEndpointAsync(new NetworkEndpoint("test.invalid", 9100));
+
+        Assert.Equal(HardwareProbeStatus.TimedOut, timedOut.Status);
+        Assert.Equal(HardwareProbeStatus.TimedOut, retried.Status);
+        Assert.NotEqual(timedOut.CorrelationId, retried.CorrelationId);
+
+        var restarted = context.Service(new SuccessfulNetworkProbe());
+        var recent = await restarted.RecentResultsAsync();
+        Assert.Contains(recent, result => result.CorrelationId == timedOut.CorrelationId);
+        Assert.Contains(recent, result => result.CorrelationId == retried.CorrelationId);
+    }
+
+    [Fact]
+    public async Task Diagnostic_bundle_is_allowlisted_redacted_and_rotates_old_logs()
+    {
+        using var context = await Context.CreateAsync("REAL-SECRET-DO-NOT-EXPORT", "0909123456");
+        var logDirectory = Path.Combine(context.Directory, "logs", "support");
+        Directory.CreateDirectory(logDirectory);
+        for (var index = 0; index < 7; index++)
+        {
+            var path = Path.Combine(logDirectory, $"support-2020010{index + 1}.log");
+            await File.WriteAllTextAsync(path, "old");
+            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-30 - index));
+        }
+        var oversized = Path.Combine(logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log");
+        await File.WriteAllTextAsync(oversized, new string('x', 256 * 1024));
+        var service = context.Service(new SuccessfulNetworkProbe());
+        var result = await service.TestReceiptPrinterAsync();
+        var bundle = await service.ExportDiagnosticsAsync();
+
+        var retainedLogs = Directory.GetFiles(logDirectory, "support-*.log");
+        Assert.True(retainedLogs.Length <= 5);
+        Assert.Contains(retainedLogs, path => new FileInfo(path).Length >= 256 * 1024);
+        using var archive = new ZipArchive(new MemoryStream(bundle.Content), ZipArchiveMode.Read);
+        Assert.NotNull(archive.GetEntry("manifest.json"));
+        Assert.NotNull(archive.GetEntry("system.json"));
+        Assert.NotNull(archive.GetEntry("configuration.json"));
+        Assert.NotNull(archive.GetEntry("recent-probes.json"));
+        var allText = string.Join("\n", archive.Entries.Select(ReadText));
+        Assert.DoesNotContain("REAL-SECRET-DO-NOT-EXPORT", allText);
+        Assert.DoesNotContain("0909123456", allText);
+        Assert.DoesNotContain("test.invalid", allText);
+        Assert.Contains(result.CorrelationId, allText);
+        Assert.Contains("***:9100", allText);
+    }
+
+    [Fact]
+    public async Task Unauthorized_wrapper_blocks_probes_and_exports_before_io()
+    {
+        using var context = await Context.CreateAsync(authenticate: false);
+        var inner = context.Service(new SuccessfulNetworkProbe());
+        var service = new AuthorizedHardwareSupportService(inner, context.Auth);
+
+        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TestReceiptPrinterAsync());
+        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportDiagnosticsAsync());
+        Assert.Equal(0, context.Receipt.Calls);
+        Assert.False(Directory.Exists(Path.Combine(context.Directory, "logs", "support")));
+    }
+
+    private static string ReadText(ZipArchiveEntry entry)
+    {
+        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
+        return reader.ReadToEnd();
+    }
+
+    private sealed class Context : IDisposable
+    {
+        public required string Directory { get; init; }
+        public required string DatabasePath { get; init; }
+        public required AuthSession Auth { get; init; }
+        public required TestSettings Settings { get; init; }
+        public TestReceiptPrinter Receipt { get; } = new();
+        public TestLabelPrinter Label { get; } = new();
+
+        public static async Task<Context> CreateAsync(string secret = "", string phone = "", bool authenticate = true)
+        {
+            var directory = Path.Combine(Path.GetTempPath(), "pos-hardware-support-" + Guid.NewGuid().ToString("N"));
+            DirectoryInfo _ = System.IO.Directory.CreateDirectory(directory);
+            var database = Path.Combine(directory, "pos.db3");
+            var users = new SqliteUserStore(database);
+            var sessions = new SqliteWorkSessionStore(database);
+            var auth = new AuthSession(users, sessions, new Pbkdf2PasswordHasher());
+            if (authenticate)
+            {
+                Assert.True((await auth.SetupAdministratorAsync("Admin", "administrator", "StrongPass!1")).Success);
+                Assert.True((await auth.LoginAsync("administrator", "StrongPass!1")).Success);
+                Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 100_000)).Success);
+            }
+            return new Context
+            {
+                Directory = directory,
+                DatabasePath = database,
+                Auth = auth,
+                Settings = new TestSettings(secret, phone)
+            };
+        }
+
+        public LocalHardwareSupportService Service(INetworkEndpointProbe network) =>
+            new(Directory, Settings, Receipt, Label, new DisabledCashDrawer(), network, Auth);
+
+        public void Dispose()
+        {
+            try { System.IO.Directory.Delete(Directory, true); } catch { }
+        }
+    }
+
+    private sealed class TestSettings(string secret, string phone) : ISettingsStore
+    {
+        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
+        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
+        public Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync() => Task.FromResult(
+            ReceiptInvoiceSettings.Default with
+            {
+                Seller = new SellerSnapshot("Test", Phone: phone),
+                Invoice = new EInvoiceConfiguration(SecretReference: secret),
+                Printer = new PrinterProfile(AdapterType: PrinterAdapterType.FilePreview)
+            });
+        public Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync() => Task.FromResult(
+            new LabelPrinterSettings(false, "SECRET DEVICE", Host: "test.invalid", Port: 9100));
+    }
+
+    private sealed class TestReceiptPrinter : IReceiptPrinter
+    {
+        public int Calls { get; private set; }
+        public Task PrintAsync(Order order) { Calls++; return Task.CompletedTask; }
+        public Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
+        {
+            Calls++;
+            return Task.FromResult(PrinterSendResult.Printed());
+        }
+    }
+
+    private sealed class TestLabelPrinter : ICupLabelPrinter
+    {
+        public int Calls { get; private set; }
+        public Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default)
+        {
+            Calls++;
+            return Task.CompletedTask;
+        }
+    }
+
+    private sealed class SuccessfulNetworkProbe : INetworkEndpointProbe
+    {
+        public Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default) => Task.CompletedTask;
+    }
+
+    private sealed class CancelledNetworkProbe : INetworkEndpointProbe
+    {
+        public Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default) =>
+            Task.FromCanceled(new CancellationToken(true));
+    }
+}

diff --git a/tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs b/tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs
new file mode 100644
index 0000000..d0bd7ab
--- /dev/null
+++ b/tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs
@@ -0,0 +1,76 @@
+using Microsoft.Playwright;
+using NUnit.Framework;
+using static Microsoft.Playwright.Assertions;
+
+namespace Pos.E2E.Tests;
+
+[TestFixture]
+public sealed class WebViewHardwareSupportTests : WebViewFeatureFixture
+{
+    private ILocator UserEditor => Dialog("user-editor-dialog");
+
+    [Test]
+    public async Task Device_checks_are_bounded_retryable_and_survive_restart_with_correlation_ids()
+    {
+        await Start("open-shift", "/hardware-support");
+        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kiểm tra thiết bị" })).ToBeVisibleAsync();
+
+        await Button("In thử hóa đơn").ClickAsync();
+        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Máy in hóa đơn đã nhận.*Mã đối chiếu"))).ToBeVisibleAsync();
+        var receiptRow = Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div").First;
+        await Expect(receiptRow).ToContainTextAsync("Thành công");
+
+        await Button("In thử tem").ClickAsync();
+        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Máy in tem đang tắt.*Mã đối chiếu"))).ToBeVisibleAsync();
+        await Button("Thử mở két").ClickAsync();
+        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Két tiền chưa được cấu hình.*Mã đối chiếu"))).ToBeVisibleAsync();
+
+        await Page.Locator("#support-network-host").FillAsync("");
+        await Page.Locator("#support-network-port").FillAsync("9100");
+        await Button("Kiểm tra mạng").ClickAsync();
+        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Không thể hoàn tất kiểm tra thiết bị.*Mã đối chiếu"))).ToBeVisibleAsync();
+        await Button("Kiểm tra mạng").ClickAsync();
+        await Expect(Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div")).ToHaveCountAsync(5);
+
+        await App.RestartAsync();
+        await Login();
+        await OpenShift();
+        await Navigate("/hardware-support");
+        await Expect(Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div")).ToHaveCountAsync(5);
+    }
+
+    [Test]
+    public async Task Cashier_cannot_see_or_open_hardware_support()
+    {
+        await Start("open-shift", "/users");
+        await Button("Thêm tài khoản").ClickAsync();
+        var inputs = UserEditor.Locator("input:not([type='hidden'])");
+        await inputs.Nth(0).FillAsync("Thu ngân thiết bị");
+        await inputs.Nth(1).FillAsync("cashier-hardware");
+        await inputs.Nth(2).FillAsync(Password);
+        await inputs.Nth(3).FillAsync(Password);
+        await UserEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
+        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
+        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
+        await Expect(UserEditor).ToBeHiddenAsync();
+
+        await Navigate("/logout");
+        await Login("cashier-hardware");
+        await OpenShift();
+        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Kiểm tra thiết bị", Exact = true })).ToHaveCountAsync(0);
+        await Navigate("/hardware-support");
+        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
+        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
+    }
+
+    [Test]
+    public async Task Diagnostic_export_and_narrow_layout_keep_truthful_certification_guidance()
+    {
+        await Start("open-shift", "/hardware-support");
+        await Page.SetViewportSizeAsync(390, 844);
+        await Expect(Page.GetByText("Not certified", new() { Exact = true })).ToBeVisibleAsync();
+        await Button("Xuất gói chẩn đoán").ClickAsync();
+        await Expect(Page.GetByText("Đã tạo gói chẩn đoán đã che dữ liệu nhạy cảm.")).ToBeVisibleAsync();
+        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
+    }
+}


Do not invoke any skill. Return only the review result.
