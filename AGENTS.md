# WorkflowManagerService

Platform 1: a standalone workflow / approval / ACL platform that upper domain
systems (Task Management System, CRM, ERP) consume as a service, and that pairs
with Platform 2 (AI Manager) over explicit contracts.

**Authoritative design docs are in `docs/` — read them before changing architecture:**
- `docs/workflow_manager_service_technical_specification.md` — domain model, ACL/ACE resolution, `workflow_mgr` schema, integrations
- `docs/workflow_manager_service_execution_plan.md` — the phase plan (Phase 0 → 8). Follow it in order; do not skip ahead.

## Stack (verified — change the pins deliberately, don't drift)

| Concern | Choice |
|---|---|
| TFM | `net10.0`, SDK pinned to `10.0.301` by `global.json` (only SDKs 8/9/10 are installed — no .NET 11 SDK, so `net11.0` is impossible here) |
| Engine | Elsa Workflows 3.x — `Elsa.Workflows.Core`/`Runtime` `3.11.3`, `Elsa.EntityFrameworkCore.PostgreSql` `3.5.3` (the 3.x EF-persistence line stops at 3.5.3; the skew is intentional) |
| Jobs | Hangfire + `Hangfire.PostgreSql` `1.21.1` |
| Persistence | EF Core `10.0.16` + `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4`, schema `workflow_mgr` |
| API | ASP.NET Core + SignalR + OIDC/JWT bearer |
| UI | Blazor (`UI.Web`) + MudBlazor `9.16.0`. The Flutter mobile companion is a separate repo — only its API/SignalR contract lives here |
| Observability | Serilog (PostgreSQL sink) + OpenTelemetry |

## Commands

```bash
dotnet build                                   # whole solution
dotnet test                                    # all tests
dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj
dotnet test --filter "FullyQualifiedName~Core_must_not"    # one rule
docker compose up -d postgres                  # local PostgreSQL 16
docker compose exec -T postgres psql -U workflow_manager -d workflow_manager
```

- The solution file is **`WorkflowManager.slnx`** (new .NET 10 XML format), not `.sln` — `dotnet sln` commands need the `.slnx` name.
- `dotnet add package` accepts **one** package per call; several packages in one call are silently dropped.
- Versions live in `Directory.Packages.props` (Central Package Management), never in a `.csproj`.
- `TreatWarningsAsErrors=true`: warnings fail the build, and NuGet audit findings (NU1903) fail it too. Fix the version — do not suppress the warning.
  - `Serilog.AspNetCore` is pinned to `10.0.0`, not `11.x`: the 11.x line pulls `Microsoft.Extensions.* 11.0.0` (a `net11.0` build) and with it the vulnerable `System.Text.Json 11.0.0`.
  - `Microsoft.Bcl.Cryptography`, `Microsoft.Extensions.Validation`, `System.Text.Json` are pinned as transitive fixes for GHSA-jhxf-6qff-p2jg / GHSA-rqwp-67g9-2w53.

## Clean Architecture — enforced by tests, not by convention

`tests/WorkflowManager.ArchTests` (6 rules) fails the build if any of these break:

- `Core` → no `Application` / `Infrastructure` / `Service.Api` / `UI.Web` / `Client.Contracts`, and no Elsa, Hangfire, EF Core, Npgsql, Serilog, ASP.NET Core
- `Application` → no `Infrastructure` / `Service.Api` / `UI.Web`, and no engine or ORM types
- `Client.Contracts` → no Elsa, Hangfire, EF Core, and no internal layers
- `UI.Web` → no direct `Infrastructure` reference

The rules assert on raw assembly references, so a leak fails even when no type consumes it yet. `Core` carries **zero** package references — keep it that way.

Layer map: `Core` = domain + ports · `Application` = use cases + policies · `Infrastructure` = EF/Elsa/Hangfire/OIDC/Serilog/OTel · `Service.Api` = REST + SignalR + hosting · `Client.Contracts` = public DTOs and events only.

## Local PostgreSQL

- `cp .env.example .env`, then `docker compose up -d postgres`. The `workflow_mgr` schema is created by `docker/postgres/init/01-create-workflow-mgr-schema.sql`.
- Init scripts run **only on a fresh volume** — use `docker compose down -v` to re-trigger them.
- `POSTGRES_PASSWORD` deliberately has no default: compose fails fast when `.env` is missing rather than starting with a guessable credential.

