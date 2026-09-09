---
title: 'US-28 Mobile waiter over secure LAN'
type: 'feature'
created: '2026-09-09'
status: 'completed'
baseline_commit: 'ff516360e495f4b10e2ad3e59ac7f0a6342876bd'
review_loop_iteration: 1
context:
  - 'AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Floor staff cannot securely view tables/menu availability, update unpaid table bills, or send changes to the kitchen from a phone/tablet. The existing LAN host only exposes anonymous table QR self-order and must not be reused as an employee authorization boundary.

**Approach:** Extend the local host with a mobile-first waiter client and server-authoritative API. Use short-lived, one-time manager pairing, revocable device sessions tied to active POS users/roles, optimistic bill revisions, durable retry deduplication, and the existing pricing/open-bill/kitchen contracts.

## Boundaries & Constraints

**Always:** Default disabled; require an active user/role with dedicated waiter permission plus sales access on every API operation; store only hashes of pairing/session secrets; revoke immediately; use generic login errors, throttling, bounded request bodies, session expiry, no-store/security headers, and HTTPS outside explicit test-only loopback mode. Re-read catalog, assignments, availability, contextual price, promotion, service charge, VAT, permissions, user status, table and bill revision at the POS. Preserve POS offline sales if the LAN host/client disconnects. Persist actor, device, action, bill/revision and safe audit details. Use existing compact visual language and accessible 44px mobile targets.

**Ask First:** Any Internet/cloud exposure, externally trusted certificate provisioning, remote access outside the trusted LAN, or widening waiter permissions beyond this story.

**Never:** Anonymous waiter endpoints; trusting client prices, totals, discounts, tax, roles, bill state or availability; storing plaintext credentials/tokens; silently overwriting stale/payment-locked/paid bills; retrying with a new idempotency key; weakening US-13 guest isolation or checkout invariants.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Pair/login | Valid one-time code, active permitted user, device name | Return secret once; persist hashed revocable expiring session | Generic denial; consume code only on success; throttle failures |
| Read | Valid session | Server-filtered tables, sellable menu/availability, permitted open bill data | 401 for expired/revoked; 403 for lost role/permission |
| Create/update | Table, full line selections, expected revision, stable intent key | Reprice on POS, atomically persist one bill revision and audit | Reject invalid option/stock/table, stale revision or payment lock without mutation |
| Kitchen send | Valid saved revision | Dispatch only unsent changes through existing baseline | Safe retry returns same result and never duplicates lines |
| Connectivity loss | Request outcome unknown | UI shows offline/unknown and retries the same intent | POS remains usable; no optimistic success claim |
| Revocation/restart | Manager revokes or app restarts | Session fails immediately; devices, intents and audits persist | No access from cached client state |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/SelfOrdering.cs` -- existing server-authoritative QR menu/cart construction, token hashing, pricing and kitchen routing; extract/reuse shared LAN order validation without weakening guest scope.
- `src/Pos.Core/OpenBills.cs` -- immutable cart snapshot and revision contract; stale and payment-locked writes already fail closed.
- `src/Pos.Core/Authentication.cs` -- user/role claims, password verification and permission catalog; add dedicated waiter permission and migration eligibility.
- `src/Pos.Data/SqliteOpenBillStore.cs` -- current transactional revision guard/audit; waiter idempotency must commit with the bill revision.
- `src/Pos.Data/SqliteSelfOrderStore.cs` -- additive SQLite/table conventions and restart-safe LAN persistence reference.
- `src/Pos.App/SelfOrderLanHost.cs` -- existing disabled-by-default Kestrel host, rate/body limits and guest routes; add isolated authenticated waiter routes, TLS gate and mobile shell.
- `src/Pos.App/Components/Pages/SelfOrders.razor` -- SettingsManage operational surface; add pairing-code issue, device status/revoke and audit without exposing secrets later.
- `src/Pos.App/MauiProgram.cs` / `src/Pos.App/App.xaml.cs` -- register and retain host/services while local POS remains independent.
- `tests/Pos.Core.Tests/SelfOrderTests.cs` -- existing QR regression boundary that must remain green.
- `tests/Pos.E2E.Tests/WebViewSelfOrderTests.cs` -- real LAN/WebView fixture and free-port setup to extend for waiter pairing, mobile client, restart and retry.
- `tests/Pos.E2E.Tests/COVERAGE.md` / `_bmad-output/feature-matrix.md` -- required executed evidence and truthful status.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/WaiterOrdering.cs` -- define pairing/device/session/command/audit contracts and a service that authenticates every call, builds server-authoritative carts, and exposes no secrets after issue.
- [x] `src/Pos.Core/Authentication.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs` -- add waiter permission and idempotent role migration without broadening custom roles.
- [x] `src/Pos.Data/SqliteWaiterStore.cs`, `src/Pos.Data/SqliteOpenBillStore.cs` -- persist hashed credentials, expiry/revocation/audit and atomically deduplicate revision-guarded bill writes.
- [x] `src/Pos.App/SelfOrderLanHost.cs` -- add TLS-gated authenticated JSON routes and responsive waiter client with clear reconnect/conflict states and stable retry keys.
- [x] `src/Pos.App/Components/Pages/SelfOrders.razor`, `src/Pos.App/MauiProgram.cs` -- add protected device administration and DI using established Shadcn surfaces.
- [x] `tests/Pos.Core.Tests/WaiterOrderingTests.cs` -- cover matrix cases, authorization-before-I/O, exact-once retries, stale/payment locks, server repricing, expiry/revoke and restart.
- [x] `tests/Pos.E2E.Tests/WebViewWaiterTests.cs` -- execute real pairing/login, phone-width table/menu/bill edit, kitchen send, conflict, retry, revoke and restart flows with zero skips.
- [x] Documentation and matrices -- document TLS/firewall/session/revocation operations and record named evidence.

**Acceptance Criteria:**
- Given an unpaired or revoked device, when it calls any waiter resource, then no table/menu/bill data or mutation is returned.
- Given a compromised client payload, when it submits prices, unauthorized options or a stale revision, then POS authority wins and no stale mutation occurs.
- Given an unknown network outcome, when the same command is retried, then exactly one bill revision/audit and at most one kitchen delta exist.
- Given waiter LAN failure, when the cashier continues locally, then checkout and payment remain unaffected.

## Spec Change Log

- 2026-09-09: Completed implementation and one adversarial review pass; protected manager audit reads, distinguished authenticated permission loss as HTTP 403, retained guest-route isolation, and recorded focused real WebView evidence.

## Design Notes

Keep guest QR tokens and waiter bearer sessions in distinct route/service/storage domains. Permit plaintext HTTP only under an explicit DEBUG/E2E loopback switch; production waiter startup must fail closed without configured HTTPS. A completed command stores its response so identical retries are deterministic; reuse of the key with another fingerprint is rejected.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter FullyQualifiedName~WaiterOrderingTests` -- all focused domain/SQLite tests pass.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- all component/design contracts pass.
- `dotnet build src/Pos.App/Pos.App.csproj --no-restore` -- zero warnings/errors.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter FullyQualifiedName~WebViewWaiterTests --logger "trx;LogFileName=us28-mobile-waiter.trx"` -- real tests execute with zero failed/skipped.
- `git diff --check` -- clean.

**Executed evidence:** Debug and Release App builds plus the E2E build completed with zero warnings/errors; full Core suite passed 320/320; App tests passed 80/80; the final combined real LAN run passed all 4 waiter and existing guest cases with zero skipped in `us28-lan-final.trx` (including all 3 `WebViewWaiterTests`).
