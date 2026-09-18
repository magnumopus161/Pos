---
name: Beans & Bills Commercial
status: final
sources:
  - ../../prds/prd-Pos-2026-09-09/prd.md
  - ../../prds/prd-Pos-2026-09-09/addendum.md
  - DESIGN.md
updated: 2026-09-09
---

# Beans & Bills Commercial — Experience Spine

This file owns information architecture, behavior, states, interactions, accessibility, and journeys. `DESIGN.md` owns visual identity. All listed surfaces are **spine-only** in this headless fast path; no mockup overrides them. The spines win on conflict with future mockups.

## Foundation

Multi-surface responsive web:

- **Public Website:** mobile-first discovery and qualification for anonymous and signed-in prospects.
- **Customer Portal:** desktop-primary commercial operations, fully usable from 320px without losing capabilities.
- **Internal administration:** desktop-primary, role-restricted, and never linked from anonymous navigation.
- **Demo:** browser-based synthetic simulation within the Website; it never connects to merchant production data.

Use `Unpoly.Blazor.Shadcn` components and Tailwind composition. Visual values reference `DESIGN.md`, including `{colors.primary}`, `{colors.warning-light}`, `{typography.display-lg}`, `{rounded.lg}`, and `{spacing.margin-mobile}`. Existing POS entitlement and release contracts are external systems of record; the Commercial Platform explains and invokes them without weakening their offline guarantees.

MVP is Vietnamese. Layouts tolerate longer future translations, but no locale switch appears until a second locale is complete. Dark mode is outside MVP.

## Experience Principles

1. **Prove before persuading.** Every material promise exposes status, scope, date, and evidence category.
2. **Qualify before selling.** An unsuitable buyer gets an honest blocker, not a forced checkout.
3. **Keep the commercial thread intact.** Assessment, Offer, Order, payment, Invoice, License, Device, and support context remain traceable.
4. **One next action.** Each result or state names the safest next step; ambiguous states never present duplicate-submit as recovery.
5. **Human help without restart.** Assisted service receives the customer-approved context already entered.
6. **Offline POS remains independent.** Portal availability never becomes a hidden dependency for already-authorized local operation.

## Information Architecture

### Global context and navigation

- Anonymous header: `Sản phẩm`, `Theo mô hình`, `Tính năng`, `Bảng giá`, `Tương thích`, `Dùng thử`, `Hỗ trợ`, `Đăng nhập`, primary `Kiểm tra độ phù hợp`.
- Signed-in Website header adds `Tiếp tục hồ sơ` and account access without turning into the Portal shell.
- Portal shell: Organization and Location context precede role-scoped navigation. Switching Organization requires confirmation if unsaved work exists.
- Internal administration uses a separate role boundary and visual shell label `Quản trị Beans & Bills`; customer roles cannot discover its routes through navigation or search.

### Public Website surfaces

| Surface | Reached from | Purpose | Primary exit |
|---|---|---|---|
| Home | Search, referral, direct | State supported outcomes, proof posture, and audience | Scenario or Fit Assessment |
| Scenario landing | Home / navigation | Explain café, restaurant/table service, or takeaway workflow | Demo, capability detail, or Fit Assessment |
| Capability catalogue | Navigation / search | Filter capabilities by role, scenario, Module, offline behavior, and status | Capability detail |
| Capability detail | Catalogue / contextual links | Show claim, scope, status, limitations, evidence, and related Plan/Module | Fit Assessment |
| Compatibility | Navigation / Offer | Show platform, hardware, provider, release, tested, uncertified, and unsupported states | Fit Assessment or assisted review |
| Pricing | Navigation / Fit Result | Compare public Plan baseline, Modules, Device capacity, services, third-party estimates, and tax labels | Fit Assessment |
| Fit Assessment | Primary CTA / saved resume | Capture operating profile through resumable steps | Fit Result |
| Fit Result | Fit completion / saved result | Explain suitability, limitations, blockers, readiness, and estimated cost | Trial, Offer, assisted review, or save |
| Demo chooser | Scenario / navigation | Choose café counter or restaurant table-to-kitchen scenario | Guided Demo |
| Guided Demo | Demo chooser | Simulate representative POS workflow with synthetic data | Demo summary |
| Demo summary | Demo completion | Separate simulated, supported, conditional, and unavailable behavior | Fit Assessment or Trial |
| Trial overview | Fit Result / navigation | Explain scope, expiry, included capabilities, carry-forward rules, and prerequisites | Authenticate and start Trial |
| Evidence and release status | Claims / footer | Explain evidence vocabulary, current pilot/GA status, and approved releases | Capability, compatibility, or sign in |
| Support entry | Navigation / footer | Offer public documentation, status, recovery, and authenticated support | Article or Portal support |
| Authentication | Protected action | Register, verify email, sign in, recover account, complete MFA | Resume original intent |
| Legal/content policy | Footer / acceptance | Terms, privacy, cookies, Trial, refund, retention, and accessibility | Return to prior context |

