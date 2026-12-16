# Sage · Windows technical preview

A local WPF companion with a WebView2 workspace, ASP.NET Core over loopback HTTPS, local Ollama inference, PostgreSQL and a separate document worker. The sample catalog is twelve fictional workshops. Ask “How many seats are in the Birch workshop?” in sample Knowledge mode. Personal Knowledge searches the selected collection. Verify every source. Answers can be wrong. Use synthetic, non-sensitive files only.

The owner accepted Sage 0.9.0 for personal Windows use after seven usability checks. These checks covered the installed internal preview. This public checkout uses an independent fictional catalog. Major feature development has concluded. This personal preview is in maintenance. Independent language and grounding review, production security qualification and the desktop memory objective remain open. The original model feasibility assessment failed. No production model has been accepted.

## Fresh isolated development PC

Use supported x64 Windows, WebView2 Evergreen, PowerShell 7.4+, patched .NET 10 SDK compatible with global.json, Node 24/npm, Docker Desktop with desktop-linux and Compose, and local Ollama with gemma3:4b and nomic-embed-text:latest. Review Docker eligibility and dependencies before use. Model weights, toolchains and database images are separate. Review upstream terms for Gemma, Nomic, WebView2, Docker Desktop, PostgreSQL, pgvector and application packages in project and lock files. No redistribution rights for those assets are granted here. Original Sage source is available under the [MIT License](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md).

Start Docker and Ollama. Ensure ports 55432 and 7243 are free. Review scripts before trusting the development certificate or provisioning storage. Do not share an existing installation or database with this checkout. From the repository root in PowerShell, stop on any failure.

    dotnet dev-certs https --trust
    foreach($project in 'src/Sage.Api','src/Sage.Desktop','src/Sage.Worker','tools/Sage.Migrate'){dotnet build $project; if($LASTEXITCODE){throw $project}}
    Push-Location src/sage-web
    npm ci
    npm run build
    Pop-Location
    dotnet test tests/Sage.Tests
    ./scripts/build-vector.ps1
    ./scripts/bootstrap-db.ps1 -Target dev
    ./scripts/provision-roles.ps1 -Target dev
    ./scripts/prepare-worker.ps1 -Target dev
    ./scripts/install-vector.ps1 -Target dev
    ./scripts/migrate-dev.ps1 -Target dev -Execute
    ./scripts/stop-db.ps1 -Target dev

For first and subsequent launches run the following, keep the console open and follow local account prompts. Exit from the tray. Never pass a password as an argument.

    ./scripts/start-sage.ps1 -Provider ollama

The launcher displays progress and waits for a visible locked sign-in screen. If Docker image inspection times out, only a provisioned local deployment with a recent verified backup and matching TLS and database identity can start in degraded mode. New backups require Docker management to recover. If setup stops, preserve the target and inspect Docker context, model names, certificate trust and deployment readiness. Never erase storage to fix startup. Database integration tests require a separately provisioned disposable target. Earlier docs describe the historical desktop baseline and are superseded here. No production security, AI quality or data recovery guarantee.
