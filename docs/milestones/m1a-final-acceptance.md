# M1A final acceptance reconciliation

Reconciled **2026-11-28 (Asia/Manila)**. Scope: M1A only. Initial commit `ff90ebcc67cad12005cd377150376b669c89dbae` is preserved. This report supersedes earlier acceptance recommendations; earlier observations remain historical evidence.

**Official status: M1A — CLOSED WITH APPROVED EXCEPTIONS.** On 2026-11-28 the owner explicitly approved A12's scoped physical-display deferral and A30's temporary performance deviation through M6. Thirty gates pass; one remains unverified and one remains failed. This supersedes the earlier BLOCKED recommendation without changing the evidence. See [official closure](m1a-closure.md), [technical debt](../technical-debt.md) and [M6 backlog](m6-backlog.md). M1B is next for planning only; implementation has not begun.

## 1. Owner-supplied physical verification

Owner reported **25 checks: 24 PASS, 0 FAIL, 1 not confirmed**. These are owner observations, not newly executed agent tests.

| Area | Owner result |
|---|---|
| Buddy | Visible; transparent appearance without square/blue hover; hover/click feedback; drag without accidental chat opening: 4 PASS |
| Buddy restart position | Not confirmed by owner; subsequently verified in isolated application processes below |
| Mini/Full | Buddy opens Mini; single icon header; controls work; resizing/maximization; taskbar respected: 5 PASS |
| Global shortcut | Cross-application activation and Widget/Mini/Full/Hidden behavior: 5 PASS |
| Conversation/privacy | Simulated replies, Mini/Full continuity, Stop, application Lock during generation, actual Windows lock/unlock protection: 5 PASS |
| Tray/lifecycle | Tray icon/actions, close-to-hide, single-instance restoration, Exit: 5 PASS |

The original shortcut failure's exact historical cause remains uncertain. The old process occupied the default during one probe; that observation does not prove error 1409 caused the owner's original activation failure. Prior deliberate conflict/fallback/default-recovery tests and the new owner passes remain valid evidence for corrected behavior.

## 2. New verification and resolved defects

### Persistence and recovery

Added an opt-in acceptance executable referencing the production desktop assembly. It calls the same startup, restoration, keyboard, security and Exit code; its internal construction path supplies a dedicated `.local/Sage-Acceptance-*` preferences and WebView2 directory. Ordinary application startup still uses the original current-user location. No public path-selection command or bridge capability was added.

Separate application processes set/move Buddy, execute production `ExitAsync`, then restart and compare restored physical bounds against the saved expectation. **PASS.** This is a complete desktop application lifecycle under the test executable, not just a JSON round trip. It does not overwrite the owner's preferences/profile. Startup temporarily opens Mini to load the WPF WebView2 visual before the probe proceeds.

Found and fixed a real corrupt-state bug: valid JSON containing `"Windows": null` previously bypassed JSON-exception recovery and could fail during restoration. Loading now normalizes a null dictionary and drops invalid bounds/unknown presentation keys. Malformed JSON, null documents, invalid dimensions and unknown keys recover in tests. Actual application startup with null preferences and far-off-screen saved coordinates recovered inside a current monitor work area.

### Keyboard accessibility

Actual WPF controls accept keyboard focus. Routed key events exercise Right-arrow movement, Enter opening Mini, and Enter activating Pin. All four header buttons are focusable/tab stops. These are automated WPF keyboard-routing checks, explicitly distinct from physical key presses and screen-reader testing.

An additional routed-Enter check found that Collapse hid the content window without handing focus to Buddy. Fixed explicit transitions into Widget to activate/focus Buddy; initial startup remains non-activating. The new focus-transfer assertion passes without a mouse. Complete physical keyboard traversal, assistive technology and comprehensive accessibility remain outside this bounded evidence and should be included in M2 accessibility qualification.

### Monitor and DPI evidence

- Actual Windows inventory: **two attached displays**, both reporting scale **1.0 / 100%** in the probe.
- Moved the isolated widget onto each real display: physical bounds remained within its work area and widget size matched that display's reported scale. Four assertions passed.
- Simulated 100%, 125%, 150% and 200% scaled-widget clamping after loss of a negative-coordinate monitor, plus a changed work-area scenario: five deterministic cases passed.
- Actual off-screen saved-state recovery passed; owner verified maximization above the taskbar.
- **UNVERIFIED:** changing live Windows scaling, a physically disconnected secondary monitor, mixed-DPI transitions and associated OS event sequencing. Two displays exist; do not describe hardware as wholly unavailable. No scaling settings or monitor connections were changed. Simulated geometry does not establish those physical behaviors.

