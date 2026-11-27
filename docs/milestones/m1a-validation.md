# M1A consolidated implementation report

> Current acceptance reconciliation (2026-11-28): see [M1A final acceptance](m1a-final-acceptance.md). Owner evidence is 24 PASS / 0 FAIL / 1 initially unconfirmed. The matrix below is reconciled; other dated observations remain historical. Owner subsequently approved A12 deferral and A30 temporary deviation through M6: **M1A — CLOSED WITH APPROVED EXCEPTIONS**. See [official closure](m1a-closure.md). Prior BLOCKED statements below are historical recommendations, superseded by that decision.

> Historical initial-spike record. The owner subsequently confirmed API/browser/widget/Mini/Full/simulated responses and reported a shortcut failure. Current evidence and acceptance statuses are in [the correction report](m1a-corrections.md). The original A10 PASS does not establish the owner's later failure scenario.

Validation date: **2026-11-27, Asia/Manila**. Scope: M1A only.

## 1. Executive summary

Implemented the WPF/.NET 10 native shell, one persistent WebView2 Mini/Full content window, shared Next.js static export, ASP.NET Core loopback HTTPS host, test-only Identity owner, secure cookies/CSRF, restricted native bridge and deterministic POST SSE. No real AI or production persistence was added.

Recommended status: **M1A BLOCKED — owner native verification required**, not an unconditional pass. Core desktop/shared-UI architecture appears viable based on live trusted-HTTPS rendering, Identity sign-in, streaming through Mini/Full transitions, hidden completion, draft retention, cancellation and explicit exit. Widget dragging, the actual tray icon, physical bounds/DPI and live hostile-navigation checks remain unverified. The memory target was exceeded.

## 2. Environment inspection

The workspace was initially empty, with no applicable AGENTS.md found. Git was initialized locally on `m1/desktop-foundation`; no pre-existing user source was overwritten.

| Item | Observed environment |
|---|---|
| OS | Windows 11, build 10.0.26200; interactive user session 1 |
| CPU | AMD Ryzen 7 5700X, 16 logical processors |
| RAM | 31.89 GiB, rather than the expected 16 GB |
| GPU | NVIDIA GeForce RTX 4060 |
| .NET SDKs | 10.0.401 and 8.0.424 |
| Runtimes | .NET, ASP.NET Core and WindowsDesktop 10.0.12 / 8.0.30 |
| JavaScript | Node 24.19.0, npm 11.17.0 |
| WebView2 Runtime | 158.0.4370.33, installed under Program Files (x86) |
| HTTPS | Existing trusted localhost development certificate in normal user context; valid Sep 19 2026–Sep 19 2027 |
| Port | 7243 initially free; used only by owned validation hosts |

The sandbox could not access the normal user's certificate and initially could not resolve NuGet. Authorized normal-context restoration and host startup resolved those execution constraints. No SDK/runtime installation, certificate trust change or firewall change occurred. Visual Studio support was not assumed; CLI builds were used.

## 3. Implementation details

- Native widget: frameless, approximately 56 DIP, topmost, drag threshold, click-to-Mini, arrow-key movement, no private text.
- Mini/Full: one WPF content window and one WebView2 object. Presentation messages relayout the same React controller.
- Lifecycle: Widget/Mini/Full/Hidden, close-to-hide, explicit Exit, registered Ctrl+Shift+Space, current-user mutex and restricted named pipe. The protocol accepts only a one-byte restore signal.
- Tray: Open, Widget, Hide, Reset, Lock, Exit. Native Menu exposes the same menu as a keyboard/discoverability alternative.
- Position: separate device-local bounds, finite-value validation, nearest monitor work-area clamp, per-monitor DPI manifest and display/DPI handlers.
- Frontend: one React root, temporary message/draft state, local assets, responsive Mini/Full, visible authentication and simulation labels, safe text rendering, Send/Stop and failure states.
- API: exact localhost HTTPS binding, readiness endpoint, exported assets, security headers, Identity, one-hour non-sliding revocable sessions, secure cookies and antiforgery.
- Bridge: exact-origin, versioned bounded allowlist. No generic native host objects or command execution. Unexpected navigation/frames/windows/downloads/permissions are blocked in code.
- Streaming: deterministic accepted/phase/delta/completed/cancelled SSE, GUID IDs, duplicate/concurrent-send rejection, session-scoped cancellation and disconnect handling.
- Startup: reproducible separate API/desktop scripts. API stays in its own terminal and is not owned by desktop Exit.

## 4. Files and projects changed

All files are new and uncommitted:

