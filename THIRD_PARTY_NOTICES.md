# Third-party notices · source checkout

The MIT license covers original Sage source and associated documentation. The project uses original Buddy and Chat Emblem designs, a locally generated icon and application screenshots. External marks and third-party material remain subject to their respective owners’ rights. Preserve upstream notices when redistributing.

This repository supplies source, a fictional workshop catalog, dependency specifications and lock metadata. It does not distribute a Windows package, installed libraries, third-party runtimes, Docker images, model weights or personal data.

## Separately restored components

- Microsoft .NET, ASP.NET Core Identity and Entity Framework Core packages use MIT terms. Retain applicable runtime and third-party notices for self-contained builds.
- Npgsql and its PostgreSQL EF provider use the PostgreSQL License. PostgreSQL and pgvector have their own upstream notices.
- PdfPig uses Apache-2.0. Preserve license and applicable notices and identify modifications when redistributing.
- Microsoft WebView2 SDK uses Microsoft terms in its NuGet LICENSE.txt. Obtain Evergreen separately. Review Microsoft redistribution terms before shipping any binaries.
- Next.js, React, React DOM, react-markdown and remark-gfm use MIT terms. See src/sage-web/package-lock.json for the exact dependency tree and license fields. This includes permissive packages and platform-specific or tooling dependencies with additional conditions, including MPL-2.0 (Lightning CSS and axe-core), LGPL-3.0-or-later components (libvips builds), and CC BY 4.0 data (caniuse-lite). Retain attribution and comply with source availability and relinking obligations when applicable to distributed artifacts.
- Development tools including TypeScript, Playwright, Vitest, xUnit and test SDKs retain their package licenses. Check corresponding package metadata and bundled license files for the versions restored.

## External services and models

Obtain Docker Desktop under its applicable subscription terms and Ollama separately. Gemma use is subject to the [Gemma terms](https://ai.google.dev/gemma/terms). Verify the exact [Nomic embedding model](https://huggingface.co/nomic-ai/nomic-embed-text-v1.5) and license before deployment. No model terms are superseded by the project license.

Before distributing compiled software, generate an inventory for the actual target platform, include all necessary license texts and notices, and separately clear the runtime, web bundle, native dependencies, images and model terms. This review concerns the source checkout only.
