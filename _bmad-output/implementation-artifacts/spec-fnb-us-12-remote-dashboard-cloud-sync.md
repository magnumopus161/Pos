---
title: 'FnB US-12 Optional Remote Dashboard and Offline-First Cloud Sync'
type: 'feature'
created: '2026-09-08'
status: 'complete'
baseline_commit: 'e6986c6eb2b421a57fe399fee3ff94aeb6981c2b'
review_loop_iteration: 1
context:
  - 'AGENTS.md'
  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Shop owners cannot inspect current revenue, open shifts, top products, or stock alerts away from the POS. Cloud dependence must never prevent local startup or sales, and shops that do not need remote management must incur no network dependency.

**Approach:** Add a deployable ASP.NET Core cloud API with an authenticated responsive Blazor dashboard, plus an optional, disabled-by-default POS sync module. The POS publishes privacy-minimized aggregate snapshots through a durable SQLite outbox with bounded background retry; cloud downtime remains isolated from all local workflows.

## Boundaries & Constraints

**Always:** Preserve offline-first local authority; keep sync disabled by default; persist events before upload; make ingestion idempotent; use HTTPS except explicit loopback development; resolve secrets only from environment references; expose sync health without blocking sales; upload aggregates only—never customer, credential, payment secret, free-text note, or raw order data; enforce authenticated store ingestion and owner dashboard access; use compact flat Shadcn UI; add and execute real E2E tests; update feature matrix and operational documentation.

**Ask First:** Introducing a non-SQLite production database, third-party identity/cloud provider, customer/order-level cloud data, bidirectional cloud writes, or automatic remote control of the POS.

**Never:** Require the API for app startup, login, checkout, reporting, or recovery; store secret values in SQLite/UI/source; retry indefinitely in a foreground action; claim multi-branch command/control, legal reporting, or production hosting certification.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Disabled | Default settings | No outbound request; every POS flow operates normally | Status says disabled |
| Healthy sync | Valid endpoint/store/secret reference | Latest aggregate snapshot reaches dashboard once | Mark outbox event delivered |
| Cloud unavailable | Timeout, DNS, 5xx, restart | Sale succeeds; pending event survives restart and retries with capped exponential backoff | Redacted status records attempt/error/next retry |
| Duplicate/reordered upload | Same event or older sequence | One projection; newest accepted snapshot remains visible | Return idempotent acknowledgement |
| Invalid configuration/auth | Bad URL, missing secret, stale/replayed signature | No data accepted and no secret leaked | Fail closed; keep event pending |
| Sensitive local data | Orders/customers contain PII/notes | Payload contains only allowlisted aggregate fields | Serialization contract rejects unknown/sensitive fields |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/CloudSync.cs` -- add settings, aggregate event/status contracts, outbox and transport abstractions, collector/coordinator invariants.
- `src/Pos.Data/SqliteCloudSyncStore.cs` -- durable monotonic outbox, delivery/attempt state, restart-safe pruning and idempotency.
- `src/Pos.Data/CloudSyncClient.cs` -- bounded HTTP/HMAC transport, environment-secret resolver, retry classification and redaction.
- `src/Pos.Core/RevenueReporting.cs`, `src/Pos.Core/Inventory.cs`, `src/Pos.Core/Authentication.cs` -- reuse report, stock, and work-session models; add dedicated cloud-management permission without weakening existing authorization.
- `src/Pos.Data/SqliteCatalogStore.cs`, `src/Pos.Core/Catalog.cs`, `src/Pos.Core/AuthorizedStores.cs` -- persist and authorize optional cloud settings.
- `src/Pos.App/Components/Pages/Settings.razor`, `src/Pos.App/MauiProgram.cs`, `src/Pos.App/App.xaml.cs` -- configuration/status UI, DI, and failure-isolated process-lifetime sync loop.
- `src/Pos.Cloud/` -- new deployable ASP.NET Core host, idempotent authenticated ingestion, SQLite projection, cookie-authenticated responsive Shadcn dashboard and health endpoint.
- `Pos.slnx`, `tests/Pos.Core.Tests/CloudSyncTests.cs`, `tests/Pos.App.Tests/DesignSystemContractTests.cs`, `tests/Pos.E2E.Tests/WebViewCloudSyncTests.cs` -- build inclusion and automated contract/UI/real-process coverage.
- `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md`, `docs/deployment/CONFIGURATION.md`, `docs/user/REMOTE-DASHBOARD.md` -- evidence, deployment, credentials, fallback and limitations.

## Tasks & Acceptance

**Execution:**
- [x] Core/data files above -- implement validated configuration, privacy-safe snapshots, durable outbox, bounded coordinator, signed client, and server projection.
- [x] `src/Pos.Cloud/` -- implement authenticated ingestion and owner dashboard for today revenue/order count, open shifts, top items, stock alerts, connectivity and last sync.
- [x] POS app files above -- add disabled-by-default settings, test/sync status, and non-blocking lifecycle wiring.
- [x] Test files above -- cover matrix cases, authorization, restart persistence, dashboard responsiveness/accessibility, and actual loopback POS-to-cloud sync.
- [x] Matrix/COVERAGE/docs above -- record truthful evidence and deployment limitations.

**Acceptance Criteria:**
- Given cloud sync is disabled or unreachable, when users start the app and complete a cash sale, then local behavior and persisted financial results are unchanged and no cloud exception reaches the user flow.
- Given valid loopback cloud configuration, when a paid sale or operational snapshot is queued, then signed eventual delivery updates the authenticated dashboard exactly once after retries/restart.
- Given a dashboard owner signs in, when viewing desktop or narrow layouts, then today revenue, order count, open shifts, top items, alerts, last sync and offline/stale state are accessible and readable.
- Given duplicated, replayed, unauthorized, stale, malformed, or privacy-disallowed payloads, when ingestion occurs, then the API rejects or idempotently acknowledges them without corrupting the latest projection or exposing secrets.

## Spec Change Log

## Design Notes

The cloud is a read-only projection, never a POS system of record. Events use `(StoreId, EventId, Sequence, OccurredAt, SchemaVersion, Payload)`; HMAC covers method/path/timestamp/nonce/body hash, and the server persists nonce/event uniqueness. The first deployable backend uses an isolated SQLite database suitable for one service instance; changing production storage or adding multi-node deployment requires approval.

## Verification

**Commands:**
- `dotnet build Pos.slnx -c Release --no-restore -v:minimal` -- zero warnings/errors.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore -v:minimal` -- all cloud-sync and regression tests pass.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore -v:minimal` -- all UI contracts pass.
- `$env:POS_RUN_WEBVIEW_E2E='1'; dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter FullyQualifiedName~WebViewCloudSyncTests --logger 'trx;LogFileName=us12-cloud-sync-review.trx'` -- 2 real POS/cloud/dashboard tests pass with zero failures/skips.

## Review Outcome

Adversarial, edge-case, and verification-gap review completed in iteration 1. Confirmed issues were repaired: pending events are isolated to the configured store and still drain when fresh capture fails; offset timestamps are compared as instants; nonce and delivered-event retention is bounded safely; malformed null payloads fail closed; login throttling is client-partitioned; return URLs reject slash/backslash open-redirect forms; production cookies are secure; logout requires antiforgery validation; credential comparison hashes fixed-length values. Validation passed 269 Core tests, 79 App tests, 12 focused cloud tests, the cloud build, and 2 real WebView tests with zero skips.
