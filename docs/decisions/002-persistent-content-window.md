# ADR 002 — Native widget and persistent content window

Status: approved architecture, core continuity exercised. Date: 2026-11-27.

**Context.** Mini/Full presentation must not duplicate browser sessions or generation requests.

**Decision.** Maintain two WPF windows: a native symbol widget and one content window containing one WebView2 instance. Resize and relayout the content window; hide it without disposing its webview. Keep presentation state independent from authentication and generation.

**Alternatives.** Separate webviews for Widget/Mini/Full and separate React applications were rejected because they multiply sessions and require synchronization.

**Consequences.** In-memory messages and drafts survive presentation changes. Hidden WebView2 processes remain allocated. Closing content hides Sage; only explicit Exit disposes it.

**Validation evidence.** Live Mini→Full streaming continued; Full→Mini retained messages and a draft. A collapsed response completed while hidden and was present on restoration. React tests assert one send across presentation changes. Single-instance restoration and explicit exit were exercised.

**Remaining risks.** Exhaustive focus/drag/tray behavior, crash recovery and measured visual transition latency remain unqualified.

**Fallback conditions.** A reproduced hidden-webview interruption or state loss must be corrected while retaining one shared controller before considering another lifecycle design. No such interruption was observed in the bounded check.
