# Desktop operation and owner validation

The native Buddy widget is 56×56 DIP. Mini starts at 420×600, Full at 1180×800, with a 360×440 content minimum. Saved physical bounds are clamped to the nearest monitor work area. Full starts unpinned; Mini remembers its pin preference. Pin can be explicitly toggled in either layout.

## One integrated header

The native WindowChrome header contains Chat Emblem + Sage and four icon buttons: **Pin / Unpin**, **Expand to Full / Restore Mini**, **Collapse to Buddy**, and **More actions**. Tooltips, accessible names, keyboard focus and jade feedback are provided. The old native toolbar is removed, and React hides its header in desktop mode. Browser mode retains a brand header and working Lock action without desktop-only controls.

Drag empty header space to move; double-click to maximize/restore. Resize at native borders/corners. Maximization respects the monitor work area; completed moves/resizes are clamped. Alt+Space retains the system menu. Alt+F4 hides the content window.

More actions and the tray share Shortcut information, Open Sage, Show widget, Hide Sage, Reset, Lock and Exit. Lock conceals WebView2 until revocation succeeds. Native overflow remains accessible while web content is concealed or unavailable.

## Buddy widget

An original WPF DrawingImage/custom Button template supplies an ivory/champagne shell, emerald face, mint eyes, crystal accents and jade ring. No rectangular button background, Windows border or default blue hover surface remains. Hover slightly enlarges Buddy and reveals a jade outline; press compresses it. These are immediate property changes, with no looping animation or extra browser.

Only the central ellipse receives pointer input; transparent corners pass through. A five-DIP threshold separates drag from click. Click opens Mini; arrow keys move the focused widget ten physical pixels. Separate Widget/Mini/Full bounds are saved in `%LOCALAPPDATA%\Sage\M1A\windows.json`.

Offscreen WPF tests verify rendered transparency, visible artwork and center/corner hit testing. They do not prove real desktop dragging, hover, focus or physical DPI behavior; owner retesting is required for the new template.

## Global shortcut

Default **Ctrl+Shift+Space**; conflict alternative **Ctrl+Alt+Space**. Configure `SAGE_HOTKEY` before launch as described in setup.md. A process-lifetime message-only HWND receives WM_HOTKEY independently of presentation windows. Registration captures Win32 results, uses MOD_NOREPEAT and dispatches activation on the WPF dispatcher. Exit unregisters/disposes the receiver. No global keyboard hook exists.

Failure feedback appears natively and via tray notification. Only error 1409 permits fallback. More actions → Shortcut information identifies the active binding. Current-user `hotkey-diagnostics.jsonl` records registration/error/activation/cleanup; `transitions.jsonl` records dispatch timing, not painted latency. Neither contains prompts or credentials; neither is telemetry.

The exact historical owner failure could not be reconstructed because the old implementation captured neither Win32 errors nor activation events. The old running Sage occupied the default; after it exited, both shortcuts were available. The corrected default was exercised in Widget/Mini/Full/Hidden. A deliberate reservation reproduced 1409 and verified visible fallback and actual alternative activation. See the correction report for evidence limits.

## Owner retest checklist

1. Start API in terminal 1 and desktop in terminal 2. Locate the transparent Buddy instead of the old S button.
2. Hover, press, click and drag Buddy; confirm no blue rectangle or accidental Mini opening after drag. Check transparent-corner click-through, arrow-key movement and position persistence.
3. Test taskbar edges, Reset, mixed DPI, negative coordinates and monitor disconnection.
4. Inspect the single icon header. Use Tab/Enter, pin/unpin, expand/restore, collapse, native drag, resize and double-click maximize. Keep the composer above the taskbar.
5. Invoke the active shortcut from another app in all four presentation states. Repeated activation must keep Mini visible. Inspect reported conflicts and fallback.
6. Verify the actual tray icon/overflow and all actions, plus second-launch restoration.
7. Stream, switch layouts, keep an unsent draft, collapse and restore; confirm one response. Stop another response.
8. Lock while generating; verify clearing and reauthentication. Keep a separate browser session open. Exercise an actual Windows lock/unlock cycle.
9. Exit through overflow/tray; desktop/WebView2 must stop while the API remains until Ctrl+C.

The correction report separates current live automation, the owner's earlier confirmation, offscreen tests and outstanding checks.
