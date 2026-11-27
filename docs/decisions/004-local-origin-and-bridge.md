# ADR 004 — Trusted local HTTPS and a restricted bridge

Status: approved, TLS exercised; live navigation-negative checks outstanding. Date: 2026-11-27.

**Context.** A local API is not an authentication boundary by itself, and web content must not gain arbitrary native capabilities.

**Decision.** Use only https://localhost:7243 with an existing trusted localhost certificate. Enforce host/origin, secure cookies, CSRF and CSP. Accept only bounded version-1 allowlisted commands from trusted top-level content. Block frames, unexpected navigation, new windows, downloads and permissions; deny certificate errors.

**Alternatives.** Insecure HTTP, TLS bypass, wildcard CORS, generic host objects and arbitrary command bridges are rejected.

**Consequences.** Certificate prerequisites must be satisfied in the actual user context. The API and export share one origin. External links are unsupported in M1A.

**Validation evidence.** Normal PowerShell HTTPS, Chrome with ignoreHTTPSErrors=false, and WebView2 all loaded the local host. Integration tests reject missing CSRF, unauthorized requests, foreign origins and wrong hosts. Bridge tests reject unknown, malformed and untrusted-origin payloads.

**Updated evidence (2026-11-28).** Controlled actual-WebView2 navigation, popup, frame, foreign-message and cookie checks passed after adding a request-level same-origin guard. Navigation cancellation alone had allowed a controlled HTTP request. See [final acceptance](../milestones/m1a-final-acceptance.md) for exact probe boundaries and limitations. These are not exhaustive exploit tests; download/permission guards remain primarily implementation evidence. The certificate is a development provision, not a distribution design.

**Fallback conditions.** Missing trust blocks secure integration; no security bypass is permitted. Production certificate lifecycle must be designed before distribution.
