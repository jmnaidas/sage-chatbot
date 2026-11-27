# Local setup

Run commands in PowerShell from the repository root. Use the .NET CLI; Visual Studio 2022 compatibility with .NET 10 is not assumed.

## Prerequisites

- Windows 11 with an interactive desktop.
- .NET SDK 10.0.401 (or compatible 10.0 feature band under global.json), including Windows desktop build support.
- Node.js 24 and npm.
- Microsoft Edge WebView2 Evergreen Runtime.
- An existing trusted ASP.NET Core localhost development certificate.
- Free loopback port 7243.

Check the certificate without changing trust:

```powershell
dotnet dev-certs https --check --trust
```

If missing, the owner must explicitly authorize and perform certificate provisioning/trust before continuing. The conventional owner command is `dotnet dev-certs https --trust`; it changes the certificate store and is **not** executed by Sage's scripts. Never accept a browser warning or bypass TLS validation. Normal user and sandbox certificate stores can differ.

## Restore and build

```powershell
dotnet build src/Sage.Api/Sage.Api.csproj
dotnet build src/Sage.Desktop/Sage.Desktop.csproj
Push-Location src/sage-web
npm ci
npm run build
Pop-Location
```

Stop the running API/desktop before rebuilding their assemblies. Windows locks loaded DLLs. The frontend output is `src/sage-web/out`; the API reads it at startup, including inline-script hashes for CSP. Restart the API after rebuilding the export.

The build uses Next.js's webpack compiler. Turbopack's CSS worker failed reproducibly in this environment, including outside the sandbox. Static export itself works; no Node runtime server is needed.

## Start — two terminals, two components

**Terminal 1 starts only the API. Terminal 2 starts the native widget. Both are required for the desktop application.** Keep terminal 1 open. No combined launcher, installer or service is introduced.

Terminal 1, at repository root:

```powershell
.\scripts\start-api.ps1
```

The script prompts privately for a new test-owner password: 12–256 characters, uppercase, lowercase, digit and symbol. It runs the API's `--validate-owner` mode before opening any listener, keeping Identity authoritative. Invalid input prints policy feedback and prompts again; empty input cancels. Direct API startup also handles invalid provisioning with exit code 2 instead of an unhandled exception. The script passes the password through the process environment, never a command-line argument or saved password file, and clears it on retry/cancellation/exit. Keep the terminal open. Ctrl+C stops that API process.

Terminal 2, at repository root:

```powershell
.\scripts\start-desktop.ps1
```

Click Buddy or press Ctrl+Shift+Space. If occupied, Sage announces and uses Ctrl+Alt+Space. More actions → Shortcut information reports the active shortcut/error. Sign in with the password provisioned in terminal 1. The username is `owner`. Browser access uses https://localhost:7243/ with an independent cookie session. A second desktop launch restores the existing instance.

To configure a shortcut, set `$env:SAGE_HOTKEY = 'Ctrl+Shift+F11'` in terminal 2 before launching. Ctrl and/or Alt is required; keys may be A–Z, Space or F1–F12, with optional Shift. Invalid configuration is reported. Restart desktop to apply configuration. Only conflict error 1409 triggers the documented alternative; other errors are reported without substitution.

The API script checks certificate trust, existing port listeners, and build artifacts. The desktop script checks HTTPS readiness and asset availability. No service, scheduled task, startup registration, or machine installation is created. Neither script kills other processes. API startup is foreground and desktop startup reports the launched PID; a secondary desktop PID exits after signaling the primary.

## Tests

```powershell
dotnet test tests/Sage.Tests/Sage.Tests.csproj --nologo
dotnet test tests/Sage.DesktopVisualTests/Sage.DesktopVisualTests.csproj --nologo
Push-Location src/sage-web
npm test
npx playwright test
Pop-Location
```

Playwright requires a running API, the exported build, installed Chrome, and `Sage__OwnerPassword` set to that API's owner password in the test process environment. To avoid shell-history disclosure:

```powershell
$testSecret = Read-Host 'Running API owner password' -AsSecureString
$env:Sage__OwnerPassword = [System.Net.NetworkCredential]::new('', $testSecret).Password
try { npx playwright test } finally { Remove-Item Env:Sage__OwnerPassword; $testSecret.Dispose() }
```

Run this block from `src/sage-web`. Playwright uses installed Chrome and `ignoreHTTPSErrors: false`; no browser download is required. Integration tests use an in-memory TestServer, random test credentials and no certificate bypass. TestServer tests alone do not prove real TLS; the browser test and live WebView2 checks provide that evidence.

For opt-in desktop acceptance probes, first Exit Sage and stop its API. Build `tests/Sage.DesktopAcceptance/Sage.DesktopAcceptance.csproj`, the API and the static frontend, then run `scripts/test-desktop-acceptance.ps1` from repository root. The script creates an isolated `.local/Sage-Acceptance-*` profile and a temporary API with an ephemeral credential. It exercises actual application exit/restart, WPF routed keys, corrupt/off-screen recovery, currently attached monitors and controlled WebView2 security targets. It stops its API afterward; evidence/profile files remain ignored locally. `-RunPhase security` or `-RunPhase monitors` selects a targeted rerun. It does not change Windows scaling or disconnect monitors. See the [final acceptance report](milestones/m1a-final-acceptance.md) for physical-versus-simulated evidence and remaining decisions.

## Troubleshooting

- Port occupied: inspect the listener. Do not terminate unrelated processes. No automatic alternate origin is selected.
- WebView2 cannot load: check the API health endpoint, trusted localhost certificate, runtime and current-user data directory.
- Shortcut conflict: a native message and tray notification explain the failure; use the tray or launch the desktop again.
- Lock cannot confirm revocation: the webview remains concealed. Restore API connectivity and choose Lock again. Restarting the API invalidates all in-memory sessions.
- A second launch fails to restore: the current-user pipe waits up to two seconds; inspect the primary process rather than launching multiple independent sessions.