### Customer Portal surfaces

| Surface | Reached from | Purpose | Primary exit |
|---|---|---|---|
| Portal home | Sign in / logo | Show commercial status, urgent blockers, next action, and recent changes | Contextual next action |
| Organization profile | Context menu | Manage legal/display identity, members, roles, ownership, export, and closure request | Save or invite |
| Locations | Sidebar | Manage Locations and inspect readiness/license state | Location detail |
| Location detail | Locations | Consolidate Plan, License, Devices, onboarding, support, and limitations | Continue readiness or manage License |
| Assessments | Sidebar / Website resume | Review and resume Fit Assessments and Fit Results | Continue assessment or create Offer |
| Offers | Sidebar / Fit Result | Review versioned prices, assumptions, eligibility, expiry, and acceptance | Accept or request review |
| Checkout/payment status | Accepted Offer / Orders | Complete payment or follow pending/unknown/reconciliation state | Invoice/Order or recovery |
| Orders and invoices | Sidebar | Retrieve immutable commercial records, refunds, disputes, and balances | Order detail / Invoice download |
| License Console | Sidebar | View entitlement, capacity, validity, grace, and next action | License detail |
| Devices | License detail | Register, inspect, revoke, replace, and understand offline revocation timing | Activation Grant or support |
| Releases/downloads | License Console | Show channel-permitted Releases, checksums, notes, compatibility, and verified download | Download or support |
| Activation Grants | License detail / Device replacement | Create, revoke, and monitor short-lived bound grants | Copy once / view redemption |
| Trial workspace | Portal home / Fit Result | Track Trial expiry, missions, practice identities, and conversion eligibility | Mission or conversion manifest |
| Conversion manifest | Trial workspace | Review exactly what carries forward and what is destroyed | Confirm conversion |
| Onboarding | Location detail / Portal home | Show resumable role missions, Readiness Checks, blockers, owners, and evidence | Check detail or launch decision |
| Readiness check | Onboarding | Complete, block, remediate, attach evidence, or request help | Return to onboarding |
| Support requests | Sidebar / contextual help | Create and track Organization-scoped support | Request detail |
| Diagnostic consent | Support request | Preview categories, retention, recipient scope, and expiry before upload | Submit or cancel |
| Commercial health | Portal home / renewal | Explain licensed/activated/adopted/readiness state without merchant transaction surveillance | Renewal review |
| Renewal/capacity change | License Console / health | Compare current entitlement, proposed change, effective date, grace, and Total Cost | Accept Offer |
| Partner engagement | Onboarding / support | View assigned Partner, scope, schedule, access expiry, and handover | Approve handover/revoke access |
| Account security | Account menu | Manage verified email, MFA, sessions, recovery, and notifications | Save/revoke session |
| Notifications | Header | Review actionable payment, License, Device, readiness, and support events | Related record |

### Internal administration surfaces

| Surface | Reached from | Purpose |
|---|---|---|
| Admin home | Staff sign in | Queue items by risk and due date, not vanity metrics |
| Product catalogue | Admin nav | Manage Plans, Modules, dependencies, capacity units, and publication state |
| Pricing/Offer policy | Admin nav | Manage versioned prices, taxes, discounts, eligibility, and validity |
| Capability claims | Admin nav | Draft, review, approve, withdraw, and audit claims against Evidence |
| Evidence registry | Claim / admin nav | Inspect source, scope, review date, owner, expiry, and release linkage |
| Compatibility matrix | Admin nav | Govern platform/hardware/provider support and certification vocabulary |
| Commercial operations | Admin nav | Reconcile Orders, payments, invoices, refunds, disputes, and provisioning |
| License operations | Admin nav | Resolve issuance, signing, capacity, Device, and grant exceptions without exposing keys |
| Customer support | Admin nav | Work assigned requests under explicit Organization scope and consent |
| Partner engagements | Admin nav | Assign bounded engagements and monitor access expiry/handover |
| Content/legal | Admin nav | Publish reviewed pages, policies, banners, and emergency withdrawals |
| Audit | Record context / admin nav | Search immutable sensitive-action history by actor, Organization, record, and time |

