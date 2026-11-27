# ADR 001 — WPF and WebView2

Status: approved architecture, implementation validated in part. Date: 2026-11-27.

**Context.** Sage's primary platform is Windows, with a native companion widget and a shared web interface at zero additional cost.

**Decision.** Use WPF on .NET 10 and Microsoft WebView2. Use registered Windows hotkeys, a WinForms tray menu, and narrow native monitor APIs.

**Alternatives.** Tauri 2 remains an approved fallback only for a reproduced material WPF blocker. Electron is not selected.

**Consequences.** Native Windows integration and one reusable web UI are available, with a WebView2 Runtime prerequisite and Windows-specific implementation/testing.

**Validation evidence.** Desktop build succeeds with zero warnings/errors. Live WebView2 initialized and rendered the trusted local export; Identity sign-in, transitions, hidden streaming and explicit Exit were exercised. See the M1A validation report.

**Remaining risks.** Actual widget drag behavior, system tray interaction, physical DPI/monitor behavior and OS lock need owner qualification. Summed working-set memory exceeded the preliminary target.

**Fallback conditions.** Only a reproducible WPF/WebView2 limitation that cannot be corrected within a bounded attempt justifies proposing a Tauri migration; owner approval is required. No such architectural blocker was demonstrated.
