# Portal workflow design acceptance

Owner: Development / Product QA. Status: RETEST REQUIRED.

Selected concept: sample 03, Workflow, white/navy, flat compact. Applies to `/` and `/concept/sand`; the existing sand URL is retained. Components are shared rather than copying the preview into the home page. Preview-only header and source footer are omitted on the home page. No fabricated transactions or playable-video control. Media is an explicit static placeholder until real approved assets exist.

Review: desktop and narrow viewport; heading, navigation and focus; pricing/download/support links; enabled and unavailable subscription notice; reload; navigation to other portal pages and back; flat borders/no shadows/no gradients; no duplicated headers; absent fake orders. Media unavailable state must remain clearly labelled and not pretend to play. No permission, concurrency, payment persistence, audit, schema or backup behavior introduced. Payment/account/license regression must be rerun because the public home layout changed; historical homepage/browser acceptance is RETEST REQUIRED.

Deployment/configuration/operator/support/backup: No new environment variables, settings, secrets, migrations or backup format. Rebuild and restart the portal; no POS binary change. Customer site navigation and purchase destinations remain unchanged. No operator training workflow change. Do not claim visual or E2E acceptance from HTTP checks.
