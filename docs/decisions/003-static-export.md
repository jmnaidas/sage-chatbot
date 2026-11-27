# ADR 003 — Next.js static export hosted by ASP.NET Core

Status: approved and exercised. Date: 2026-11-27.

**Context.** The browser and desktop need the same UI without an additional production Node server or competing authentication authority.

**Decision.** One Next.js/React/TypeScript/Tailwind application uses output=export. ASP.NET Core serves its assets and owns APIs, Identity, CSRF and streaming. Feature state is client-side. No Server Actions, runtime SSR or Next route handlers are used.

**Alternatives.** A local Node-hosted Next application is an approved fallback only if a concrete product requirement cannot be statically exported. Separate desktop/frontend applications were rejected.

**Consequences.** Restart the API after exporting, because CSP inline-script hashes are computed at startup. A reload clears temporary conversation state. Assets remain local and no remote font is needed.

**Validation evidence.** Production export succeeds. Installed Chrome's Playwright test and live WebView2 both rendered the export served by ASP.NET Core. Browser controls hide desktop-only operations.

**Remaining risks.** The prototype uses system typography with Inter fallback, not a bundled Inter font. Layout at extreme window sizes needs more qualification. Turbopack's CSS subprocess failed in both sandbox and normal context.

**Fallback conditions.** Use the supported Next webpack compiler for the reproduced build failure; this correction works without abandoning export. Node hosting is not needed for M1A.