### Surface closure

Every PRD need lands on at least one surface: public proof and compatibility on Website; qualification and transparent cost through Fit/Offer; identity and Organization in Portal; payment and immutable records in commerce surfaces; entitlement and Releases in License Console; Trial and readiness in evaluation/onboarding; support and diagnostics in Support; renewal in Commercial health; Partner work in bounded engagements; governance in internal administration. No dashboard is allowed without a journey-specific decision or action.

## Voice and Tone

Brand posture is in `DESIGN.md`. Microcopy is calm Vietnamese, specific, and operational.

| Use | Avoid |
|---|---|
| `Phù hợp, có điều kiện` | `Hoàn hảo cho quán của bạn!` |
| `Chưa chứng nhận với thiết bị này` | `Có thể sẽ hoạt động` |
| `Thanh toán đã nhận. Đang cấp giấy phép.` | `Thành công!` before fulfillment |
| `Chưa xác định kết quả thanh toán. Không thanh toán lại.` | `Có lỗi. Thử lại.` |
| `Giá này có hiệu lực đến 18:00 15/10/2026.` | `Ưu đãi sắp hết!` without governed expiry |
| `Dữ liệu giao dịch thử sẽ không được chuyển sang cửa hàng thật.` | `Chúng tôi sẽ chuyển dữ liệu phù hợp.` |
| `Thiết bị ngoại tuyến sẽ nhận trạng thái thu hồi khi xác thực lại hoặc hết thời gian gia hạn.` | `Thiết bị đã bị vô hiệu hóa ngay.` |
| `Cần người có quyền Quản trị giấy phép` | `Bạn không có quyền` |

Rules:

- Name the object and state: `Đơn hàng thương mại BB-2048 đang đối soát`.
- Give one safe next action and, when relevant, what not to do.
- Explain technical terms inline once; link to depth rather than adding tooltips to essential meaning.
- Never use urgency, scarcity, savings, certification, or customer counts without governed evidence.
- Distinguish the commercial `Đơn hàng`/`Hóa đơn` from merchant POS orders and receipts in every ambiguous context.

## Component Patterns

Visual specifications live in `DESIGN.md.Components`.

| Component | Use | Behavioral rules |
|---|---|---|
| Public header | Website | Current section is exposed; narrow navigation uses one focus-trapped Sheet and restores focus to its trigger. |
| Hero | Home, scenario landing | One primary decision and one lower-commitment alternative; status/limitation cue is reachable before either action. |
| Scenario selector | Home, Fit, Demo | Three static scenario choices. Selection changes explanatory content only after activation; never on hover. |
| Capability filter | Catalogue | Multi-filter with applied-filter summary, result count, clear-all, and URL-preserved state. Search input debounces but does not lose typed value. |
| Evidence disclosure | Capability, compatibility, release | Summary remains readable collapsed; expanded panel adds scope, date, source category, limitations, and owner. |
| Fit stepper | Fit Assessment | One decision group per step; autosave after valid change for signed-in users; anonymous progress stays device-local until account consent. |
| Choice card | Fit, Plans, Modules | Entire card is one radio/checkbox target; description and price remain inside its accessible name/description. |
| Fit Result panel | Result | Exact outcome first, then matched needs, limitations, blockers, cost, and CTA. “Not suitable” never displays purchase. |
| Price breakdown | Pricing, Offer, renewal | Recurring, one-time, third-party estimate, tax, discount, and payable total have stable rows; screen-reader total is announced once. |
| Eligibility gate | Fit Result, Offer | Explains `self-service`, `approval-required`, `quote-only`, or `unavailable`; the CTA label follows the state. |
| Status timeline | Payment, onboarding, support | Shows immutable transitions and current state. Repeated events collapse by correlation ID but remain inspectable. |
| Organization/Location switcher | Portal shell | Searchable when dynamic; switching never silently discards edits or changes a submitted operation's scope. |
| Portal sidebar | Portal | Role-scoped groups remain stable; narrow mode uses one Sheet and the current Organization/Location stays visible. |
| Data table/list | Portal/admin | Pagination, filters, empty/no-result/error states; mobile uses labeled cards unless comparison requires horizontal table scrolling. |
| Sensitive action dialog | Revoke, refund, transfer, close | States consequence, effective timing, required reason, recent-auth state, and affected object before confirmation. |
| Activation Grant reveal | License Console | Secret displayed once after recent auth, copy action reports expiry, no reveal in logs/history, revoke remains available. |
| Diagnostic preview | Support | Lists included/excluded categories, redaction, size, retention, recipients, and consent expiry before upload. |
| Inline alert | All | Persistent state affecting money, entitlement, evidence, privacy, or next action. Never rely on toast alone. |
| Empty state | All | Names why the list is empty and offers at most one primary action plus documentation. |
| Pagination | Lists | Explicit previous/next and page count; no infinite scroll for commercial or audit records. |

