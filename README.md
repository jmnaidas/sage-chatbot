# Sage — Your Personal AI Desktop Companion

Your go-to for knowledge.

Just ask Sage.

M1A implements a Windows desktop feasibility spike: a native WPF widget and one persistent WebView2 content window, a shared statically exported Next.js UI, and a loopback ASP.NET Core host. All replies are **deterministic simulations**, not AI inference.

**M1A — CLOSED WITH APPROVED EXCEPTIONS.** Thirty acceptance gates passed; A12 remains unverified with an approved M6 deferral, and A30 remains failed with an accepted temporary performance deviation through M6. This is not an unconditional 32/32 PASS.

The current implementation is not a production assistant. No documents, AI providers, database, background monitoring, cloud service, or paid dependency has been introduced. M1B — Local AI and Evidence Slice is the next authorized planning milestone; implementation has not begun.

- [Setup, builds and startup](docs/setup.md)
- [Architecture and security boundaries](docs/architecture.md)
- [Desktop operation and owner checks](docs/desktop.md)
- [Official M1A closure and approved exceptions](docs/milestones/m1a-closure.md)
- [M1A final acceptance evidence](docs/milestones/m1a-final-acceptance.md)
- [Project roadmap](docs/roadmap.md)
- [Technical debt and deferred qualification](docs/technical-debt.md)
- [M1A correction implementation record](docs/milestones/m1a-corrections.md)
- [Original M1A validation record](docs/milestones/m1a-validation.md)
- [Approved visual direction and M2 backlog](docs/product.md)
- [Architecture decisions](docs/decisions/)

**Sage requires two separately started components.** In terminal 1 run `.\scripts\start-api.ps1` and leave it open. In terminal 2 run `.\scripts\start-desktop.ps1`. Starting the API alone does not launch Buddy. Run both as the same ordinary Windows user. Invalid owner passwords now produce Identity policy feedback and a retry prompt; empty input cancels. Use **More actions (ellipsis) → Exit** or tray **Exit** to terminate the desktop. The API stops separately with Ctrl+C in terminal 1.

Repository layout: `src/Sage.Desktop`, `src/Sage.Api`, `src/sage-web`, `tests/Sage.Tests`, `scripts`, and `docs`. The JavaScript lockfile records the restored dependency graph. Build outputs and local validation files are ignored.
