# AI working journal

Running log of requests and implementation decisions. This prototype deliberately uses fictional names and synthetic data; no insurer brand, proprietary material, or real claimant information is included.

## 2026-12-04 — Initial build request

**Request:** Build a local prototype of a motor and property claims platform for six APAC markets. Prioritize a .NET or Java backend, then add a shared Angular app if time allows. Support claimant intake, status tracking and information replies; staff assignment, assessment, decisions and settlement; workload and liability visibility. Include meaningful Git history, local run instructions, this journal, and architecture notes. Do not publicly host the app or use proprietary branding/material.

**Accepted**

- Selected .NET 10 minimal API because the requested backend-first design fits a small, strongly typed API with built-in JSON support.
- Added one Angular claimant/staff application with report/track and queue/detail workflows.
- Modeled AU, SG, HK, NZ, MY, and JP with their local currencies. These are sample market configurations, not a representation of any insurer's actual operating footprint.
- Added explicit lifecycle validation and per-market exposure totals. Exposure is not combined across currencies.

**Challenged / trade-offs**

- The brief mentions REST/HTTP and Kafka but asks us to decide their boundaries. Interactive claim actions use REST. This local prototype does not start Kafka: it records a small event history alongside each JSON snapshot. Kafka is deferred until there is an actual async consumer and operational need.
- Durable JSON storage was chosen over introducing a database service for a first-run local demo. It is guarded for one API process only; a multi-instance deployment needs transactional database storage.
- The Angular claimant/staff switch is not security. Real authentication and authorization must be server-enforced before handling real claims.
- Document names are recorded as metadata; file transfer and storage are out of scope. The UI states this rather than implying files were uploaded.
- A generic Harbor Claims identity and synthetic `.test` data replace the requested company-specific context to comply with the no-branding/no-proprietary-material constraint.

**Environment adjustment**

- The machine had Node 24.14. Angular 22's declared engine range started at Node 24.15, so Angular 21.2.27 was selected instead; it supports the installed Node runtime and keeps the UI on a current Angular release line.

## Ongoing entries

Append each new user request that changes implementation direction, and record what was accepted, challenged, or overridden with a short reason.

## 2026-12-04 — Dependency review during implementation

**Request/context:** Dependency installation reported vulnerable transitive Angular build dependencies.

**Accepted:** Patched the Angular CLI/build-tool releases within Angular 21 and updated vulnerable transitive packages. Added explicit npm overrides for `tar`, `glob`, and `minimatch` after the compatible-only update left findings unresolved. The post-fix package install reports zero vulnerabilities and the CVE rescan is clean.

**Challenged / overrode:** Rejected `npm audit fix --force` because its proposed resolution would downgrade the Angular CLI to 18.2.21. Instead, updated the selected Angular 21 patch releases and pinned only the affected transitive packages. The clean production build and API smoke test were rerun after these changes.
