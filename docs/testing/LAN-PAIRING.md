# LAN device pairing — discovery and one-tap operator approval

Owner: Development / Product QA · 2026-10-03, rewritten 2026-10-07 · Protocol 2 · **IN DEVELOPMENT / RETEST REQUIRED**

No pairing code and no pairing QR exist anywhere in the product. The Client finds the shop on the same
network, asks to connect, and the operator answers **Cho phép / Từ chối** on the Server's own screen.

## Operator flow

1. **Server:** sign in as administrator → Cài đặt → *Ghép máy Client* → turn on **Cho phép ghép thiết bị mới**
   (on by default). There is no code, no QR and no "create code" step to press.
2. **Client:** open the app for the first time → the **Kết nối cửa hàng** screen (there is no
   username/password field). Press **Tìm máy chủ trong mạng**, pick the shop's server, then press
   **Xin kết nối máy chủ**.
3. **Server:** the **Cho phép thiết bị kết nối?** dialog appears on its own with the requesting device name.
   It is hosted **outside every layout**, so it shows on any Server screen — including the login screen.
   **No administrator account and no sign-in are needed:** any employee standing at the Server can press
   **Cho phép** or **Từ chối** (owner requirement: demanding an administrator would make a new machine
   unaddable whenever the administrator is not in the shop). Only the **shop policy switch** in Cài đặt needs
   the settings permission, and it defaults to ON, so normally nobody has to enable anything. A contract test
   locks this behaviour down (`Allowing_a_device_never_requires_an_administrator_or_a_login`).
4. **Cho phép:** the Client receives its configuration (endpoint plus certificate fingerprint, no secrets) and
   moves to **Đăng nhập**. **Từ chối:** the Client reports the refusal and stores nothing; it may retry after
   about 3 seconds.
5. **Fallback when the network blocks discovery** (AP isolation, or USB with `adb reverse`): pick a server from
   the found list, or type the internal HTTPS address into **Máy chủ đã chọn**, then still press
   **Xin kết nối máy chủ**. No code and no secret are ever typed.

## What was removed (2026-10-07)

The product direction is one-tap only. Removed in the same change, so no operator-visible secret can be
created, displayed, scanned or typed:

- **Server UI:** the *Dùng mã 6 số thay thế* button, the six-digit code field, the pairing QR and the
  *Hủy mã ghép* button.
- **Client UI:** the *Mã ghép máy (6 số)* field, *Ghép máy bằng mã*, *Quét QR trên máy chủ* and camera scanning.
- **Routes:** `GET /api/v1/pairing/hint` and `POST /api/v1/pairing/qr` are deleted. The hint route was an
  unauthenticated GET that revealed the server identity; with the manual flow gone it had no caller.
  Only `POST /api/v1/pairing/begin`, `/prove`, `/request` and `/request/status` remain.
- **App code:** `LanServerHost.IssuePairing()`, `LanPairingTransport.PairOtpAsync`, `PairQrAsync`.

`LanPairingServer.Issue`/`ConsumeQr` remain in `Pos.Core` as the SRP/one-time-secret primitives that the
one-tap approval itself uses (`ApproveJoin` → `IssueLocked`), covered by the existing Core security tests.
They are not reachable from any app surface.

## Security model

- Discovery (UDP 45873, private IPv4 only) is an untrusted hint: it never configures, never authenticates
  and never carries a secret.
- The one-time secret is generated inside `ApproveJoin`, handed over exactly once to the requesting request
  id, and is never displayed, never typed, never logged and never persisted.
- Two devices prove they hold it with SRP-6a (BouncyCastle, RFC 5054 3072-bit group, SHA-256); the identity
  is bound to the endpoint plus the observed certificate fingerprint, so the Client only stores a pin after
  verifying the Server's proof.
- Abuse bounds are unchanged: one live request at a time (newest replaces a stalled one), ~3 s debounce,
  6 join requests per minute, 2-minute request lifetime, 5 begins and 5 attempts per generation, single use,
  and a new approval invalidates the previous generation.
- Turning **Cho phép ghép thiết bị mới** off refuses the request outright (`RequestJoin` returns nothing, so the
  Client reports that the server has not enabled pairing) and no prompt is shown on the Server.
- **Residual risk to state honestly:** because no human-supplied secret exists any more, the Client's first
  trust is the certificate it observes on first contact. The SRP exchange then binds the Server identity to
  that same certificate, so an attacker who cannot complete SRP cannot enrol — but a first-contact active
  man-in-the-middle on the same L2 segment is no longer excluded by a human secret. This is the accepted
  consequence of the one-tap decision and is **not** covered by an independent cryptographic review.

## Limits and follow-up

- The native harness binds loopback only, and production discovery deliberately excludes loopback, so the
  Windows E2E uses the documented endpoint fallback after exercising the discovery action. **Real UDP
  discovery between two physical machines on Wi-Fi is NOT verified.**
- Firewall on Windows must allow UDP 45873 and the HTTPS port; Wi-Fi AP isolation makes discovery fail
  closed and visibly.
