---
status: done
story: US-18
---

# US-18 — Crash recovery và tính idempotent đầu-cuối

## Implemented

- Local login now resumes the newest open work session for the authenticated account; logout still clears in-memory identity/cart.
- The active terminal cart is synchronously autosaved after every mutation to `cart_recovery_drafts`, scoped by user/work-session and expired after 24 hours. This covers takeaway and open-bill snapshots, customer/table, options/combo, discounts, order code, revision and payment lock.
- `/` restores a valid draft and shows an accessible recovery banner with explicit **Tiếp tục** and **Hủy draft** actions. Payment-locked drafts route directly to checkout's recovery warning.
- In-flight provider attempts become `Unknown` after interruption. A pending/unknown attempt blocks creating a second provider attempt; the operator must check provider state or explicitly confirm it.
- `SqliteOrderStore.SavePaidAsync` keeps order, paid payment session, coupon, loyalty, cash and stock effects in one SQLite transaction and recognizes an already committed identical order as success.
- Polly 8 resilience pipelines retry only bounded transient SQLite busy/locked errors and simulated lost commit acknowledgements with exponential backoff and jitter. They do **not** retry unknown external payment or printer outcomes.
- Receipt/invoice jobs retain their existing persisted idempotency keys and resumable states after the atomic financial commit.

## Fault and regression evidence

- `CrashRecoveryTests.Restart_at_each_commit_fault_point_never_duplicates_order_payment_or_cash` injects crashes before the transaction, inside the transaction and after commit, then uses a new store instance and proves one order, one paid session and one cash-sale movement.
- `CrashRecoveryTests.Polly_retries_transient_lost_ack_and_idempotent_commit_returns_one_result` proves the Polly retry path returns the existing committed result without duplicate side effects.
- `CrashRecoveryTests.Login_recovers_open_shift_and_autosaved_cart_is_scoped_to_that_shift` proves process-level service reconstruction, shift recovery, cart recovery and safe discard.
- `CrashRecoveryTests.Interrupted_pending_provider_attempt_becomes_unknown_and_cannot_create_a_second_attempt` proves fail-closed payment behavior.
- Core suite: **217/217**; App suite: **73/73**.
- `us18-affected-flows.trx`: **67/67**, covering affected boundary, payment, checkout, FnB/open-bill and QR flows through the real WebView process.
- `us18-full-webview.trx`: **219/220**; the single cart-recovery assertion passed immediately in `us18-full-single-rerun.trx` and in both focused runs. This rerun is diagnostic evidence, not a zero-failure US-22 release-candidate gate.

## Operational policy

- Drafts are written before each cart mutation returns and retained for 24 hours unless paid, explicitly cleared or discarded.
- Drafts never bypass catalog validation at checkout.
- `Unknown` means the external side effect may have happened; automatic re-payment/reprint is forbidden until reconciled.
