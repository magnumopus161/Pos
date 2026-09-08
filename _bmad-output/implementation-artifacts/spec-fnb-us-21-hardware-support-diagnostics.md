---
title: 'US-21 Hardware checks and support diagnostics'
type: 'feature'
created: '2026-09-07'
status: 'in-review'
baseline_commit: '7337bbc4bc0da7e11de5baf6aa32fb426d6a0c09'
review_loop_iteration: 0
context:
  - 'AGENTS.md'
  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Deployment and support staff cannot verify receipt/label printers, cash drawers, or network endpoints from one protected workflow, and cannot export a privacy-safe diagnostic package. Hardware support therefore lacks repeatable evidence and safe escalation data.

**Approach:** Add a permission-protected support page backed by a testable hardware-diagnostics service. Provide bounded device probes, correlation-based rotating support logs, a redacted diagnostic ZIP, and truthful hardware/checklist documentation without claiming certification for untested physical devices.

## Boundaries & Constraints

**Always:** Reuse existing receipt, label, drawer, settings, authentication, and SQLite abstractions. Every probe has a finite timeout, safe Vietnamese result, correlation ID, and bounded retry controlled by the user. Diagnostic export is allowlist-based, masks sensitive configuration and PII, requires `SettingsManage`, and never mutates orders or payments. Use Shadcn components and the established compact flat visual system. Add real focused WebView E2E and update the feature matrix and US-21 operational documentation.

**Ask First:** Adding a new physical printer/drawer driver, opening a production firewall rule, changing device protocols, or declaring a physical model certified without signed onsite evidence.

**Never:** Store/export passwords, tokens, full customer/tax/contact data, raw database contents, or internal production endpoints. Never treat file-preview, loopback, automated tests, skipped tests, or a button click as physical hardware certification. Never create an order/payment merely to test a device.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Device test succeeds | Configured adapter/endpoint responds within timeout | Named test reports success with duration and correlation ID; one redacted log entry is retained | N/A |
| Device unavailable | Missing config, refusal, timeout, or adapter exception | Clear safe failure/unsupported result; UI remains retryable and no sale data changes | Secrets/endpoints and exception internals are excluded |
| Diagnostic export | Authorized user requests bundle | ZIP contains version/build/schema, allowlisted masked configuration, probe summary, and retained redacted logs | Partial files are removed; export failure is logged safely |
| Unauthorized access | User lacks `SettingsManage` | Route and service operations are denied | No probe or bundle is produced |
| Log retention boundary | Log exceeds configured count/size/age policy | Old files are removed while current correlation evidence remains | Rotation failure does not crash sales flow |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/ReceiptCompletion.cs`, `EscPos.cs`, `CupLabels.cs`, `Payment.cs` -- existing printer profiles/results and receipt, label, drawer interfaces; probes must not create financial records.
- `src/Pos.Data/FilePreviewReceiptPrinter.cs`, `ProfileCupLabelPrinter.cs` -- existing safe receipt preview and bounded TCP label transport reuse points.
- `src/Pos.App/Components/Pages/Settings.razor` -- current separate receipt/drawer test actions and persisted label/network configuration.
- `src/Pos.App/MauiProgram.cs` -- device registrations and canonical data directory composition root.
- `src/Pos.Data/LocalDataProtectionService.cs` -- ZIP/checksum/safe-error patterns and current schema-version source.
- `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs` -- permission catalogue and authorization-wrapper conventions.
- `tests/Pos.E2E.Tests/WebViewSettingsTests.cs`, `WebViewFeatureFixture.cs` -- authenticated real-WebView setup and settings/support interaction patterns.
- `_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md:283` -- authoritative US-21 acceptance criteria.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/HardwareSupport.cs` -- define probe, compatibility evidence, diagnostic manifest, logging, and service contracts with validation/redaction boundaries.
- [x] `src/Pos.Data/LocalHardwareSupportService.cs` -- implement bounded receipt/label/drawer/network probes, finite retry, correlation logging, ZIP export, allowlisted configuration, schema/build metadata, and log rotation.
- [x] `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.App/MauiProgram.cs` -- require `SettingsManage` at the service boundary and register production dependencies.
- [x] `src/Pos.App/Components/Pages/HardwareSupport.razor`, `Components/Layout/NavMenu.razor` -- add compact protected test/export UI with clear configured, unsupported, success, timeout, and retry states.
- [x] `tests/Pos.Core.Tests/HardwareSupportTests.cs`, `tests/Pos.App.Tests/RedesignedSurfacesTests.cs`, `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs` -- cover all matrix cases, permission denial, no financial mutation, restart-safe logs, export redaction, and narrow viewport.
- [x] `docs/deployment/HARDWARE-COMPATIBILITY.md`, `GO-LIVE-CHECKLIST.md`, `CONFIGURATION.md`; `docs/support/DIAGNOSTIC-BUNDLE.md`, `RUNBOOKS.md`; `docs/testing/features/US-21-HARDWARE-SUPPORT.md`; `docs/README.md` -- publish truthful certification status, onsite checklist, operator/support procedures, config defaults, and evidence mapping.
- [x] `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md` -- record implemented software evidence and explicitly retain physical certification as an external gate until signed.

**Acceptance Criteria:**
- Given an authorized deployment user, when each device or endpoint test runs, then it completes within its timeout, reports a safe result and correlation ID, and can be retried without creating or changing an order/payment.
- Given failures and successful probes across restart, when support exports diagnostics, then the bundle contains version/build/schema, masked allowlisted configuration and rotated correlated logs, and automated inspection finds no seeded secret or PII values.
- Given an unauthorized user, when they navigate directly or invoke the service, then access is denied and no hardware call or artifact occurs.
- Given an untested physical model, when compatibility documentation and UI status are reviewed, then it is labelled `Not certified`; only model/date/version evidence signed during onsite acceptance can change that status.

## Spec Change Log

## Design Notes

Keep probe execution separate from adapter implementation: the orchestrator classifies results and enforces timeout/retry/redaction while existing adapters perform I/O. Generate diagnostics from an explicit DTO allowlist rather than serializing settings or exceptions. Use one correlation ID per user action across UI result, log line, and bundle manifest.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter HardwareSupport` -- all service, timeout, rotation, authorization, and redaction tests pass.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- component/design contracts pass.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewHardwareSupportTests --logger "trx;LogFileName=us21-hardware-support.trx"` -- real WebView tests pass with zero skipped.
- `dotnet build src/Pos.App/Pos.App.csproj --no-restore` -- succeeds without errors.

**Manual checks (if no CLI):**
- A deployment/support person must execute `GO-LIVE-CHECKLIST.md` on each actual device model and record model, driver/firmware, connection, app version, date, tester, and result before certification.
