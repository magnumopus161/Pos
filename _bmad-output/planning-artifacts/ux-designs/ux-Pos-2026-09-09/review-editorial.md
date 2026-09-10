# Editorial Review — Beans & Bills UX Spines

These documents help UX, architecture, and delivery teams implement a trustworthy commercial Website and Portal without inventing visual, interaction, state, or accessibility rules.

**Structure model:** DESIGN.md is a design-system reference; EXPERIENCE.md is a strategic UX contract with reference tables.

| Pass | Original Text | Revised Text | Changes |
|---|---|---|---|
| structure | DESIGN.md §Components (~470 words) | PRESERVE | The 20-item visual contract mirrors the behavioral component table and supports source extraction; no reduction. |
| structure | EXPERIENCE.md §Information Architecture (~1,200 words) | PRESERVE | Three role-separated surface matrices are required for surface closure; merging them would obscure authorization boundaries. |
| structure | EXPERIENCE.md §State Patterns plus product-specific state sections (~700 words) | PRESERVE until story-level state matrices exist | Apparent overlap reinforces commercial safety and prevents generic retry behavior from overriding payment/entitlement rules. |
| structure | EXPERIENCE.md §Mock Coverage (~110 words) | PRESERVE | Records the deliberate headless decision and gives future visual-production priorities. |
| prose | “payment, License, Device, readiness, and support events” | Preserve | Capitalization follows PRD glossary nouns rather than ordinary prose; consistency is more valuable than sentence-case preference. |
| prose | “The spines win on conflict with future mockups.” | Preserve | This conflict rule is load-bearing for downstream consumers, not editorial throat-clearing. |

**Summary:** No blocking structural or prose issue. The 1,523-word DESIGN.md and 4,330-word EXPERIENCE.md are intentionally explicit for machine and human downstream consumers; no safe reduction is recommended before story decomposition.
