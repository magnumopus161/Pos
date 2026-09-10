# Story 1.1 Review Results

Date: 2026-09-10

## Blind Hunter Findings

- Registration POST endpoint could be ambiguous with the Razor component route; triage: patch; fixed with explicit endpoint order in `src/Pos.Commercial.Web/Program.cs`.
- Allowed `/fit/resume` return intent had no route implementation; triage: patch; fixed with `src/Pos.Commercial.Web/Components/Pages/JourneyPlaceholder.razor`.
- The initial migration created IdentityAccess/Platform tables without explicitly enabling or forcing PostgreSQL row-level security; triage: patch; fixed with RLS enable/force policies.
- RLS was documented as implemented but not directly asserted by integration tests; triage: patch; fixed with catalog assertions in `tests/Pos.Commercial.IntegrationTests/PostgresIdentityAccessTests.cs`.
- Oversized safe-return rejection was specified but only covered indirectly; triage: patch; fixed with a unit test in `tests/Pos.Commercial.Tests/IdentityAccessTests.cs`.
- Production OIDC provider selection remains a procurement/security decision rather than an in-repo adapter; triage: defer; documented as a deployment gate.
- Organization and membership scoping is intentionally absent from this slice; triage: reject; owned by later Epic 1 stories.
- Full WebView desktop E2E was not run; triage: reject; Commercial Web slice is covered by focused Playwright and PostgreSQL tests per project policy.
- Manual UAT and clean-machine deployment dry run are not automated evidence; triage: defer; documented as GA handoff requirements.
- Token-at-rest persistence beyond protected authentication tickets is intentionally not expanded; triage: reject; Story 1.1 does not introduce provider-token business use.

## Edge Case Hunter Findings

```json
[
  {
    "finding": "Allowed return intent /fit/resume caused a 500/failed navigation because no route existed.",
    "classification": "patch",
    "resolution": "Added the /fit/resume journey placeholder route and verified the Playwright registration path."
  },
  {
    "finding": "POST /account/register could match both the endpoint and Razor component route.",
    "classification": "patch",
    "resolution": "Set explicit endpoint order on the POST mapping and reran E2E."
  },
  {
    "finding": "Oversized returnUrl boundary was not asserted as a unit-level edge case.",
    "classification": "patch",
    "resolution": "Added an oversized return-intent test."
  },
  {
    "finding": "RLS claims could drift from schema reality because the migration did not enable/force RLS.",
    "classification": "patch",
    "resolution": "Enabled/forced RLS on Story 1.1 protected tables and asserted pg_catalog flags."
  }
]
```

## Verification Gap Findings

- Gap: PostgreSQL RLS was claimed but not initially verified. Resolution: migration now enables/forces RLS and integration tests assert the database catalog state.
- Gap: `/fit/resume` return journey was accepted by validation but originally lacked route evidence. Resolution: placeholder route added and Playwright E2E passes.
- Gap: Oversized return intent had no explicit unit test. Resolution: `Oversized_return_intent_is_rejected` added and Commercial unit tests pass.

## Final Review Disposition

All patch-class findings identified during local review were fixed and re-verified. Deferred items are operational/provider/human UAT gates already documented outside automated Done evidence. Rejected items are outside Story 1.1 scope by the approved frozen intent.
