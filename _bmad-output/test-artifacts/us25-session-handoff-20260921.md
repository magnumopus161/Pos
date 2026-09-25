# US-25 session handoff — 2026-09-21

## Current state

- User said the previous work was US-25 PayOS and tests were running.
- Confirmed no active `dotnet`/`vstest`/`Pos.App` test process remains.
- Git status at handoff: only untracked `.mcp.json` before writing this handoff file; no code changes were in progress.

## Automated E2E results found

- `tests/Pos.E2E.Tests/TestResults/us25-full-current-20260921.trx`: **30 passed / 0 failed / 0 skipped**.
- `tests/Pos.E2E.Tests/TestResults/us25-auto-poll-full-final.trx`: **30 passed / 0 failed / 0 skipped**.
- `tests/Pos.E2E.Tests/TestResults/us25-auto-poll-focused.trx`: **6 passed / 0 failed / 0 skipped**.

Coverage includes full QR auto-poll, cash + PayOS split, pending/unknown restart fail-closed behavior, mismatch/unavailable fail-closed behavior, duplicate provider evidence without duplicate order, protected credential flows, payment method visibility and Integrated EDC guidance.

## Remaining US-25 work

- Automated E2E is done.
- Remaining item is **manual/live PayOS merchant UAT**: user scans the real QR in a bank app and transfers the exact amount/reference.
- Do not mark US25 manual cases PASS until the live/provider/bank evidence is confirmed and redacted evidence is recorded.
- Manual verification should confirm: POS creates real PayOS QR, bank transfer succeeds, POS auto-polls PayOS to verified paid state without requiring manual check, checkout completes, `/history` and `/payment-reconciliation` match the provider evidence.

## Continuation note — current assistant turn

- Rechecked process state: no active `dotnet`, `vstest`, or `Pos.App` process was running.
- Rechecked git state: only untracked `.mcp.json` and this handoff artifact are present; there are no code changes to resume.
- Next executable step cannot be automated safely by the agent because it requires an approved live merchant credential/bank transfer and redacted external evidence.

### Live UAT data to collect before marking manual PASS

1. App/schema/commit and isolated UAT profile/database path.
2. Redacted PayOS configuration proof in POS settings: connected status only, no API/checksum keys.
3. Checkout order/bill/reference and exact amount shown in POS.
4. Bank app proof that the QR transfer was sent for the exact amount/reference; redact account numbers and personal data.
5. POS evidence that auto-poll changed the QR state to provider-verified paid without pressing **Kiểm tra lại**.
6. Completed checkout order in `/history` with matching payment amount/method/reference.
7. `/payment-reconciliation` row matching the PayOS provider evidence.
8. Any timeout/retry notes, including whether manual **Kiểm tra lại** was needed; if it was needed, do not mark auto-poll happy path PASS.

## Relevant docs already reflect this state

- `docs/testing/features/US-25-PAYMENT-RECONCILIATION.md` lists the current automated evidence but keeps manual statuses `NOT RUN`.
- `tests/Pos.E2E.Tests/COVERAGE.md` lists US-25 automated evidence.
- `MEMORY.md` already records the US-25 PayOS-only architecture, auto-polling evidence and that production-provider/merchant sign-off remains separate.
