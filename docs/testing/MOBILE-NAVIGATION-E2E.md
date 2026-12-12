# Mobile and narrow-window navigation acceptance

**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA /
Development · **Status:** partially automated, **manual acceptance not signed off** · **Last verified:** 2026-12-12

This replaces the retired WebView navigation record. The Blazor/WebView shell, its `WebViewMobileNavigationTests`
group, the 768 px Blazor breakpoint matrix and the Unpoly `aria-current` investigation no longer exist in the
product; do not look for that evidence.

## What the narrow layout does today

- Below 768 px the shell switches to a bottom navigation bar of quick actions plus a **Chức năng** button that
  opens the remaining functions grouped by category. There is no hamburger menu and no navigation pane.
- Visible tabs vary with permissions, licence state and enabled feature modules, so two accounts can see two
  different bars on the same device.
- A hidden function cannot be reached by typing its route: the shell redirects to access denied. Narrow-layout
  tests must drive **Chức năng**, never a URL.
- The cart, checkout and dialogs are single-column and must stay scrollable with a soft keyboard open.
- Density, header and typography do not change with width; only layout constraints (columns, scrolling, max
  height) may.

## Automated coverage

| Group | What it proves | How to run |
|---|---|---|
| `UnoNarrowWindowTests.NarrowWindow_CheckoutAndDenseFormsStayOperable` | At 1024×640 and back at 1500×900 the checkout and dense forms stay operable: fields reachable, buttons hittable, no clipped dialog, no horizontal overflow. | `POS_RUN_UNO_E2E=1`, `--TestCaseFilter:"FullyQualifiedName~UnoNarrowWindowTests"` |
| `UnoNavigationAndMenuTests` | Navigation list, `Chức năng` grouping and permission-dependent tab visibility. | same opt-in, filter on the class |
| `UnoRoleMatrixTests` | Which entries each of six permission bundles may see. | same opt-in, filter on the class |

The Windows desktop harness resizes a real window; it is **not** a phone. Android rendering, safe-area insets, the
on-screen keyboard, rotation and real touch targets remain manual.

## Manual cases (all `NOT RUN` unless a run is recorded)

| ID | Group | Must do | Must see |
|---|---|---|---|
| MOB-01 | Happy path | On a real Android device (or a Windows window below 768 px), open the sales screen and navigate to five functions through the bar and **Chức năng**. | Every reachable function loads, the active tab is obvious, and the cart is not hidden behind the bar. |
| MOB-02 | Invalid/boundary | Enter a function's route directly while it is hidden; open a dialog on a 320 px-wide window. | Access denied; the dialog fits with its actions reachable and scrollable. |
| MOB-03 | Disabled/unavailable | Sign in as an account with a stripped role, and disable one module, then re-check the bar. | Only permitted functions appear; the hidden route denies; no empty tab group. |
| MOB-04 | Permission denial | Sign in as a cashier and try to reach settings/reports/users through **Chức năng**. | The entries are absent and the route denies. |
| MOB-05 | Restart/offline | Rotate the device, background/foreground the app and restart offline. | The layout re-flows, state survives, the active function is preserved or returns to the sales screen with no data loss. |
| MOB-06 | Soft keyboard and safe area | Focus a field near the bottom, open the keyboard, and scroll. | The focused field stays visible; no element hides under the keyboard or a notch. |
| MOB-07 | Text scale and reduced motion | Set 200% text scale and reduced motion in the OS, then re-walk the shell. | Nothing clips or overlaps; reduced motion is honoured; the bar stays usable. |

## Known limitations

- No physical mobile navigation run is recorded for the Uno build; the Android emulator matrix (small phone, large
  phone, tablet, landscape) has not been executed.
- Screen-reader behaviour on Android and TalkBack/VoiceOver labels for the bottom bar are unverified.
- The 1024×640 automated case is a desktop window, not a device screen.
