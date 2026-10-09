# Release known issues

_Last reviewed: 2026-10-08 (LAN evidence updated; this is not candidate sign-off)_

## Release blockers

| ID | Severity | Area | Status / required evidence |
|---|---|---|---|
| US-19 | Conditional P0 gate | Production e-invoice | SePay integration is software-complete, but live-tenant issuance, tax-authority/email evidence, correction rehearsal, and provider/customer sign-off remain pending. |
| US-20 | P0 gate | Installer/update/license | Packaging/update/license code is implemented; production certificate and clean-machine install/upgrade/uninstall evidence remain pending. |
| HW-CERT | P0 gate | Physical devices | TCP/emulator evidence exists, but no physical receipt printer, label printer, or drawer is certified in the compatibility matrix. |
| NATIVE-SMOKE | P0 gate | Windows UI | Production-like resize/DPI/high-contrast/manual keyboard sign-off is pending for the candidate. |
| RELEASE-SIGNOFF | P0 gate | Governance | Candidate-specific security, rollback, known-issue, and final multi-role approval files are not signed. |
| LAN-MULTIDEVICE | Release gate | LAN shared checkout | Current Windows Server/Client and one Android-over-USB suite pass; WiFi, ≥2 physical devices, cashier UAT, provider/printer/drawer hardware, signed package, independent restore/rollback and candidate-specific approval remain unverified. Existing saved bills with Server-computed prices can settle only when current Server rules reproduce exact snapshots/line prices/total; manual `Source == Manual` discounts are supported; new Client drafts under published pricing policy and non-manual coupon/promo/loyalty, combo/override/kitchen-sent/inventory policies remain fail-closed. |

## Closed blockers

| ID | Closed by | Regression evidence |
|---|---|---|
| US-18 | Open-shift/cart/payment recovery plus atomic idempotent commit and bounded Polly retry | `fnb-us-18-crash-recovery-idempotency.md`; `CrashRecoveryTests`; focused real-process restart WebView tests |

## Rules

- A failed or skipped test is not a pass.
- Historic TRX cannot approve a new commit; release evidence must name the candidate commit.
- Loopback/file-preview tests prove software behavior, not physical compatibility.
- Any new severity-1/2 finding changes the decision to NO-GO immediately.
- Closed issues retain links to their regression and candidate evidence; they are not deleted from release records.
