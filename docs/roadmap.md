# Sage roadmap and milestone boundaries

Updated 2026-11-28 following the owner's official M1A closure decision.

| Milestone | Current status / obligation |
|---|---|
| M0 | Closed planning baseline; existing architecture decisions retained |
| M1A | **CLOSED WITH APPROVED EXCEPTIONS**: 30 PASS, A12 approved deferral, A30 accepted temporary deviation |
| M1B — Local AI and Evidence Slice | Next authorized **planning** milestone; implementation not started |
| M1C | Production Identity/persistence work remains deferred as recorded in architecture; not authorized here |
| M2 | Approved Buddy/Chat Emblem production artwork, animation and UI/accessibility backlog; not started |
| M3–M5 | No scope or implementation authorization added by this closure |
| M6 | Memory optimization, formal resource qualification, physical mixed-DPI/scaling/disconnection verification; see backlog |
| M7 | Local release; requires M6 qualification evidence and resolution/reapproval of open exceptions |

During subsequent milestones, retain the 300 MiB provisional desktop working-set target and monitor resource use. Report desktop/WebView2, API, AI inference and database independently; inference/database are absent from M1A. M1B planning must include this measurement boundary before any implementation is separately authorized.

See [official closure](milestones/m1a-closure.md), [technical debt](technical-debt.md), [M6 backlog](milestones/m6-backlog.md), and [approved visual direction](product.md). This roadmap schedules milestone work, not calendar reminders or background jobs.
