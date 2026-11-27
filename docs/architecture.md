# M1A architecture

The approved architecture is retained. This is a narrow technical validation, not the future production modular monolith.

The correction uses one native WindowChrome icon header and hides the React header in WebView2; browser mode retains its header. A process-lifetime message-only HWND owns the shortcut independently of visible windows. See desktop.md for diagnostics and configuration.

```mermaid
flowchart LR
  Widget[Native WPF widget] --> Controller[Desktop lifecycle controller]
  Tray[Tray and registered hotkey] --> Controller
  Controller --> Content[One persistent WPF content window]
  Content --> WebView[One WebView2 instance]
  WebView --> Host[https://localhost:7243 ASP.NET Core]
  Browser[Independent browser session] --> Host
  Host --> Export[Next.js static export]
  Host --> Identity[Identity and test-only owner store]
  Host --> Stream[Deterministic POST SSE]
```

Mini and Full resize the same content window and send a presentation message to the same React root. Conversation messages, draft, abort controller and request identifier remain in that root. Widget and Hidden modes hide the content window without disposing WebView2 or cancelling generation.

Presentation (`Widget`, `Mini`, `Full`, `Hidden`), authentication and generation are separate concerns. Generation is `idle`, `running`, `completed`, `cancelled`, `failed` or `interrupted`. The widget contains no private text. Browser operation omits native-only actions.

## HTTP boundary

Only `https://localhost:7243` is bound. Host and HTTPS checks run on every request; state-changing API requests additionally require the exact Origin and an ASP.NET antiforgery token. There is no CORS policy. Secure, HttpOnly, SameSite=Strict session cookies use `__Host-` names. Authentication sessions expire after one hour without sliding renewal and are revoked on logout.

Identity owns password policy, hashing and verification. A singleton, process-local test store holds one owner; no public registration exists. Login attempts have a small global rate limit. Restarting the API destroys owner/session/stream state. ASP.NET data-protection keys use the normal current-user Windows store and DPAPI. Production Identity storage is deferred to M1C.

The API serves `out` directly. CSP allows local scripts plus hashes computed from exported inline scripts. No inline-script wildcard or eval allowance is enabled. Styles allow inline values for React/Next compatibility. Frames, framing, objects and base overrides are denied. Other headers include nosniff, no-referrer and restrictive Permissions-Policy. API responses use no-store. Text is rendered as React text; no generated HTML is interpreted.

## Native boundary

WebView2 uses `%LOCALAPPDATA%\Sage\M1A\WebView2`, separate from normal Chrome/Edge profiles. Generic host objects, developer tools, autofill, password saving and context menus are disabled. Unexpected navigation and frames are cancelled; new windows, downloads and permissions are denied; certificate errors are cancelled. A request-level filter also denies non-Sage origins with a synthetic 403 for all resource/source kinds: live verification found that cancelling navigation alone could still allow an HTTP request to reach the target. The trusted-origin definition and native-command allowlist are unchanged. The opt-in acceptance executable uses an isolated profile and the production handlers; its adversarial second webview exists only in that test process.

The top-level WebMessageReceived handler checks exact origin and a bounded versioned schema: exactly `version: 1` and `command`. Allowed commands: `mini`, `full`, `widget`, `topmost`, `lock`, `reset`, `ready`. Frames are blocked, and no frame message handler is registered. No filesystem/process/general command bridge exists. The reverse presentation message contains mode and topmost state only.

Lock first conceals the native webview, invokes fixed JavaScript, clears React state and aborts its fetch, then waits for server-side session revocation before revealing the sign-in screen. API logout cancels that session's generation. Windows SessionLock notifications invoke the same path, but an actual Windows lock/unlock cycle remains an owner check. The dedicated profile may retain browser files; authentication cookies are session cookies and native startup explicitly revokes any restored session. Full secure deletion of WebView2 caches is not claimed.

## Stream contract and limitations

POST `/api/stream` accepts a GUID requestId and a prompt of 1–2000 characters. SSE events are `accepted`, `phase`, `delta`, `completed`, `cancelled`; HTTP/network/parser failures become client `failed`/`interrupted` states. `delta` is the M1A equivalent of `text_delta`. Responses are fixed text and are visibly labeled simulated. No user prompt is sent externally or retained in server attempt metadata.

The server rejects repeated IDs and concurrent generations within a session. Cancellation is session-scoped. Attempt metadata is bounded to 1000 entries for the whole spike process and cleared by logout or API restart; reaching that bound returns 409. This is not durable idempotency or resumable streaming. A browser reload loses the conversation. A network break does not silently resubmit. Later persistence/recovery milestones must replace these limitations.

## Remaining hardening

Production certificate provisioning and lifecycle, durable Identity storage, crash recovery, cache/privacy policy, signed packaging, exhaustive native security tests, real multi-monitor qualification, and performance optimization remain later work. The development certificate is not a production distribution strategy. Free framework/library use adds no project expenditure; WebView2 Runtime retains Microsoft's redistribution terms.