- `src/Sage.Desktop`: WPF application, native APIs, preferences, state/bounds/bridge rules and single-instance implementation.
- `src/Sage.Api`: host/routes/security, temporary Identity store, revocable sessions and stream attempts.
- `src/sage-web`: Next export configuration, shared React UI, CSS, SSE parser, lockfile, Vitest and Playwright tests.
- `tests/Sage.Tests`: desktop logic and ASP.NET integration tests.
- `scripts/start-api.ps1`, `scripts/start-desktop.ps1`: scoped startup with prerequisite/readiness checks.
- README, setup/architecture/desktop documentation and five ADRs.

No speculative future projects or empty infrastructure layers were created.

## 5. Automated test results

Commands below were actually executed from the repository root unless a working directory is stated.

| Suite / check | Exact command | Passed | Failed | Skipped |
|---|---|---:|---:|---:|
| Desktop rules + API integration | `dotnet test tests/Sage.Tests/Sage.Tests.csproj --nologo --no-restore` | 35 | 0 | 0 |
| Frontend, cwd `src/sage-web` | `npm test` | 8 | 0 | 0 |
| Exported Chrome E2E, cwd `src/sage-web`, running API and password environment | `npx playwright test` | 1 | 0 | 0 |
| Desktop build | `dotnet build src/Sage.Desktop/Sage.Desktop.csproj --nologo --no-restore` | build succeeded | 0 errors | n/a |
| API build | `dotnet build src/Sage.Api/Sage.Api.csproj --nologo` | build succeeded | 0 errors | n/a |
| Production static export, cwd `src/sage-web` | `npm run build` | export succeeded | 0 errors | n/a |

The 35 .NET tests consist of 23 desktop-rule cases and 12 API/state cases. Frontend tests cover fragmented UTF-8/CRLF parsing, malformed data, browser operation, shared state/draft preservation, incremental text, Stop, failures and lock completion. E2E uses installed Chrome with TLS validation enabled; it verifies exported assets, cookie attributes, independent contexts, actual SSE completion, one request, Stop and confirmed logout.

Failures discovered and corrected: temporary Identity store lifetime; missing stream-route authorization; CSRF middleware ordering; presentation bounds overwritten during transitions; split-CRLF parsing; and sign-in offered before asynchronous logout completion. A regression test now checks the revocation-in-progress state. The first browser run passed, a later rerun exposed the lock timing race, and the final corrected run passed.

Turbopack failed to start its CSS subprocess both inside and outside the sandbox. Next's supported webpack build succeeds. An early sandbox test invocation aborted after a 90-second testhost connection timeout; normal-context test runs completed. Sandbox npm metadata lookup also failed DNS resolution. A test rebuild failed while the validation API held its DLL open; stopping only the owned host and rerunning resolved it. Vitest reports a future config-loader warning; it does not fail tests. Playwright reports a color-environment warning only.

## 6. Manual/native verification results

Executed using local computer-use UI automation, not represented as owner-performed manual checks:

- WebView2 loaded the exported application at the trusted origin and showed simulation/sign-in UI.
- Provisioned owner signed in successfully inside WebView2.
- Second launch restored Mini and exited, leaving one Sage desktop process.
- A running stream continued across Mini→Full; Full→Mini retained its conversation and an unsent draft.
- Collapsing during another response hid the content window; restoration showed the completed response.
- Native Stop produced cancelled status with partial response retained.
- Native Lock immediately concealed content and subsequently showed a cleared sign-in form.
- Ctrl+Shift+Space reached the registered restore handler; repeating it did not dismiss the conversation. Cross-application focus and conflict scenarios were not exercised.
- Closing content entered Hidden mode and left the desktop alive.
- Shared tray-menu Reset wrote Mini bounds X=24, Y=24, Width=420, Height=600.
- Shared tray-menu Exit removed the desktop and all processes using its dedicated WebView2 profile. The separately started API remained healthy.

The tool inventory did not expose a targetable widget/tray window. Native widget drag/click distinction, actual tray icon/overflow interaction, topmost behavior under competing applications, deliberate hotkey conflict, physical monitor changes and Windows lock/unlock remain owner checks. No claim is made that deterministic tests prove those behaviors. Live hostile-navigation and malicious-message injection into WebView2 were not performed; parser/security rules were tested separately.

Screenshots of Mini and the shared menu were inspected in-session. The first capture was partly obscured by another application; the refreshed capture showed the unobscured UI. Screenshots were not uploaded or exported as evidence files.

## 7. Preliminary performance

Measurements are Debug builds on the environment above, during a bounded functional run, not M6 qualification.

