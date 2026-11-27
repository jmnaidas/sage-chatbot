# Official M1A closure and accepted baseline

Owner decision recorded **2026-11-28 (Asia/Manila)**.

**M1A — CLOSED WITH APPROVED EXCEPTIONS.** The owner approved closure after reviewing the final acceptance reconciliation. This supersedes the earlier BLOCKED recommendation; it does not erase failures or turn exceptions into passing requirements.

## Acceptance accounting

- **30 acceptance gates PASS.**
- **A12: UNVERIFIED — APPROVED DEFERRAL.** Physical mixed-DPI transitions, scaling changes and secondary-monitor disconnection are scheduled for M6, before M7 local release. Existing two-display/100% scale and simulated geometry evidence is retained. It does not establish physical mixed-DPI compatibility.
- **A30: FAIL — ACCEPTED TEMPORARY DEVIATION.** Desktop/WebView2 working set remains 521.38 MiB against the unchanged 300 MiB target. Private memory is 272.11 MiB; the separate API working set is 74.98 MiB. Optimization and formal resource qualification are scheduled for M6.
- **78 conventional regression tests pass.** Six opt-in desktop acceptance phases contain 29 successful assertions.
- Owner physical evidence: **24 confirmed checks**; one owner-unconfirmed persistence check was independently verified through isolated application exit/restart testing.

The [full A01–A32 matrix and evidence](m1a-final-acceptance.md) retain intermediate failures, their corrections and test limitations. The original shortcut failure's exact historical cause remains uncertain. Closure does not claim unconditional 32/32 success or production readiness.

## Final regression verification

Before committing this baseline, the production WPF/acceptance build, API/.NET tests, WPF rendering tests, Next.js static export, frontend tests, browser E2E and all six isolated acceptance phases were rerun successfully. Results: 67 .NET + 2 WPF + 8 frontend + 1 browser = **78 passed, zero failures/skips**; six opt-in phases, **29 successful assertions**. WPF/probe build had zero warnings/errors; the API compiled successfully through its regression project. The export succeeded. A new functional/security regression would have stopped closure publication; none was found. Known non-failing Vitest/Playwright environment warnings remain documented.

The reviewed corrections include the WebView2 request-level trusted-origin guard, foreign-origin bridge rejection, keyboard collapse focus transfer, corrupt preferences normalization, persistence, isolated profile/state and the acceptance launcher. Sage Buddy/Chat Emblem remain original M1A placeholders; final art and complete animation remain M2 work.

## Obligations attached to closure

See [technical debt](../technical-debt.md) and the [M6 backlog](m6-backlog.md). Resource monitoring continues during subsequent milestones, especially M1B. Report desktop/WebView2, API, AI inference and database separately; do not hide new component costs in another process total or substitute private memory for working set.

Risks accepted temporarily: elevated memory pressure on smaller systems and unqualified physical display-event/DPI behavior. M6 must produce new resource and physical Windows evidence before M7 local release. These entries remain open until verified or explicitly revised by the owner.

## Baseline publication authorization

The owner authorized one follow-up commit named `Complete Sage M1A validation and record approved exceptions`, establishment of local `main` at that accepted commit, and a normal non-force push of **main only** to `https://github.com/jmnaidas/sage-chatbot.git`, provided the remote remains empty and publication review passes.

Preserve initial commit `ff90ebcc67cad12005cd377150376b669c89dbae` and local `m1/desktop-foundation`. Do not publish that feature branch, rewrite history, force-push or delete branches. Unexpected remote history or sensitive material is a stop condition. The resulting commit hash and remote verification are recorded in the delivery report/Git history rather than embedded self-referentially in this commit.

M1B — Local AI and Evidence Slice is next for **planning only**. No AI models, Ollama, RAG, PostgreSQL, paid dependencies or unrelated functionality are authorized by this closure. Additional expenditure remains zero.