## State Patterns

### Universal states

| State | Treatment |
|---|---|
| Initial load | Layout-matched skeleton; do not show zero values that could be mistaken for real commercial data. |
| Empty | Explain the business meaning and one next action. |
| No results | Preserve filters, show count zero, and offer `Xóa bộ lọc`; do not replace with first-run empty state. |
| Validation | Field-level message plus summary focus on submit; preserve valid data. |
| Saving | Disable only the committing action; fields remain readable. Button label names progress. |
| Success | Update the canonical record in place; toast may confirm but cannot be the only evidence. |
| Recoverable error | Preserve input, state what is safe to retry, and expose correlation ID in details. |
| Unknown outcome | Freeze duplicate action, begin reconciliation, and say what not to repeat. |
| Permission denied | Keep record existence private when required; otherwise name the needed role and assisted path. |
| Session expired | Preserve non-sensitive draft locally, reauthenticate, and resume original intent. |
| Offline | Public governed content may use approved cache with freshness label. Commerce and entitlement mutations stop safely; existing POS operation is unaffected. |
| Stale concurrent edit | Show changed fields and reload/compare action; never silently overwrite versioned Offer or Organization data. |

### Product-truth states

The exact visible vocabulary is: `Đã xác minh`, `Có điều kiện`, `Chỉ pilot`, `Chưa chứng nhận`, `Không hỗ trợ`, `Đã hết hạn`, `Đã thu hồi`. Positive styling cannot erase `Có điều kiện` or `Chỉ pilot`. If Evidence becomes unavailable, preserve the last approved claim but block less-restrictive publication and show staff remediation.

### Commerce states

`Nháp → Chờ chấp nhận → Đã chấp nhận → Chờ thanh toán → Đang đối soát | Đã thanh toán, đang cấp quyền → Hoàn tất` with terminal or corrective branches for `Đã hủy`, `Thất bại`, `Đã hoàn tiền`, `Đang tranh chấp`. An unknown provider outcome never returns the user to an enabled pay button.

### Trial and conversion states

Trial always shows expiry, remaining missions, conversion eligibility, and data class. The conversion manifest separates `Sẽ giữ lại`, `Sẽ xóa`, and `Cần xuất thủ công`. Confirmation requires acknowledgement of destroyed synthetic/practice data.

### License and Device states

License status and local Device enforcement timing are separate. Revocation confirms immediately in Portal but explains when an offline Device can enforce it. Activation Grant state includes expiry, bound target, unused/redeemed/revoked, and never redisplays plaintext.

## Interaction Primitives

- Click/tap to act; hover only supplements explanation.
- `Tab` follows visual reading order. `Enter` activates the focused primary action; `Space` toggles checkboxes/switches; `Escape` closes the topmost non-destructive popup and restores focus.
- `/` focuses list search only when focus is not inside an editable field.
- `Ctrl/⌘ + K` opens Portal navigation/search after MVP if implemented consistently; no undiscoverable shortcut is required for completion.
- Browser Back restores prior filters, scroll position, and Fit step without resubmitting mutations.
- One modal layer maximum. A nested decision becomes an inline step or separate route.
- Destructive and commercial actions never submit on field blur or selection change.
- Autosave is limited to non-commercial drafts such as Fit answers and onboarding notes. Offers, payment, refunds, entitlement, ownership, and publication require explicit confirmation.
- No infinite scroll, autoplay media, countdown urgency, hidden hover actions, drag-only ordering, or gesture-only controls.

## Accessibility Floor

