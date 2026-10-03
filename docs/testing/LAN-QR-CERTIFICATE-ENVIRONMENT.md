# Native LAN Server certificate execution environment

Development/schema1/protocol2. Owner: Development / test-environment operator. Verified2026-10-03.
**Status: exact test-EXE environment repair explicitly authorized and verified; HTTPS/native E2E rerun IN PROGRESS, QR feature acceptance remains incomplete.**

## Subsequent direct user authorization / bounded repair

After the blocked checkpoint below, the user explicitly selected permission to change only relevant Server/Client/testhost EXEs to Medium, retain original state, and rerun tests. A second explicit approval authorized this exact unsigned repair script through a process-local execution-policy exception after RemoteSigned rejected it. No machine/current-user execution policy was changed.

Fresh Debug immutable role publishes succeeded before mutation. [Bounded repair/restore script](../../artifacts/qr_runtime_diagnostic/set-test-exe-integrity.ps1) restricts targets to exactly:

- `artifacts/qr_settlement_e2e/LanServer/Pos.App.exe`
- `artifacts/qr_settlement_e2e/LanClient/Pos.App.exe`
- `tests/Pos.App.Tests/bin/Debug/net10.0-windows10.0.19041.0/testhost.exe`
- `tests/Pos.E2E.Tests/bin/Debug/net10.0-windows10.0.19041.0/testhost.exe`

These four file labels were changed from inherited Low to explicit Medium and reread/verified. Owner/group/DACL were compared before/after and unchanged. Workspace/directory labels remain unchanged. No elevation, registry, token, key-store permissions, certificate data, production profiles, TLS/pin, signing, or machine mitigation change occurred. Original label descriptors + binary SHA256/non-label metadata are saved in the local diagnostic snapshot `exe-integrity-backup-867c25ac013d4f699521dd45e51944fd.json`; do not publish its local identity metadata. Restore refuses changed EXEs, writes only original labels and verifies them exactly. First script invocation was rejected before changes; approved one-process retry succeeded. New rebuilds may inherit Low again and invalidate hashes; do not automatically relabel other files or reuse an old snapshot on a new binary.

