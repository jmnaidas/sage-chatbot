# M1A Desktop Corrections and Visual Foundation — consolidated report

> Current acceptance reconciliation (2026-11-28): see [M1A final acceptance](m1a-final-acceptance.md). Owner evidence is 24 PASS / 0 FAIL / 1 initially unconfirmed. The matrix below is reconciled; other dated observations remain historical. Owner subsequently approved A12 deferral and A30 temporary deviation through M6: **M1A — CLOSED WITH APPROVED EXCEPTIONS**. See [official closure](m1a-closure.md). Prior BLOCKED statements below are historical recommendations, superseded by that decision.

Date: **2026-11-27, Asia/Manila**. Scope: the bounded owner correction package only. This report supersedes the initial acceptance matrix while preserving its historical evidence.

## A. Executive summary

Implemented a process-lifetime global-hotkey receiver with error diagnostics and explicit conflict fallback; one integrated native icon header; an original transparent WPF Buddy placeholder; local SVG/ICO Chat Emblem/Buddy assets; safe Identity provisioning with retry/cancellation; and clearer two-terminal startup instructions. The approved architecture, authentication, bridge restrictions, one persistent WebView2, static export and simulated SSE remain intact.

**Recommended overall status: M1A BLOCKED — owner verification of the revised widget/tray and remaining physical Windows cases is required.** Current default/fallback hotkeys work in live tests. No M1B or M2 implementation began. M2 design requirements are documented only.

The owner confirmed the earlier API startup, browser, native widget/interaction, Mini, Full and simulated responses. This is recorded as owner evidence, not replaced by a claim that every corrected visual behavior was physically tested.

## B. Global shortcut investigation

### Evidence and cause boundary

The old running Sage process occupied Ctrl+Shift+Space: an independent RegisterHotKey probe returned false / **Win32 1409**; Ctrl+Alt+Space succeeded. After that process exited, both combinations registered successfully. Therefore the observed conflict was Sage's own registration, not proof of a persistent external conflict.

The original code inspected only a Boolean return, did not declare SetLastError, had no fallback, registered on the widget's SourceInitialized event, and supplied no receipt/cleanup diagnostics. **The precise historical reason for the owner's failed activation was not conclusively reproduced.** It would be inaccurate to claim that an external conflict or hidden-window handle destruction was proven. The initial report's in-app shortcut check was insufficient to establish the owner's cross-application scenario.

### Correction

`GlobalHotkey` owns a message-only HWND for the whole desktop lifetime, independently of Widget/Mini/Full/Hidden. It registers once on the UI thread, captures the actual Win32 result immediately, uses MOD_NOREPEAT, validates received ID/modifiers/key, dispatches activation onto the WPF dispatcher, and unregisters/disposes on Exit. No global keyboard hook or broad monitoring exists.

Default: **Ctrl+Shift+Space**. Only error 1409 triggers **Ctrl+Alt+Space**. If a preferred binding is explicitly configured as the alternative, the default is its conflict fallback. Other errors and invalid configuration remain visible failures rather than silent substitutions. Set `SAGE_HOTKEY` before launch; Ctrl/Alt plus A–Z, Space or F1–F12 is supported, with optional Shift. Restart to apply.

Native feedback, tray notification and More actions → Shortcut information explain active binding and failure. Current-user `hotkey-diagnostics.jsonl` records registration, activation and cleanup without private conversation data.

Live evidence: default registered with error 0 and received WM_HOTKEY in Widget, Full, Mini and Hidden, including activation from another application. Repeated Mini activation did not dismiss it. A controlled 60-second reservation reproduced error 1409; Sage displayed the reason, registered Ctrl+Alt+Space with error 0, and restored Mini through that alternative. The reservation released automatically. Both tested instances logged successful unregister. Default registration worked again on the final restart.

## C. Desktop usability corrections

- Removed native Mini/Full/Widget/Pin/Lock/Menu text toolbar and duplicate desktop React header/actions.
- Added one native WindowChrome header: Chat Emblem + Sage, Pin/Unpin, Expand/Restore, Collapse to Buddy and ellipsis. All four buttons have accessible names, tooltips, keyboard focus and jade feedback.
- Moved Lock, Hide, Reset, Exit and shortcut information into the shared overflow/tray menu. The native overflow remains usable if WebView2 is concealed or offline.
- Preserved native caption dragging, border resizing, double-click maximize/restore, Alt+Space and Alt+F4 close-to-hide. Full starts unpinned; explicit Pin works in either layout. A Win32 style read confirmed WS_EX_TOPMOST after Pin.
- Added monitor work-area maximization after a live test found the initial custom frame could extend beneath the taskbar. The corrected capture stopped at the work-area bottom. Completed caption moves/resizes now clamp and persist valid bounds; a drag beyond the right edge ended at X=2140, Width=420 on the 2560-pixel display.
- Replaced the S button with original Buddy vector geometry, transparent surroundings, no Windows button border/background, immediate jade hover/pressed feedback and an elliptical pointer target. No animation loop or extra webview was added.
- Browser mode keeps its own brand header and real Lock action, with no nonfunctional desktop controls.