- WCAG 2.2 AA for Website, Portal, Demo, and internal administration.
- One `main` landmark and one visible `h1` per route; landmarks and regions have unique names.
- Skip link reaches primary content. Heading levels reflect structure rather than visual size.
- Every input has a persistent visible label. Placeholder text is never the label. Errors are associated programmatically and summarized on submit.
- Minimum target size is 44×44 CSS px; densely repeated table controls may use 32px only with adequate spacing and an equivalent row action menu.
- Focus indicators use `{colors.ring}` and remain visible against cream, white, and tinted surfaces. Focus is trapped in dialogs/sheets and restored to the trigger.
- Status, suitability, certification, and payment outcomes use text plus structure, never color alone.
- Async result counts and payment/status changes announce through a polite live region; destructive completion uses assertive announcement only when immediate attention is necessary.
- Demo supports keyboard and screen reader completion and offers a transcript/step list. Motion is nonessential and respects `prefers-reduced-motion`.
- Tables have captions, scoped headers, and an accessible overflow region. Mobile card transformations preserve field labels.
- Financial totals and dates are spoken unambiguously; visual tabular numerals do not change accessible text.
- MFA, recovery, file upload, and CAPTCHA alternatives cannot exclude keyboard-only or assistive-technology users.
- Zoom to 400% and 320px reflow retain content and actions without two-dimensional scrolling except genuine comparison tables.

## Responsive & Platform

| Width | Website | Portal/Admin |
|---|---|---|
| `< 640px` | Single column; 20px margins; header navigation in Sheet; Fit action follows content or uses non-obscuring sticky footer | Single column; navigation Sheet; record tables become cards; summaries precede actions |
| `640–767px` | One or two columns only for short peer cards | Single column with paired compact fields where labels fit |
| `768–1023px` | 6/6 proof layouts; pricing cards may wrap | Collapsed navigation rail or Sheet; content uses full width; side summaries become inline |
| `≥ 1024px` | 12-column grid, max 1200px; deliberate whitespace | Persistent sidebar; content and decision summary may use 8/4 split |
| `≥ 1440px` | Content remains capped; backgrounds may extend | Data surfaces may reach 1280px, prose/forms remain capped |

Touch and keyboard parity are required. The public Website may be opened inside social-app webviews; authentication/payment transitions must preserve state when an external browser is required. Portal features do not depend on installable PWA behavior in MVP.

## Product-Truth and Evidence UX

- A Capability Claim always shows status adjacent to the claim, not only on a separate evidence page.
- Evidence detail discloses evidence category: automated software, sandbox/loopback, test-signed package, physical device, provider production, security/legal review, or release approval.
- `Chưa chứng nhận` means unverified, not failed. `Không hỗ trợ` means intentionally unavailable.
- A safety withdrawal replaces purchase actions immediately and explains impact. Historical Offers retain their accepted wording and evidence snapshot.
- Marketing statistics and testimonials require source, scope, review date, and consent. Without those fields they cannot publish.

## Commercial Integrity UX

- Offer review places eligibility, validity, recurring total, one-time total, third-party estimate, tax, renewal behavior, and limitations before acceptance.
- Acceptance shows a diff if the Offer changed since last view. The buyer must accept the latest version explicitly.
- Payment submission creates a stable status route before leaving for a provider. Refreshing or returning resumes that route.
- `Đang đối soát` disables payment duplication and offers status refresh plus assisted support.
- Paid but unprovisioned status exposes receipt/Invoice availability, expected next step, and support escalation without claiming License completion.
- Refund, dispute, renewal, and capacity changes show effective entitlement timing before confirmation.

## Trust, Privacy, and Assisted Access

- Authentication returns users to their interrupted Fit, Offer, Trial, activation, or support task.
- Privileged Organization roles require MFA and recent authentication for payment, ownership, License, Device, diagnostic, and closure actions.
- Staff and Partner access is Organization-scoped, purpose-bound, time-bounded, and visible to administrators.
- Diagnostic upload requires category preview and explicit consent; revocation stops future access but does not rewrite immutable audit.
- Account or Organization closure explains immediate access effects, retained record classes, export availability, and pending commercial obligations.

## Key Flows

### Flow 1 — Linh proves fit before risking her first café

