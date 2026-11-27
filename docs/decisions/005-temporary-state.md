# ADR 005 — Temporary Identity and conversation state

Status: accepted for M1A only. Date: 2026-11-27.

**Context.** M1A must validate Identity and secure transport without introducing the production PostgreSQL schema planned for M1C.

**Decision.** Use one process-local owner store behind ASP.NET Core Identity, with a locally supplied password and no registration. Keep revocable session IDs and bounded request metadata in memory. Keep conversation text and drafts in one React controller. Deterministic SSE replaces AI inference.

**Alternatives.** Production database scaffolding is deferred. Custom password verification and default/committed credentials are rejected. Real inference belongs to M1B.

**Consequences.** API restart invalidates sessions; web reload/lock discards conversation state. Native lock conceals content while revocation is confirmed. A dedicated WebView2 profile separates desktop cookies from browser cookies. Session cookies are nonpersistent, and native startup revokes any restored session.

**Validation evidence.** Identity login/logout, independent clients, secure cookie flags, CSRF, deterministic SSE, duplicate IDs, concurrent-send rejection and cancellation pass tests. Live browser and desktop login, cancellation and clearing were exercised.

**Remaining risks.** In-memory state is not production persistence or recovery. Attempt metadata has a 1000-entry process cap. No durable conversation history or secure cache-erasure guarantee exists. Active-generation OS-lock behavior needs owner testing.

**Fallback conditions.** If M1A cannot validate session revocation securely, acceptance stays blocked. Replace the temporary store during persistence work; do not extend it into a production account system.
