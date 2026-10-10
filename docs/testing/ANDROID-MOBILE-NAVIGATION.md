# Android mobile navigation — emulator verification

Owner: Development / Product QA. Historical Android verification 2026-10-04 against source commit `8d25687`, development version 1.0.0/build 1, schema 1. **Partial automated evidence only; independent manual UAT remains RETEST REQUIRED.**

**2026-10-09 focused WebView regression (historical):** mobile dock test holds a press and asserts computed transform/scale stay `none` and tile stays 40×40 px; actual menu editor `FieldError` elements are asserted at 12 px. Both focused WebView cases passed 2/2 on that Local Debug publish. This is desktop WebView pointer coverage, not Android touch or physical-device acceptance.

**2026-10-10 shared typography correction:** the runtime `--font-sans` token now selects the bundled Manrope faces; page titles use the same 20px/27px scale across breakpoints. The rebuilt Windows WebView design + mobile-nav selection passed 50/50, with FieldError assertions included; explicit `.ui-page-title`/loaded-font checks passed 3/3 on each Tailwind 3 preview and v4 rollback host at 639/640/1440px. The current-source physical Android suite now passes 6 executable cases with one multi-device NotExecuted, including FieldError/aria and held-touch/no-zoom on the updated APK; it is installed via `install -r` only and ADB reported `device` after the run. Old emulator screenshots remain historical; independent manual UAT, TalkBack, native IME/safe-area/rotation and second-device checks are still **RETEST REQUIRED**. No config/schema/backup/installer impact.

## Isolation and environment

- Local role, Debug embedded x64 APK; temporary test-only package identity `com.beansandbills.pos.navuat`. The distributed identity `com.beansandbills.pos` and its existing data were not replaced.
- OrkoiApi35 emulator, Android API35, 1080×2400 physical pixels at density 420. Actual WebView viewport 412×842 CSS pixels, DPR 2.625.
- SDK tools and system images were split across two existing SDK roots. The emulator needed the complete system-image directory explicitly via `-sysdir`; no SDK, certificate or ACL changes were made.
- Playwright 1.62 CDP attachment used `NoDefaults=true`: default context management is unsupported by Android WebView. Scratch runner is [Program.cs](../../artifacts/android-nav-probe/Program.cs); this is a diagnostic runner, **not** the designated feature E2E suite.
- No production/customer data or credentials. Only a synthetic first administrator and open shift were created; coupon editing was cancelled before save.

## Observed checks

| Check | Result | Evidence |
|---|---|---|
| Fresh setup → Login | Destination and visible login form verified | [setup state](../../artifacts/android-nav-evidence/setup.json) |
| Login → Open Shift | Destination and opening-cash field verified | [login state](../../artifacts/android-nav-evidence/login.json) |
| Open Shift → Store Setup | Destination reached, error UI hidden | [shift state](../../artifacts/android-nav-evidence/shift.json) |
| Functions → Promotions → Add Coupon | Bottom bar and destination headings verified; coupon input visible | [editor screenshot](../../artifacts/android-nav-evidence/navigation.png) |
| Native input tap and Android soft keyboard | `adb input` entered `ANDROIDNAV`; DOM value verified; keyboard reported shown | [native keyboard screenshot](../../artifacts/android-nav-evidence/native-ime.png), [DOM state](../../artifacts/android-nav-evidence/keyboard.json) |
| Cancel coupon editor | Modal hidden; empty coupon list remained, no coupon saved | [cancel state](../../artifacts/android-nav-evidence/cancel.json) |
| Native bottom-tab touch | Actual Android tap opened `/functions`; heading and `aria-current=page` verified | [native-tab state](../../artifacts/android-nav-evidence/native-tab.json), [screenshot](../../artifacts/android-nav-evidence/native-tab.png) |

The app PID remained 3421 during this short session. This is not a background-lifetime/reboot/soak claim.

## Rerun after the shared-host and open-bill fixes (HEAD after "Serialize open-bill saves")

Rebuilt the same isolated test-only package (`android-nav-isolated2`) including the POS compiler-bridge batching and serialized open-bill saves. Same emulator/probe and the same sequence passed again: setup, login, open-shift, Functions→Promotions→Add Coupon, native tap + soft-keyboard entry (`mInputShown=true`, DOM value `ANDROIDNAV`), cancel with no coupon saved, and native bottom-tab touch to `/functions` ([IME rerun screenshot](../../artifacts/android-nav-evidence/native-ime-rerun.png)). This time no System UI ANR appeared. Evidence files named above are overwritten by this rerun; the first-run narrative above stays accurate for its own session. The Cart→Checkout/Bills race fixed on Windows was NOT exercised on Android. First attempts to boot the emulator failed with "not enough disk space" (free space had dropped to 1.15 GB); only this session's superseded diagnostic publish folders under `artifacts/` were deleted to recover space. Package and adb forward removed; owned emulator stopped.

## Failures and limitations retained

- Setup/login/shift document transitions reproduced the known `Identifier 'channel' has already been declared` and `Blazor has already started` errors. Routes continued in this run, but that **does not resolve** the renderer/duplicate-bootstrap defect. See [setup browser log](../../artifacts/android-nav-evidence/setup-browser.log) and [shift browser log](../../artifacts/android-nav-evidence/shift-browser.log). No `forceLoad` or auth behavior was changed.
- Initial native keyboard attempt was obstructed by an emulator **System UI isn't responding** dialog. The screenshot is retained [here](../../artifacts/android-nav-evidence/native-keyboard.png). After choosing Wait, the subsequent tap/input check worked. The first attempt is not passing evidence and no app-root-cause conclusion is established.
- Keyboard screenshot proves input visibility and text binding only. It does not prove Save/footer reachability with IME open, every field, landscape/rotation, safe-area behavior on physical hardware, TalkBack, or manual touch usability.
- Real phone/tablet, signed production package, lower API levels, LAN Client/Server navigation parity, hardware checkout, independent UAT and deployment dry-run remain NOT RUN / RETEST REQUIRED.
- At this run's source baseline Windows expanded verification had three failures. A subsequent POS compiler-bridge fix passed those flows but expanded mobile/promotion/pricing verification remained47/48 with one Cart→Checkout gateway conflict; see [mobile E2E evidence](MOBILE-NAVIGATION-E2E.md). The Android sequence was rerun after the bridge change (see the rerun section) and a later Windows expanded run passed 48/48 after the open-bill save fix. Physical-device and manual checks remain required.

## Cleanup and impact

Removed the test-only package and its synthetic data, removed the exact loopback adb forward, and stopped the owned emulator. No original POS app uninstall, data clear, or role replacement was performed. Local screenshots and diagnostic evidence are retained under artifacts.

Product configuration, secrets, schema, installer identity, backup format, rollback compatibility and operator workflow: **No change in this verification increment**. The test-only package ID is not a deployment recommendation. Existing operator/support guidance and manual US27/US34 checklists remain applicable; do not restore manual PASS from these results.