Authorized invocation used `powershell.exe -NoProfile -ExecutionPolicy Bypass -File` for this script only; this is explicit user-approved local test-environment action, not a deployment flag or general security workaround. To restore the unchanged binaries, the corresponding exact invocation is:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'C:\Users\nguye\Desktop\codes\Pos\artifacts\qr_runtime_diagnostic\set-test-exe-integrity.ps1' -RestoreSnapshot 'C:\Users\nguye\Desktop\codes\Pos\artifacts\qr_runtime_diagnostic\exe-integrity-backup-867c25ac013d4f699521dd45e51944fd.json'
```

Following sharedtitlebarasset repair/republish, Server/ClientEXEs inheritedLowagain; sameauthorizedrepair rerun saved the CURRENT snapshot listedabove. AlreadyMediumtesthostlabels were leftunchanged and theircurrentMediumstate captured. Thus current restore returnsroleEXEsLow but retainsalready-authorizedMediumtesthosts; exactoriginalLowtesthostlabels remain in prior snapshot `exe-integrity-backup-e6ad64c07ada42838937908ea0ba7410.json` (hashguard stillrequired), which cannot be used forreplacedroleEXEs. Scriptnow supports explicit `-RestoreOnly` allowlisted filepaths, preflights allselectedhashes beforeanyrestore. To restoretesthosts tooriginalLow, selectONLY those2 fromold snapshot; neverapplyoldroleentries tonewbinaries. Thisoptionalrestorepath has not been executed in this session. Noautomaticall-or-nothingoldsnapshotrestore onto newbinaries.

Real HTTPS/certificate/QR/guard contracts **67/67passed**, [TRX](../../tests/Pos.App.Tests/TestResults/lan-qr-https-final-contracts.trx). FreshactualServer+Client QR unfunded/funded-withoutcommit smoke **1/1passed**, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-titlebar-publish-smoke.trx). Completefeature source expanded25 cases/build0warnings/errors; fullfeature+downstream run inprogress. No feature PASS inferred from label repair.

Continuation-round3 recheck: nativeServerEXE LowMandatoryLabel remains; same synthetic apphostRID4096 stillfails0x80090010, dotnet-hostRID8192 still succeeds. Full feature TRX counters were reread: total19/executed19/passed0/failed19/skipped0. Repeated unchanged blocker means further blind flag changes/repeated19-startup-failure runs do not advance acceptance. Await supported authorized environment provision, not automatic label/security bypass.

## Established evidence

1. Native Server executable exits0xc000027b; redacted startup attachment locates underlying0x80090010 at PFX import before listener startup.
2. Independent synthetic .NET10.0.11 console EXE also fails persisted current-user CNG key creation, modern and legacy PFX imports. Same assembly through standard dotnet host succeeds, before and after await.
3. Read-only GetTokenInformation(TokenIntegrityLevel): failing EXE RID4096 (Low); successful dotnet process RID8192 (Medium). Both have no thread impersonation, same checked session/elevation/AppContainer/restricted flags. These latter flags alone did not expose mandatory integrity.
4. Read-only file label inspection confirms Low Mandatory Level (inherited/no-write-up) on workspace root, synthetic EXE and published native Server EXE. SYSTEM/user DACL FullControl does not override MIC.
5. Microsoft documents that an EXE is launched at the minimum of caller integrity and executable integrity; Low processes cannot write Medium objects even with discretionary FullControl: [Mandatory Integrity Control](https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control). This explains the process-image differential without alleging a blanket unsigned-executable prohibition.

Synthetic diagnostic source is [Program.cs](../../artifacts/qr_runtime_diagnostic/Program.cs). It uses only disposable synthetic certificate/key data and prints integrity RID, non-sensitive process policy and module metadata. No merchant key/provider secret/customer data is read. Any created synthetic persistent key is removed by its exact key object, never by broad filesystem/key-store cleanup.

## What does NOT fix the environment

- Running the same Low-labelled EXE from normal PowerShell or as Administrator: Windows still constrains new process to executable integrity. Previous external-run suggestion did not account for the executable label and is superseded.
- Adding user/SYSTEM FullControl when already present: MIC is checked separately from DACL.
- Changing X509CertificateLoader to its legacy constructor, UserKeySet, preserving provider or swapping RSA implementations: all still fail under the Low-labelled EXE.
- EphemeralKeySet: import succeeds but Windows HTTPS handshake failed; experiment reverted, not an accepted product fallback.
- Changing .NET patch version, async/thread ordering, environment runtime-root variable: not supported as root cause by evidence.
- Changing CET compatibility: actual shadow-stack policy changed in disposable-only A/B but import still failed. Default protection was restored; no POS/OS protection changed.
- Launching Windows MAUI DLL through dotnet: native startup failed before diagnostic handler, temporary runner alternative reverted ([failed diagnostic TRX](../../tests/Pos.E2E.Tests/TestResults/lan-qr-dotnet-host-smoke.trx)). Console differential is diagnostic, not a deployable POS workaround.

## Historical blocked checkpoint / prerequisites (superseded by explicit scoped authorization above)

The test-environment owner must provision an **authorized, non-Low-Integrity build/execution environment** through the supported harness/Windows environment setup. Current session file policy reports full access but does not remove existing inherited Low executable labels. Do not confuse writable files with an unrestricted process token. Root origin of the label has not been independently established beyond observed inherited workspace state.

This investigation did not raise integrity labels, remove Windows security entries, impersonate another token, copy/sign/rename an executable to bypass policy, elevate, alter machine/user crypto permissions, disable Defender/mitigations, move the checkout, trust a new certificate or change TLS.

Once a legitimate environment has been provisioned:

1. Confirm native Server EXE starts at expected Medium integrity, not merely a successful dotnet console launch. Record environment identity without personal SID/key contents.
2. Freshly publish matching immutable Debug Server/Client roles; preserve production profiles. Diagnostic helper refactor currently exists in source but is not in old frozen role artifacts.
3. Execute pinned HTTPS host/certificate restart tests; same Server PFX/pin must survive restart, missing/corrupt protected password must remain fail-closed.
4. Run all19 QR settlement/receipt E2E with POS_RUN_WEBVIEW_E2E=1, and affected cash/EDC/auth/restart/downstream flows. Retain complete pass/failure evidence.
5. Creation/provider/operator QR UI/SecureStorage workflows, physical/live/signed deployment/manual US01/25/33 remain separate open acceptance gates. Do not infer feature Done from infrastructure recovery.

[Feature gate and exact TRX inventory](LAN-QR-SETTLEMENT-E2E.md). No customer configuration/schema/backup-format change; authoritative PFX/DPAPI wrapper/SQLite and Client SecureStorage remain untouched.