1. Linh arrives on the café scenario page from search on her phone.
2. The page states supported counter outcomes, offline behavior, pilot status, and one uncertified hardware limitation before the CTA.
3. She starts `Kiểm tra độ phù hợp`; café, one Location, two Devices, counter service, and optional inventory are captured across focused steps.
4. She sees why connectivity and hardware questions matter and can return without losing answers.
5. The Fit Result appears as `Phù hợp, có điều kiện`, with matched needs first, then the hardware limitation, required readiness check, and itemized estimate.
6. **Climax:** Linh can explain what she would buy, what remains uncertain, and the expected cost without speaking to sales.
7. She creates an account; verification returns her to the saved result and offers Trial or assisted deployment according to eligibility.

Failure: her payment terminal is unsupported → result becomes `Cần đánh giá hỗ trợ`; purchase is absent, and the assisted request carries her approved answers.

### Flow 2 — Minh rehearses restaurant operations with his team

1. Minh resumes a restaurant Fit Result on a laptop and starts the time-bounded Trial.
2. Trial workspace names expiry, synthetic-data boundary, and role missions.
3. He assigns service and kitchen practice identities and opens the restaurant Guided Demo transcript as preparation.
4. The team completes table order, kitchen dispatch, payment, and shift-close missions.
5. Readiness shows passed checks, one blocked hardware check, owner, and remediation.
6. **Climax:** Minh sees a launch decision that is blocked for one explicit reason—not an opaque percentage score.
7. After remediation, conversion manifest shows Organization, Fit, Offer, Location, and progress retained; transactions and practice identities are deleted.

Failure: the Trial expires mid-rehearsal → read-only results remain available; no Order or paid License is created automatically.

### Flow 3 — Huy approves a defensible purchase

1. Huy opens an Organization invitation with commercial-read permission and completes MFA.
2. The Offer shows version, validity, annual Location subscription, Device capacity, Modules, services, third-party estimates, tax, and controlled-pilot eligibility.
3. He opens compatibility evidence and returns without losing position.
4. He accepts the unchanged Offer and chooses the configured online provider or assisted bank transfer.
5. The system creates the stable payment-status route before provider handoff.
6. **Climax:** Huy sees `Đã thanh toán, đang cấp quyền`, the immutable amount, Invoice state, transaction reference, and a prohibition against paying again.
7. Provisioning completes; the same timeline adds License issuance without rewriting the payment event.

Failure: callback is unknown → state becomes `Đang đối soát`; duplicate pay remains disabled and support receives the correlation ID.

### Flow 4 — Lan replaces a failed Device

1. Lan opens the affected Location and sees License capacity, current Devices, Release channel, and offline-grace status.
2. She selects the failed Device and opens a sensitive-action dialog that explains offline revocation timing.
3. After recent-auth confirmation, she revokes it; the Portal records pending local enforcement separately from Portal revocation.
4. She selects the approved Release, verifies notes/compatibility/checksum context, and downloads it.
5. She creates an Activation Grant bound to the replacement Device challenge; plaintext appears once with expiry.
6. **Climax:** redemption changes the replacement Device to active and the grant to redeemed while the old Device remains visibly revoked/pending local enforcement as applicable.
7. Lan receives a security notification and can open support if validation does not converge.

Failure: License capacity has not released safely → grant creation is blocked with the exact Device and assisted resolution path.

### Flow 5 — Quang hands an assisted deployment back to the customer

1. Quang accepts a time-bounded Partner engagement for one Organization and completes MFA.
2. He sees only approved Fit, Offer, compatibility notes, Location readiness, schedule, and support context—not customer payments or unrelated Organizations.
3. He records hardware checks and remediation evidence against named Readiness Checks.
4. The customer administrator reviews the same status and unresolved limitations.
5. Quang submits handover; the customer confirms operational ownership and remaining limitations.
6. **Climax:** the Portal marks readiness accepted, preserves evidence, and schedules Partner access reduction/expiry visibly to both parties.
7. The Organization retains every commercial and onboarding record after access expires.

Failure: Quang requests broader access → the Portal requires customer approval, purpose, duration, and audit rather than silently widening the role.

## Mock Coverage

All IA surfaces are intentionally **spine-only** for this autonomous fast path. Layout-critical future mock priorities are:

1. Mobile Fit Assessment and Fit Result
2. Desktop Offer review with Total Cost
3. Payment unknown/reconciliation status
4. Portal home and Location detail
5. License Console Device replacement and Activation Grant
6. Trial workspace and conversion manifest
7. Readiness/handover view
8. Capability Evidence detail

No mockup is authoritative until its decisions are extracted into these spines.