### Actual WebView2 security verification (A21)

Runtime observed: **158.0.4370.45**. Used the actual production WebView2 event handlers, a trusted local HTTPS API, fresh authenticated test cookies, synthetic canary content and a controlled loopback HTTP origin. No TLS bypass, disabled browser security, permissive CORS or relaxed bridge allowlist was introduced.

The first live probe exposed a real gap: the native navigation handler cancelled an external navigation and retained the trusted document, yet the controlled server received `GET /blocked`. Navigation cancellation alone did not establish zero outbound HTTP in this runtime. Added a WebResourceRequested filter for all resource/source kinds; requests outside the existing exact trusted origin receive a synthetic 403 before network dispatch. Existing navigation, frame, popup, permission, download and certificate guards remain.

Final security phase: **11 assertions PASS**:

1. Actual authentication cookie is Secure, HttpOnly and SameSite Strict.
2. Production host objects remain disabled.
3. Unauthorized top-level navigation is cancelled.
4. The trusted document/canary remains intact after cancellation.
5. New-window requests are consumed by the production handler.
6. Controlled navigation, popup, frame and synthetic fetch-exfiltration attempts produce zero HTTP requests at the unauthorized target; production CSP violations are observed for frame/fetch attempts.
7. All seven allowlisted command names are rejected when carried by actual foreign-origin WebMessages into the exact production receiver; native presentation/pin state does not change.
8. A foreign-origin credentialed fetch yields no readable response or observed authenticated success.
9. No Sage authentication cookies are scoped to the foreign origin.
10. Foreign script cannot read Sage authentication cookies.
11. The trusted synthetic conversation canary remains in its document.

For item 7, a separate **test-only** adversarial WebView2 shares the isolated profile, loads the controlled foreign origin, and forwards its genuine event JSON/source to the production receiver. The production view cannot load that page, so this explicitly tests rejection even if foreign ingress were reached. It is not a claim that a foreign page was allowed into the production view. The extra browser exists only in the test executable; Sage still creates one WebView2.

For item 8, the runtime rejected fetch without surfacing an HTTP response status. **No HTTP 401 claim is made** for that browser request, and the exact browser layer causing rejection is not established. Cookie scope/flags, unreadable response, production egress guard, and existing API unauthorized/CORS regressions supply complementary evidence. The canary is synthetic content, not a complete proof against every browser exploit or all possible conversation side channels. These are bounded live adversarial checks, not a penetration-test certification.

## 3. Automated results and provenance

Historical correction baseline: **67 passing tests** (56 .NET + 2 WPF + 8 frontend + 1 browser). Historical static export, conflict/fallback/recovery and live continuity evidence are retained; they are not described as newly run.

Final reconciliation executions:

| Command / check | Result |
|---|---|
| `dotnet build tests/Sage.DesktopAcceptance/Sage.DesktopAcceptance.csproj --no-restore --nologo` | PASS; builds production WPF plus probe, 0 warnings/errors |
| `dotnet build src/Sage.Api/Sage.Api.csproj --no-restore --nologo` | PASS; 0 warnings/errors |
| `dotnet test tests/Sage.Tests/Sage.Tests.csproj --no-restore --nologo` | 67 passed, 0 failed/skipped; 11 recovery cases added |
| `dotnet test tests/Sage.DesktopVisualTests/Sage.DesktopVisualTests.csproj --no-restore --nologo` | 2 passed, 0 failed/skipped |
| `npm test` in src/sage-web | 8 passed |
| `npx playwright test` in src/sage-web, fresh ephemeral API credential | 1 passed |
| `scripts/test-desktop-acceptance.ps1` plus final `-RunPhase monitors` | Six phase results; 29 successful assertions across final runs |

Final conventional regression total: **78 passed, 0 failed, 0 skipped**. The six opt-in desktop phase results are reported separately, not inflated into the unit-test count. No frontend source changed; the previously successful static export was reused. Vitest's future-config-loader warning remains non-failing.

Intermediate failures are not erased: builds initially encountered an owner process lock; the remaining hidden instance exited through the native Exit action. Probe setup needed assembly-qualified resources and normal Mini visual loading. A launcher parameter-name collision was corrected. The external-request assertion and keyboard focus-transfer assertion exposed the two behavioral gaps described above and passed after bounded fixes. Foreign-fetch timeout expectations were corrected to distinguish a rejected fetch from an observed HTTP 401. No final failing assertion remains.

Local, ignored result records: `.local/Sage-Acceptance-b2e690f26e14477c8aad12e5df85dbba/*-result.json` for five final phases, and `.local/Sage-Acceptance-c8734e486561432e9df6354c5ee78411/monitors-result.json` for actual displays. These contain labels/results, not credentials. Temporary APIs were stopped; credentials were supplied only through process environment and cleared afterward. The isolated profiles remain ignored, not publication candidates.