Screenshots inspected and saved locally: [Mini](../evidence/m1a-corrections-mini.png), [Full](../evidence/m1a-corrections-full.png), [explicit shortcut fallback](../evidence/m1a-shortcut-fallback.png). These contain only local prototype/test content.

## D. Startup improvements

Root cause of the credential crash was confirmed in source: unsuccessful Identity owner creation explicitly threw InvalidOperationException at top-level startup. It now returns controlled feedback and exit code **2**, before opening a listener. Identity remains authoritative; requirements are not weakened. A 256-character upper bound matches the login endpoint.

The API supports `--validate-owner`, which runs the exact Identity provisioning validation without starting Kestrel. `start-api.ps1` invokes it, explains invalid-policy results, retries, and treats empty secure input as cancellation. Credentials are never printed or passed on the command line; environment values are cleared through finally blocks. Direct invalid API startup is also graceful.

Real-process checks exercised invalid preflight and ordinary startup: both returned 2, printed policy descriptions, created no listener and showed no unhandled exception. A synthetic secure-input harness exercised invalid input → retry → empty cancellation and verified environment cleanup.

Startup now explicitly says **API ONLY** and prints the second-terminal desktop command. Documentation begins with the two-component distinction. No combined launcher, installer or service was added; the existing separate scripts are sufficient and avoid adding process-management complexity.

## E. Approved visual direction

[Product documentation](../product.md) records Buddy and Chat Emblem characteristics, original-artwork constraint, complete asset allocation, jade palette, eight future animation states, reduced motion/idle CPU requirements, future context selector and M2 backlog. No supplied reference image was available and no exact fidelity is claimed.

Current assets are replaceable M1A placeholders: WPF DrawingImages/custom styles, local SVGs, and a multiresolution ICO. `scripts/build-icon.ps1` reproduces the original simplified Chat Emblem icon using local drawing APIs. No paid assets, icon packs, animation frameworks or external runtime asset requests were added. Thinking/loading animation, final branding, complete theme/style work and context routing remain deferred.

## F. Automated testing

| Suite | Exact command | Passed | Failed | Skipped |
|---|---|---:|---:|---:|
| Existing desktop rules/API + new correction cases | `dotnet test tests/Sage.Tests/Sage.Tests.csproj --no-restore --nologo` | 56 | 0 | 0 |
| Actual offscreen WPF rendering/hit tests | `dotnet test tests/Sage.DesktopVisualTests/Sage.DesktopVisualTests.csproj --no-restore --nologo` | 2 | 0 | 0 |
| Frontend, cwd src/sage-web | `npm test` | 8 | 0 | 0 |
| Exported Chrome E2E, cwd src/sage-web | `npx playwright test` | 1 | 0 | 0 |

**Total: 67 passed, 0 failed, 0 skipped.** Existing tests were retained/adapted to the single native header. Added 13 hotkey configuration/selection cases, eight Identity provisioning cases, and two WPF vector/hit-test cases. Hotkey tests cover successful default, conflict fallback, both conflicts, other Win32 errors and malformed configuration. They do not pretend to simulate physical keyboard activation; live checks provide that separate evidence.

Continuation recheck (2026-11-27): inspected and preserved the existing uncommitted implementation. Rebuilt the latest desktop with zero warnings/errors, rebuilt the Next.js static export, and reran all four suites: 56 + 2 + 8 + 1 passed, zero skipped. The first browser invocation failed its explicit prerequisite check because the previous validation API/password had already been cleaned up; it did not reach application assertions. Started a fresh isolated API with a newly generated ephemeral credential, reran the browser test successfully (11.9 seconds), then stopped that owned API and cleared the credential. No application code change was needed. Previously completed live conflict/fallback/default-recovery, work-area, header, streaming, privacy and lifecycle checks are retained evidence, not claimed as newly repeated physical checks. Widget/tray/physical/security gaps below remain unverified.

