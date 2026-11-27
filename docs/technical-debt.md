# Technical debt and deferred qualification

Owner approvals recorded 2026-11-28. M1A is closed with exceptions; the requirements below have not become PASS.

| ID | Requirement / current evidence | Approval and risk | Due / exit evidence |
|---|---|---|---|
| TD-M1A-A30 | **FAIL — ACCEPTED TEMPORARY DEVIATION**. Desktop/WebView2 521.38 MiB working set vs 300 MiB target; 272.11 MiB private memory; separate API 74.98 MiB working set | Owner accepts temporary memory deviation through M6. Higher pressure on lower-memory systems; Debug samples are not full release qualification | M6: optimization and formal resource results using the retained process-tree methodology and unchanged target; explicit owner review of any residual miss before M7 |
| TD-M1A-A12 | **UNVERIFIED — APPROVED DEFERRAL**. Two actual displays at 100% and simulated scale/clamp tests pass; no physical mixed-DPI/scaling-change/unplug claim | Owner approves scoped M6 deferral. OS event sequencing, DPI transitions and disconnected-monitor recovery may still contain defects | M6 before M7: physical mixed-DPI movement, live scaling changes, secondary-monitor disconnect/reconnect, work-area changes, persistence and recovery evidence |

Monitoring obligation: during later milestones, especially M1B, capture desktop/WebView2, API, inference and database resource use separately with build mode, workload, process membership, units and sampling duration. Preserve regressions rather than resetting the baseline. Keep working set and private memory distinct.

Existing non-exception limitations remain in their original scope: development HTTPS provisioning, in-memory test owner/session state, production packaging, comprehensive accessibility and full browser security qualification are not claimed complete by M1A. The approved visual backlog stays in M2. No new implementation is authorized by this debt record.

Owners: project owner approves acceptance/waivers; milestone implementation work supplies and reviews evidence. Follow-up tasks and acceptance criteria are in the [M6 backlog](milestones/m6-backlog.md).
