# Release known issues

_Last reviewed: 2026-09-09_

## Release blockers

| ID | Severity | Area | Status / required evidence |
|---|---|---|---|
| US-19 | Conditional P0 gate | Production e-invoice | SePay integration is software-complete, but live-tenant issuance, tax-authority/email evidence, correction rehearsal, and provider/customer sign-off remain pending. |
| US-20 | P0 gate | Installer/update/license | Packaging/update/license code is implemented; production certificate and clean-machine install/upgrade/uninstall evidence remain pending. |
| HW-CERT | P0 gate | Physical devices | TCP/emulator evidence exists, but no physical receipt printer, label printer, or drawer is certified in the compatibility matrix. |
| NATIVE-SMOKE | P0 gate | Windows UI | Production-like resize/DPI/high-contrast/manual keyboard sign-off is pending for the candidate. |
| RELEASE-SIGNOFF | P0 gate | Governance | Candidate-specific security, rollback, known-issue, and final multi-role approval files are not signed. |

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