## 4. Reconciled A01–A32 matrix

Closure publication rerun, 2026-11-28: production WPF/probe build passed with zero warnings/errors; API compilation and all 78 conventional tests passed. Unlike the earlier reconciliation run, **Next.js static export was rebuilt successfully** for this final baseline. All six opt-in phases passed in one run, with 29 assertions; ignored evidence is `.local/Sage-Acceptance-415b9acc0f244c76887f3901c4515254/*-result.json`. The browser E2E passed in 12.2 seconds against a fresh ephemeral API. Test hosts were cleaned up. No new functional/security regression was found.

PASS is scoped to stated evidence. FAIL denotes an unmet measured requirement. UNVERIFIED denotes missing evidence. The previous overall BLOCKED decision is superseded by the owner's explicit exceptions; neither exception becomes PASS.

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

## 5. Performance assessment and approved decisions

Retained measurements (not newly sampled): desktop/WebView2 working set **521.38 MiB**, private memory **272.11 MiB**, separate API working set **74.98 MiB**. Working set is **221.38 MiB / 73.8% over** the provisional 300 MiB target. Private memory is a different metric and cannot substitute for the failed working-set target. No measurement definition or target was changed. The new request guard/focus/recovery changes have not been separately performance-qualified.

The owner **approved the working-set miss as a temporary deviation through M6**, with investigation/optimization and identical process-tree measurement retained. Evidence supports the functional desktop architecture; it does not identify a small proven memory fix worth expanding this bounded reconciliation. Risk: higher memory pressure on lower-memory systems; Debug samples are not release-build qualification. Startup/paint p95 and sustained resource behavior remain unqualified. Monitor subsequent milestones, especially M1B, with desktop/WebView2, API, inference and database consumption reported separately.

Owner-approved obligations:

1. **A30 — FAIL — ACCEPTED TEMPORARY DEVIATION:** memory optimization and formal resource qualification in M6; the 300 MiB target is unchanged.
2. **A12 — UNVERIFIED — APPROVED DEFERRAL:** physical scaling/mixed-DPI/disconnection qualification in M6 before M7 local release. Risk: OS-event and cross-monitor scaling bugs are not ruled out by geometry tests or two same-scale displays.

Both decisions are explicit owner approvals, recorded on 2026-11-28. A30 remains FAIL as a measured target; A12 remains UNVERIFIED physically. **M1A is CLOSED WITH APPROVED EXCEPTIONS, not an unconditional 32/32 PASS.** A focused owner keyboard smoke check of the new collapse handoff remains recommended; comprehensive assistive-technology qualification belongs to M2, not a claim made by these tests.

## 6. Reproduction and repository scope

Close Sage through Exit and stop its API before testing. From repository root:

```powershell
dotnet build src/Sage.Api/Sage.Api.csproj
dotnet build tests/Sage.DesktopAcceptance/Sage.DesktopAcceptance.csproj
# Existing src/sage-web/out export is required; build it if absent.
.\scripts\test-desktop-acceptance.ps1
dotnet test tests/Sage.Tests/Sage.Tests.csproj
dotnet test tests/Sage.DesktopVisualTests/Sage.DesktopVisualTests.csproj
```

The opt-in script refuses an existing desktop/API, creates an isolated state directory, starts its own API with a random credential, executes the phases and stops its API in finally. It does not alter certificate trust or Windows display settings. Owner startup remains terminal 1 `.\scripts\start-api.ps1`, terminal 2 `.\scripts\start-desktop.ps1`; use the privately provisioned password. For physical persistence retest: drag Buddy, use Exit (closing chat only hides it), relaunch desktop, inspect the position.

Changed production files: App.cs (request guard, focus handoff, isolated construction and resource resolution), Preferences.cs (normalization and isolated storage), GlobalHotkey.cs (diagnostics follow the instance storage directory). New verification: RecoveryTests.cs, Sage.DesktopAcceptance project/Program.cs, test-desktop-acceptance.ps1; test project links Preferences. Relevant documentation updated. Original Buddy/Chat Emblem artwork/direction and frontend functionality are preserved.

Reconciliation was developed on `m1/desktop-foundation`; origin is `https://github.com/jmnaidas/sage-chatbot.git`. Initial commit is preserved. The owner subsequently authorized a closure commit and publication of main only; see [closure authorization](m1a-closure.md). No force-push, history rewrite, branch deletion, PR, deployment, paid dependency or M1B implementation is authorized by that action.