## Domain semantics that are easy to get wrong

The domain rules below are fixed by the spec and are covered by `Core.Tests`. Read them before touching the ACL evaluation or the state machine.

- **Deny overrides Allow, always** — an explicit `Deny` beats an `Allow` from *any* scope, including a more specific one. This is not the "most specific scope wins" rule; do not implement it that way.
- **Two hierarchies, evaluated separately** — the platform chain (Tenant → Definition → Instance → Step/ApprovalTask) and the domain chain (an upper system's Project → Task) are independent. Each is evaluated on its own and then combined: a deny in either one denies. A chain with no matching entry has no opinion — it does not veto the other chain.
- **Scope chains are ordered most-specific-first** and inheritance stops at the first scope that does not inherit from its parent. All lists of one scope belong together and are considered together.
- **Group membership expands to ancestor groups** — a member of "Junior Devs" is also treated as a member of its parent "Devs", so a group-level entry covers the whole subtree.
- **Default deny**: no matching entry anywhere denies the request. Lists belonging to another tenant are ignored.
- **Domain events are raised by aggregates** and drained by the Application layer after the unit of work. `WorkflowInstance` publishes `ApprovalRequestedEvent`; `ApprovalTask` publishes `ApprovalDecidedEvent` — neither publishes both.
- **The AI Manager contract DTOs live in Core** (`IAiManagerClient`, `AiEvaluationRequest/Result`), because the port is defined in Core and `Client.Contracts` must not reference Core. Phase 4 exposes the public client-facing shape separately.
- `Core` layout: `Workflows/` (entities, state machine, events) · `Security/` (identity, ACL/ACE, pure evaluation) · `Auditing/` · `Abstractions/` (ports).

## Application layer

- **Pipeline order** is set by each behavior's `Order` (lower runs first, outermost): `Audit` (5) → `CorrelationId` (10) → `Validation` (20) → `Authorization` (30) → handler. The audit behavior wraps the others, so a denied or failed request is still recorded.
- **Authorization** applies to any request implementing `IAuthorizableRequest`: it checks the permission *and* the tenant (the actor's tenant must match the resource's tenant). A denial throws `AuthorizationDeniedException`.
- **Approval rules**: approving releases the instance (it resumes and the engine continues), rejecting fails the parent instance with the reason recorded, delegating reassigns the task and keeps it pending.
- **Extension hooks**: `IPermissionProvider` (register domain permission keys) and `IAclExtensionProvider` (contribute domain access control entries) live in `Application/Security` and are resolved from DI. An upper system that implements them in-process references the **Application** assembly; a system that only integrates over REST/SignalR uses `Client.Contracts` instead.
- **Domain events are not published yet** — the audit behavior writes one request-level audit record per request. Publishing domain events (outbox, SignalR) is Phase 3 work.
- The Application layer may reference exactly one package: `Microsoft.Extensions.DependencyInjection.Abstractions`, for the request dispatcher. Everything else it needs lives in Core.

## Phase status

- **Phase 0** (repo, solution, guardrails, local PG) — done.
- **Phase 1** (`Core`: domain entities, ACL/ACE + pure evaluation, audit model, ports) — done.
- **Phase 2** (`Application`: use cases, ACL authorization service, extension hooks, pipeline behaviors) — done.
- **Phases 3–8** — not started. Continue from the execution plan; verify each phase with `dotnet build` + `dotnet test` (including `ArchTests`) before moving on.

## Git and host tooling

- `develop` is the base branch, `master` the release target. Never commit straight to `develop`.
- **This repo is not registered yet** in `/home/fekry/Projects/.hermes/youtrack-map.json`, and `gitwf` / `yt-project` are **not installed on this host** — `gitwf start` and `gitwf finish` will fail until they are. Until then branch `feature/<ISSUE-ID>` off `develop` by hand.
- `codecheck` / `design-review` (the global quality gates) are **not installed here** either; `dotnet build` + `dotnet test` are the gates that actually run.
- Host policy that still applies: `~/.config/opencode/AGENTS.md`, `~/.config/agent-policy/git-workflow.md`, `~/.config/agent-policy/code-quality.md`.
