# ORKOI licence portal — visual direction

**Applies to:** `src/Pos.Portal.Web` only · **Owner:** Product / Design · **Status:** implemented, owner visual review
outstanding · **Last reviewed:** 2026-12-12

## Product truth

Visitors are small café and eatery operators evaluating a Windows cashier; existing licence owners come back to retrieve
a licence. The subscription pilot is off by default, so most visitors see a catalogue and an account entry point rather
than a checkout. No Android cashier release, no public installer mirror and no cloud dashboard are claimed anywhere.

## Direction contract

**Thesis.** A calm, flat product site for a local-first till: cream ground, white cards, one terracotta accent, no
shadows, no gradients, no illustration gimmicks. The shop owner sees what the software does, what it costs and how to get
it, in that order.

**Own world.**

| Token | Value |
|---|---|
| Background | `#f6f4ef` (warm cream) |
| Surface | `#ffffff` cards, 1 px border `#e4dfd3`, radius 14 px |
| Foreground / muted | `#1b1a17` / `#6b6659` |
| Primary action | `#1b1a17` on cream text `#f8f6f1` |
| Accent | `#a4552f` (terracotta) for the hero emphasis and alert borders |
| Destructive | `#b3261e` |
| Radii / spacing | 14 px cards, 10 px controls, 1 rem grid gap |
| Type | System UI stack (`system-ui, -apple-system, "Segoe UI", sans-serif`); no web font, no CDN |

**Story.** Hero → what it is → plans → first-year setup packages → install guide. Every page ends with a direct route to
pricing, download or support; no page requires JavaScript.

**First viewport.** A sticky-free header with the brand and five text links, a two-column hero (statement plus two calls
to action on the left, demo placeholder card on the right), then three compact feature cards. On a phone the demo card
follows the copy and the header links wrap.

**Form.** Static HTML with one server-side placeholder pass (`{{key}}`, `<!--if key-->`). Controls are the shared
primitives in `wwwroot/portal.css` (`.ui-card`, `.ui-field`, `.ui-input`, `.ui-btn`, `.ui-badge`, `.ui-alert`). Page-specific
classes may only constrain layout (width, columns, scrolling); typography, colour and spacing come from the shared
primitives.

## Rules that keep it consistent

- Flat surfaces, 1 px borders, no shadow, no gradient, no oversized control, no raster imagery.
- One heading scale per page; the hero title is the only 2.4 rem text and drops to 1.75 rem below 640 px.
- Every form control has a `<label for>`; errors appear next to the field with `aria-invalid="true"`.
- Copy never promises a trial download, an encrypted database or a cloud feature that does not exist.
- Accessibility: visible focus ring (`2px` accent), semantic headings, `aria-current` on the price-period toggle, and a
  status role for the pilot-off notice.

## Known gaps

- The pages were re-checked live after the plain-HTML rewrite for `/` and `/pricing` only; the remaining routes
  (`/account`, `/don-hang`, `/admin`, `/guides/install`, `/download`, `/contact`, `/design-options`, `/concept/*`) have not
  been reviewed visually.
- No narrow-viewport (≤390 px) screenshot review has been recorded since the rewrite.
- The pre-rewrite design notes and the `_design/portal-direction-c.png` sketch are historical and are not site assets.