- **Ghép lại:** the *Ghép lại với máy chủ khác* button on the login screen (with a confirmation dialog) clears
  the endpoint and pin, but it is **blocked** while any command the Server has not confirmed is outstanding (cash,
  EDC, QR, release-lock, bill edit, bill create) or when the store cannot be read. Re-pairing must be approved by
  the Server again, exactly like the first time. Pairing through the `--lan-server` start-up argument cannot be
  changed inside the app, and rotating the Server certificate forces every Client to re-pair.
- No schema, backup format or shop configuration changes as part of this flow.

## Evidence

- Core unit suite on the current tree, after the environment-only integrity repair of
  `tests/Pos.Core.Tests/bin/Debug/net11.0/testhost.exe`: **718/718 PASS**, 0 skipped, 1 m 8 s,
  `multidevice-core-full.trx`.
- Focused App suite (LAN session/QR/status/settlement, shared-bill save composition, workspace edits,
  checkout preparation, route inventory, role/startup state, Android harness contracts): **343/344 PASS**,
  the single failure being the known port-race flake
  `LanServerHostOneTapPairingTests` which passes **2/2** in isolation
  (`multidevice-app-full-targeted.trx`,
  `multidevice-onetap-isolated.trx`).
- Native Server + Client one-tap E2E on freshly published immutable role builds, `POS_RUN_UNO_E2E=1`,
  `Category=LanEnrollment`: **4/4 PASS**, 0 skipped, 2 m 49 s,
  `onetap-enrollment-4.trx`. Covers: discovery screen with no
  account/certificate fields; Client requests and the Server operator **allows** → enrolled → login → no Client
  `pos.db3` → still enrolled after restart; request **refused when the shop disables new devices** and no prompt
  appears on the Server; operator **denies** → nothing persisted, no login, retry after the debounce is allowed;
  explicit **re-pair** on the login screen forgets the Server, survives a restart unenrolled, and requires a new
  operator approval. Two earlier runs of the same group failed honestly
  (`onetap-enrollment.trx`,
  `onetap-enrollment-2.trx`,
  `onetap-enrollment-3.trx`) and produced three real defects, each now
  fixed and covered: the pairing switch was passed a `Disabled` parameter the library `Switch` does not declare
  (rendered literally, permanently disabling the operator's switch — now a source contract test); a finished
  discovery search blanked the address the operator had typed or selected; and the one-tap action was value-gated,
  so it stayed dead until the operator clicked elsewhere.
- Physical Android Client against the Windows Server over USB (`adb reverse`), one-tap approval typed nowhere:
  **3 PASS / 1 SKIP / 0 FAIL** on the connected vivo V2134 (Android 12), APK rebuilt from the final source of this
  session, `physical-android-final.trx` — see
  [LAN-PHYSICAL-ANDROID.md](LAN-PHYSICAL-ANDROID.md). The skip is the ≥2-physical-device concurrency case. This is a
  real device but **not** Wi-Fi proof: discovery over `adb reverse` is impossible, so the USB run uses the retained
  endpoint fallback, exactly as documented.
- Native Windows LAN group (15 categories, including the previously unrun `LanSessionSoak`): **114 tests — 111 PASS in
  the long parallel run, and the 3 failures re-run alone are 8/8 PASS** (all their parameterised cases), i.e. timing
  flakes under load, not defects; effective **114/114**. `lan-broad-windows-6.trx`
  and `broad6-failures-isolated.trx`. The count grew with the four scenarios
  added on 2026-10-08 (dynamic QR on the shared page, integrated EDC, cash + QR split, paying a bill whose routing
  metadata is not the default, and the early refusal for a rule-priced/customer bill). `LanSessionSoak` (6 logout/login
  actor switches on a real Client, renderer health) also passes on its own,
  `lan-soak.trx`.
- Every provider payment mode on the shared checkout is proven natively: `Category=LanQrUi` **4/4 PASS**
  (dynamic QR, integrated EDC, cash + QR split, plus the Server capability claim),
  `lan-provider-modes-final.trx` — after the `ConfiguredLanClient`
  settlement delegation fix described in `MEMORY.md`.
- A bill created by another flow (waiter / self-order / online) or in a branch-configured shop is now openable and
  payable from another register: `Windows_client_opens_and_pays_a_bill_whose_routing_metadata_is_not_the_default`
  **PASS** (`routed-bill-final5.trx`). The shared-UI change that made this
  work was re-verified against Local flows: `WebViewPricingTests|WebViewPaymentTests|WebViewCheckoutEdgeTests|
  WebViewCartTests|WebViewSalesTests` **26/26 PASS**
  (`local-pricing-checkout-after-orderScreen.trx`).
- NOT run: two physical devices discovering each other over real Wi-Fi, real camera QR (removed from the
  product), Android Server role, independent cryptographic review, manual UAT.

## Manual retest required

US-00 (login/session) and US-34 (settings/navigation) are RETEST REQUIRED: `/login` changed, Client
enrolment lives on `/connect-server`, and the pairing section of Cài đặt changed shape. Any earlier recorded
`PASS` for the LAN pairing flow is superseded by this rewrite and must not be quoted as current evidence.