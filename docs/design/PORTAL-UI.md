# ORKOI licence portal — visual direction

**Applies to:** `src/Pos.Portal.Web` only · **Owner:** Product / Design · **Status:** implemented, owner visual review
outstanding · **Last reviewed:** 2026-12-12

## Product truth

Visitors are small café and eatery operators evaluating a Windows cashier; existing licence owners come back to retrieve
a licence. The subscription pilot is off by default, so most visitors see a catalogue and an account entry point rather
than a checkout. No Android cashier release, no public installer mirror and no cloud dashboard are claimed anywhere.

## Direction contract — "sổ quán" (shop ledger)

**Thesis.** The site looks like the paperwork of a well-kept shop: warm paper ground, ink-dark type, one deep spruce for
action, brass for rules and numbering. Flat: no shadow, no gradient, no raster imagery, hairline borders and 2 px
corners. A display serif states the promise; a grotesque and a mono carry the body, prices and identifiers.

**Own world.**

| Token | Value |
|---|---|
| Paper (page) | `#f3efe4` |
| Surface (cards, inputs) | `#fffdf6`, 1 px border `#dcd5c4`, radius 2 px / 3 px |
| Ink / soft ink / muted | `#191813` / `#3d3a31` / `#665f52` |
| Primary action | `#191813` fill, `#fffdf6` text; hover spruce `#1d4034` |
| Accent | brass `#8d5f22` for kickers, numbering, emphasis italics and focus ring |
| Footer / CTA band | spruce `#1d4034` with `#e6e9e2` text |
| Destructive / positive | `#8a2f21` / `#1f5c3f` with tinted alert surfaces |
| Type | display `EB Garamond` (600), UI `Be Vietnam Pro`, numbers and labels `JetBrains Mono` — all self-hosted in `wwwroot/fonts` |

**Story.** Statement → what it is → three operational promises → plans → first-year setup packages → install guide.
Every page ends with a direct route to pricing, download or support; no page requires JavaScript.

**First viewport.** A cream sticky header with the brand, an uppercase mono tagline and six text links (the last one is
the spruce "Tải về" action). The hero is asymmetric: section kicker, serif statement with a brass italic second line, one
lede, two actions and a three-cell mono stat strip on the left; a bordered "phiếu bán hàng" receipt on the right. Below
the fold, a numbered three-column band and a spruce CTA band.

**Form.** Static HTML with one server-side placeholder pass (`{{key}}`, `<!--if key-->`, nestable). Controls are the shared
primitives in `wwwroot/portal.css` (`.ui-card`, `.ui-field`, `.ui-input`, `.ui-btn`, `.ui-badge`, `.ui-alert`, `.portal-kv-box`,
`.portal-list`). Page-specific classes may only constrain layout (width, columns, scrolling); typography, colour and
spacing come from the shared primitives.

## Rules that keep it consistent

- Flat surfaces, 1 px borders, no shadow, no gradient, no oversized control.
- One heading scale per page; only the hero and page `<h1>` use the display serif, and both step down below 720 px.
- Every form control has a `<label for>`; errors appear next to the field with `aria-invalid="true"`.
- Copy never promises a trial download, an encrypted database or a cloud feature that does not exist.
- Accessibility: visible brass focus ring, skip link, semantic headings, `aria-current="page"` on the active nav item and
  the price-period toggle, `role="status"`/`role="alert"` for notices, no horizontal overflow at 320 px.
- Blocks in the templates nest (the renderer pairs every `<!--if-->`/`<!--unless-->` with its own end marker); keep the
  markers balanced when editing.

## Known gaps

- The browser E2E walks `/`, `/pricing`, `/download`, `/guides/install`, `/contact`, `/don-hang`, `/account`,
  `/admin` at 320/390/1440 px and asserts no horizontal scroll; a human visual review of the remaining states
  (signed-in account, authorized admin tables, release cards with real uploads) is still outstanding.
- No raster screenshot baseline is stored in the repository.
- `portal-site.css`, `portal-flat.css`, `design-samples.css` and `portal-v3-preview.js` are leftovers from the retired
  preview switches and are no longer linked by the layout.