| Measurement | Actual result | Method / limitation |
|---|---:|---|
| Desktop + WebView2 working set | **538.53 MiB** | Sum of seven processes found recursively by parent PID; exceeds 300 MiB target; shared pages can be counted more than once |
| Same tree private memory | 273.78 MiB | Sum of private memory; not interchangeable with working set |
| API working set, separate | 80.61 MiB | Separate owned API PID; excluded from desktop total |
| Hidden idle CPU | **0.0195%** | 0.03125 CPU seconds / 10.0174 wall seconds / 16 logical CPUs ×100; one 10-second window |
| Existing Widget→Mini dispatch | 76.1110 ms, 38.8399 ms | Two restore samples; native handler work only |
| Mini→Full dispatch | 21.7843 ms | One sample; native handler work only |
| Full→Mini dispatch | 19.5126 ms | One sample; native handler work only |
| Initial widget dispatch | 108.8721 ms | Does not measure launch-to-visible time |

Visual p95, launch-to-widget ≤2 seconds and UI-ready ≤5 seconds were **not measured**. The small dispatch sample does not prove visual latency targets. Hidden CPU was below the provisional target in this one observation; memory was above target. No premature optimization or Tauri migration was attempted.

## 8. Acceptance matrix

PASS means the stated evidence was executed. Partial native evidence is explicitly limited below.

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

Overall remains **BLOCKED**, because required native checks are unverified. Performance target deviation is reported separately and is not concealed by A30's measurement-reporting pass.

## 9. Security review

Secure local origin, loopback-only listener, exact host/origin, Identity verification, secure session cookies, antiforgery, session revocation, local CSP, safe text rendering and a narrow native allowlist are implemented. Logout cancels session-owned attempts. Browser and WebView2 profiles are separate. Fixed native lock scripts contain no user interpolation. Current-user pipe signaling cannot execute arbitrary commands.

Negative tests cover unauthorized stream/cancel/session access, missing CSRF before and after authentication, incorrect credentials, foreign origin, wrong host, duplicate IDs/concurrent generation, cross-session cancellation and malformed/untrusted native commands. No TLS bypass or generic host object was introduced.

Remaining risks: development-only owner store and certificate, transient in-memory credentials in process environment, local browser cache retention, no durable recovery, bounded attempt capacity, unqualified native attack scenarios and OS session-lock behavior. Local administrators or malware in the same Windows account are outside this spike's isolation guarantees.

## 10. Architecture decisions

All five approved decisions are retained; see ADR 001–005. The supported webpack compiler replaces failing Turbopack for builds. WPF, WebView2, static export, ASP.NET Identity and POST SSE remain unchanged. No Tauri, Electron, Node runtime server, database or inference fallback was introduced.

## 11. Known limitations and blockers

Owner verification is needed for widget/tray/monitor/native-navigation acceptance. Physical monitor tests and Windows lock cannot be inferred from unit tests. Memory exceeds the provisional target. Visual p95 and startup latency are unmeasured. Mini's native minimum is 300×320 rather than the preferred 360×440, and extreme-size layout remains unqualified. Typography uses local system fallback when Inter is absent. The prototype uses text controls rather than introducing an icon dependency.

In-memory messages disappear on lock/reload; server sessions disappear on API restart. The 1000-attempt cap requires logout or restart when reached. No reconnect replay, production persistence, installer, signing, final branding or real AI exists.

## 12. Owner startup instructions

From the repository root, build the two .NET projects, then `npm ci` and `npm run build` in `src/sage-web`. Run `.\scripts\start-api.ps1` in one terminal and provision the password privately. Run `.\scripts\start-desktop.ps1` in another. Open Mini, sign in as owner, and send a test message. Open https://localhost:7243/ separately for browser validation. Exact commands and prerequisites are in `docs/setup.md`.

Use shared tray Menu → Exit to stop desktop; Ctrl+C stops the separately owned foreground API. No unrelated processes need to be terminated.

## 13. Owner manual validation checklist

Complete `docs/desktop.md`: widget drag/click and arrows; actual tray/overflow actions; cross-app shortcut and conflict; topmost/focus; persisted and invalid bounds; physical mixed-DPI/negative-coordinate/disconnect cases; active stream transitions and hiding; lock during streaming; independent browser session; actual Windows lock/unlock; explicit exit and process cleanup. Record evidence and update only the corresponding acceptance rows.

## 14. Repository status

Branch: `m1/desktop-foundation`, no commits yet. All implementation/documentation files are new and untracked; no pre-existing tracked files were modified. All work is uncommitted. No remote, push, PR, merge, release or deployment was created. Project-local free dependency restoration was the authorized external network activity. Validation passwords were generated locally, never printed or committed, and temporary handoff files were removed.

## 15. Final recommendation

**M1A BLOCKED — specific owner native verification required.** The central architecture is viable enough to complete the remaining owner checks without changing frameworks. Resolve/qualify the unverified rows and investigate the measured memory deviation before declaring M1A accepted. Do not begin M1B.