Build commands executed: `dotnet build src/Sage.Desktop/Sage.Desktop.csproj --no-restore --nologo`, `npm run build` (src/sage-web), and API compilation through `dotnet test`. Final desktop build had zero warnings/errors; static export succeeded. `scripts/build-icon.ps1` generated the checked-in ICO. Invalid-password process checks used `dotnet src/Sage.Api/bin/Debug/net10.0/Sage.Api.dll --validate-owner` and the same command without the switch, with synthetic invalid environment input.

During implementation, a WPF trigger initially targeted an unresolvable transform name; it was corrected to set the named container's transform. An initial offscreen hit test lacked a presentation source; adding a real message-only WPF source made the test exercise input visibility correctly. A test-only TypeScript option was corrected. All final runs pass. Vitest's future loader warning and Playwright's color-environment warning remain non-failing.

## G. Live verification

Executed through local native UI automation and Win32 diagnostics:

- Default shortcut registration, cross-app activation, Widget/Full/Mini/Hidden restoration and repeat behavior.
- Controlled actual registration conflict, visible fallback explanation, alternative activation and unregister cleanup.
- One native icon header with no desktop React duplicate; tooltips and accessible names visible.
- Identity sign-in; incremental SSE preserved while expanding; completed reply retained in the same webview.
- Native resize, title-bar maximize/restore, corrected work-area bounds, caption drag and post-drag clamp/persistence.
- Pin changes real WS_EX_TOPMOST and accessible label; returned to the original unpinned preference.
- Lock selected during a running partial response immediately concealed WebView2, then revealed a cleared sign-in form.
- Alt+F4 entered Hidden; a second launch restored the primary rather than creating a second persistent instance.
- Explicit overflow Exit and hotkey unregister; final process cleanup recorded.
- Trusted-HTTPS exported-browser E2E: authentication, independent sessions, streaming, request count, Stop, Lock.

Outstanding: direct physical interaction with the revised tool-window widget (hover, press, drag, click/drag distinction and keyboard movement), actual system-tray icon/overflow interactions, physical mixed-DPI/monitor disconnect cases, Windows session lock/unlock and live hostile-navigation injection. The automation inventory does not expose the widget as a targetable window. Offscreen transparency tests and the owner's earlier widget confirmation are not mislabeled as new physical verification.

## H. Updated original acceptance matrix

| ID | Status | Reconciled evidence / limitation |
|---|---|---|
| A01 | PASS | Workspace, initial commit, instructions and current runtime inspected |
| A02 | PASS | Latest production WPF build succeeds |
| A03 | PASS | Actual WebView2 initialized in owner use and new probe |
| A04 | PASS | Owner confirms Buddy visibility, transparent appearance and feedback |
| A05 | PASS | Owner drag/click distinction; isolated restart persistence and routed-key checks; focus-handoff defect fixed |
| A06 | PASS | Owner Mini opening and simulated chat; prior live authentication |
| A07 | PASS | Owner Full controls and continuity |
| A08 | PASS | Production retains one WebView2; owner/past live continuity |
| A09 | PASS | Owner confirms actual tray icon and actions |
| A10 | PASS | Owner cross-app/all-mode shortcut; prior deliberate conflict/fallback/recovery; original failure cause still uncertain |
| A11 | PASS | Owner and prior live single-instance restoration |
| A12 | UNVERIFIED — APPROVED DEFERRAL | Restart/corrupt/off-screen recovery and two actual 100% displays pass; mixed DPI, scaling changes and physical disconnect deferred by owner to M6 before M7 |
| A13 | PASS | Previously successful unchanged Next.js static export retained |
| A14 | PASS | Fresh API serves exported application in current probes |
| A15 | PASS | Fresh browser E2E passes |
| A16 | PASS | Actual trusted HTTPS; no certificate bypass |
| A17 | PASS | Current Identity/API regressions and probe login; prior graceful provisioning evidence |
| A18 | PASS | Unauthorized session/stream/cancel regressions rerun |
| A19 | PASS | CSRF/origin/host regressions rerun |
| A20 | PASS | Schema/origin rules plus seven actual foreign-origin messages rejected by production receiver |
| A21 | PASS | Bounded live navigation/popup/frame/egress/bridge/cookie checks; request race fixed; limits documented |
| A22 | PASS | Current transport regressions and owner simulated response confirmation |
| A23 | PASS | Owner Stop plus current API/browser cancellation checks |
| A24 | PASS | Owner Mini/Full stream continuity and prior live evidence |
| A25 | PASS | Current duplicate/concurrency and browser request-count checks |
| A26 | PASS | Prior hidden-generation completion evidence retained; owner Hidden shortcut restoration |
| A27 | PASS | Owner actual Windows lock/unlock and application Lock during generation; prior conceal/revocation checks |
| A28 | PASS | 78 final conventional tests; six opt-in phase results separately reported |
| A29 | PASS | Owner Exit/startup and isolated production Exit/restart/cleanup |
| A30 | FAIL — ACCEPTED TEMPORARY DEVIATION | Recorded 521.38 MiB working set exceeds unchanged 300 MiB target; owner-approved temporary deviation through M6; target unchanged |
| A31 | PASS | Reconciled reports, owner evidence, security limits and operating instructions updated |
| A32 | PASS | Zero additional spend; initial commit preserved; owner-authorized closure commit/main publication only; no M1B implementation |

