# M6 backlog — resource and physical Windows qualification

Scheduled by the owner's 2026-11-28 M1A exception approval. Work is **not started**. Complete qualification before the M7 local release.

## A30: memory optimization and formal resource qualification

- Preserve the provisional **300 MiB desktop working-set target**. Baseline: desktop/WebView2 521.38 MiB working set, 272.11 MiB private memory; separate API 74.98 MiB working set.
- Profile and investigate process ownership, retained state and workload effects before choosing optimizations. Preserve one production WebView2 and privacy/security behavior.
- Retain recursive desktop/WebView2 process-tree measurement; report summed working-set shared-page limitations. Do not substitute private memory or exclude child processes to manufacture compliance.
- Record build mode/runtime, hardware, workload, warm/cold state, process count, sampling duration, idle/active behavior, repeated samples, startup/paint latency and sustained CPU/memory behavior.
- Attribute desktop/WebView2, API, AI inference and database costs separately. Monitor these categories in preceding milestones, especially M1B; do not wait until M6 to notice regressions.
- Exit: measured results against the unchanged target, regression/security checks after optimization, and explicit owner disposition of any remaining miss before M7. A30 stays failed-with-deviation until evidence or a new explicit decision changes it.

## A12: physical Windows display qualification

- Use actual mixed-DPI displays; record resolutions, scale factors, work areas and display topology.
- Exercise widget/Mini/Full across monitors at different scales and with negative coordinates; test live scaling changes, taskbar/work-area changes, maximize/restore and saved bounds.
- Physically disconnect and reconnect a secondary monitor while Sage is visible and hidden; verify reachable recovery, valid size, keyboard/mouse access and persistence across Exit/restart.
- Retain deterministic geometry tests as complementary evidence, not a substitute for physical transitions or OS event delivery.
- Exit: reproducible physical checks and results, bounded fixes/regressions if needed, and owner-reviewed qualification before M7. A12 remains unverified-with-approved-deferral until performed.

Neither backlog authorizes spending, model installation, M1B implementation or scope expansion now.
