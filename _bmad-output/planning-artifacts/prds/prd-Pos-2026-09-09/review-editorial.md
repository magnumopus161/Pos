# Editorial Review — Beans & Bills Commercial Web Platform

This document exists to help product, UX, commercial, operations, security, architecture, and delivery readers agree on what the Commercial Platform must achieve and what must remain blocked until evidence exists.

**Structure model:** Strategic/Context (Pyramid)

| Pass | Original Text | Revised Text | Changes |
|---|---|---|---|
| structure | §15.3 Assumptions index (~179 words) | PRESERVE in §15.3 | Although it repeats assumptions, the roundtrip index is operationally useful for downstream review; no reduction. |
| structure | §4 Glossary (~393 words) before §5 Features | PRESERVE in place | Domain terms are specialized and reused heavily; moving the glossary would impair downstream extraction. |
| structure | §6 Information Architecture (~128 words) | MOVE after §11 MVP Scope | The screen map is easier to interpret after the reader knows the MVP boundary; saves no words. |
| structure | §10 Non-Goals and §11.2 Out of Scope (~200 words combined) | MERGE only duplicate concepts; retain permanent non-goals separately from MVP deferrals | Distinguish “never part of this product” from “not in MVP”; estimated reduction 25–35 words. |
| structure | §15.1 Decisions and §15.3 Assumptions | CONDENSE repeated commercial-model wording while preserving assumption traceability | The same decision is stated twice for different purposes; cross-reference rather than restate; estimated reduction 35–50 words. |
| prose | “operate, and renew Beans & Bills POS” (§0) | “onboard, support, and renew Beans & Bills POS” | “Operate” can imply that the Website runs merchant POS operations, contradicting the Non-Goals section. |
| prose | “trust and readiness operating system” (§1) | “trust and readiness platform” | Avoids confusion with the product’s Windows operating environment while preserving the thesis. |
| prose | “complete ordinary non-provider operations” (NFR-4) | “complete ordinary operations that do not call an external provider” | Replaces compact jargon with a precise boundary. |
| prose | “General Availability claims remain blocked” (§7.2) | “The Website must not claim General Availability” | States the actor and prohibited behavior directly. |

**Summary:** 9 recommendations across a 6,530-word PRD. Accepting all reductions would save approximately 60–85 words (about 1.0–1.3%). The document is intentionally detailed for downstream extraction; aggressive shortening would reduce requirement clarity.