PASS is scoped to its stated evidence. Remaining modified-widget and physical checks prevent unconditional M1A acceptance.

## I. Performance

Fresh Debug-build sample on the previously inspected Ryzen 7 5700X / 16 logical processors / 31.89 GiB / RTX 4060 Windows system:

| Metric | Previous reported sample | New correction sample |
|---|---:|---:|
| Desktop + WebView2 summed working set | 538.53 MiB | **521.38 MiB** |
| Same tree private memory | 273.78 MiB | **272.11 MiB** |
| API working set, separate | 80.61 MiB | **74.98 MiB** |
| Hidden idle total-machine CPU | 0.0195% | **0.0% observed over 10.0125 seconds** |

New memory uses recursive parent-PID enumeration of seven desktop/WebView2 processes. API memory is excluded. CPU is process-tree CPU-time delta divided by wall time and 16 logical CPUs; no increment was observed at the process counter's resolution. This is not a claim of literally zero CPU or a sustained qualification. Samples have different workload histories and do not prove an optimization. Working set still exceeds the provisional 300 MiB target. Summed working sets may double-count shared pages.

No additional webview or animation framework exists. Hover/pressed visuals are event-driven properties, with no continuous animation loop. Visual p95, startup latency and complete performance optimization remain unqualified/M6 work.

## J. Repository status

Branch: `m1/desktop-foundation`, no commits yet. All project work remains uncommitted/untracked because this repository has no initial commit. Existing files changed include desktop App/Native/project assets, API provisioning entry point, shared UI/CSS/tests, startup script and docs. New correction files include HotkeyRules/GlobalHotkey, Brand.xaml/ICO/SVG assets, OwnerProvisioning, CorrectionTests, WPF visual test project, icon-build script, product documentation, this report and local screenshot evidence.

No commits, push, merge, PR, remote creation, deployment, release, purchase, paid provisioning or private-data upload occurred. Existing unrelated applications were not terminated. Temporary generated credentials were never printed/committed and their handoff files were removed. Final cleanup: selected native overflow Exit, confirmed successful hotkey unregister and no remaining Sage desktop/dedicated WebView2 processes, then stopped only the path-verified validation API. The temporary credential reference was cleared and its handoff file was confirmed absent. Final Playwright result records passed with no failed tests.

## K. Owner retesting instructions

Close any old Sage through its tray/overflow Exit and stop its API with Ctrl+C before rebuilding loaded assemblies. From repository root:

```powershell
dotnet build src/Sage.Api/Sage.Api.csproj
dotnet build src/Sage.Desktop/Sage.Desktop.csproj
Push-Location src/sage-web
npm ci
npm run build
Pop-Location
.\scripts\start-api.ps1
```

Enter a policy-compliant password privately. Try invalid input to confirm feedback/retry; empty input cancels. Once the API is listening, leave terminal 1 open. In **terminal 2 at the same repository root**:

```powershell
.\scripts\start-desktop.ps1
```

Retest Buddy hover/press/click/drag/arrows and saved position; the single icon header; the active shortcut from other apps in all modes; real tray actions; pin, drag, resize and maximize near the taskbar; stream/draft continuity; lock during streaming; actual Windows lock/unlock; monitor/DPI changes; second launch and clean Exit. See [desktop checklist](../desktop.md). Use More actions → Shortcut information and local hotkey diagnostics if activation fails; do not assume a fallback was selected silently.

## L. Final recommendation

**M1A BLOCKED — owner verification required for the revised widget, actual tray and remaining physical/security cases.** The bounded correction implementation and available automated/live checks are complete. The current shortcut works in tested scenarios, but the historical failure's exact cause is not falsely asserted. Reassess the unverified rows after owner evidence. Do not begin M1B or M2.
