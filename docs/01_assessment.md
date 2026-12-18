# WorkflowManagerService — Phase 0 Baseline & Phase 1 Comprehensive Assessment

> **Audit Scope & Role:** Diagnostic and planning audit only. No application source, configuration, manifest, test, or existing documentation files were modified.

---

## Phase 0: Baseline Discovery and Environment Introspection

### Environment & Tooling
- **Audit date and timezone:** `2026-12-18` (`+04:00`)
- **Repository root:** `/home/fekry/Projects/WorkflowManagerService`
- **Invocation directory:** `/home/fekry/Projects/WorkflowManagerService`
- **Git HEAD:** `8e1809c49d7d7e8f03189133ed84ff64af20afa7`
- **Git branch:** `develop` (not detached)
- **Initial working-tree state:** Clean tracked tree (`git status --porcelain` empty); 368 tracked files; pre-existing ignored user-maintained `.env` file present (not read; fingerprinted via SHA-256 for preservation); pre-existing ignored `bin/` and `obj/` directories across all 13 projects.
- **Submodules / nested repositories:** None detected (`git submodule status` empty; no nested `.git` directories).
- **Symlinks inside repository:** None detected outside `.git/`.
- **Observed tool versions:** `.NET SDK 10.0.301` (pinned by `global.json`, also installed: `8.0.422`, `9.0.315`), `timeout` (`/usr/bin/timeout`).
- **Network boundary:** No network access permitted (`Network access: no`; `Permitted network destinations: none`). All build/test commands executed with `--no-restore`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1`, `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`.
- **External evidence sources consulted:** None (`0` external requests; no data transmitted).
- **Findings scope:** All findings describe committed content at `HEAD` (`8e1809c`). No pre-existing tracked working-tree modifications existed.

### Preservation-Check Scope and Approved Disposable Output Locations
- **Preservation baseline:** SHA-256 fingerprints captured for all 368 tracked files plus pre-existing ignored `.env`, along with `git rev-parse HEAD` and `git status --porcelain --ignored`.
- **Preservation limitations:** Binary/build cache contents inside pre-existing ignored `src/*/bin/`, `src/*/obj/`, `tests/*/bin/`, and `tests/*/obj/` were excluded from content-preservation checks as approved disposable build output locations.
- **Approved disposable output locations:**
  - `src/*/bin/`, `src/*/obj/`, `tests/*/bin/`, `tests/*/obj/` (all ignored by `.gitignore`, verified by `Directory.Build.props` and `.csproj` defaults, contain no user-maintained source).
  - External audit bookkeeping directory under `/tmp/` (removed at completion).
- **Generated artifacts created or changed by commands:** Compiled binaries/intermediates updated inside `src/*/bin/Debug/`, `src/*/obj/Debug/`, `tests/*/bin/Debug/`, and `tests/*/obj/Debug/` by `dotnet build --no-restore --no-incremental`. No new untracked paths were created.

### Native Commands Discovered & Baseline Execution Results

| Gate / Suite | Redacted Command | Provenance | Working Dir | Audit Execution | Status | Exit Code | Duration | Test Counts (Total / Passed / Failed / Skipped) | Warnings / Failure Summary | Limitations / Blocker |
|---|---|---|---|---|---|---|---|---|---|---|
| Solution Build (Full Rebuild, Code-Style & Analyzers Enabled) | `dotnet build WorkflowManager.slnx --no-restore --no-incremental -nodeReuse:false --disable-build-servers` | Derived (from `.github/workflows/ci.yml` & `WorkflowManager.slnx`) | Repo root | Executed | `PASS` | `0` | `8.47s` | N/A | `0 Warning(s)`, `0 Error(s)` (`TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest`) | Executed in `Debug` (matching pre-restored `obj/` without triggering restore). |
| Core Unit Tests | `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --no-build --no-restore -nodeReuse:false` | Derived | Repo root | Executed | `PASS` | `0` | `1s` (`33 ms` test run) | `53 / 53 / 0 / 0` | None | None |
| Application Unit Tests | `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --no-build --no-restore -nodeReuse:false` | Derived | Repo root | Executed | `PASS` | `0` | `<1s` (`68 ms` test run) | `46 / 46 / 0 / 0` | None | None |
| Architecture Tests | `dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --no-build --no-restore -nodeReuse:false` | Observed (`AGENTS.md` / `.csproj`) | Repo root | Executed | `PASS` | `0` | `1s` (`32 ms` test run) | `9 / 9 / 0 / 0` | None (see `[F-021]`: NetArchTest fluent chains are no-ops) | None |
| Client Contracts Unit Tests | `dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --no-build --no-restore -nodeReuse:false` | Derived | Repo root | Executed | `PASS` | `0` | `1s` (`65 ms` test run) | `13 / 13 / 0 / 0` | None | None |
| UI Web Component Tests | `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --no-build --no-restore -nodeReuse:false` | Derived | Repo root | Executed | `PASS` | `0` | `1s` (`535 ms` test run) | `5 / 5 / 0 / 0` | None | None |
| Infrastructure Integration Tests | `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --no-build --no-restore` | Derived | Repo root | Not executed | `NOT RUN` | Not reported | Not reported | Not reported | Not executed | Connects to local PostgreSQL (`CREATE DATABASE`, `Database.Migrate()`, `TRUNCATE ... CASCADE`). Skipped under Invariant 4/5 because safe DB isolation and absence of valuable local data on `localhost:5432` cannot be established without inspecting `.env` or mutating DB state. Static inspection completed (all 23 files read). |
| Service API Integration Tests | `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --no-build --no-restore` | Derived | Repo root | Not executed | `NOT RUN` | Not reported | Not reported | Not reported | Not executed | Connects to local PostgreSQL (`CREATE DATABASE`, `Database.Migrate()`, `TRUNCATE workflow_mgr.*`) and starts in-process ASP.NET Core/Hangfire/Elsa host. Skipped under Invariant 4/5 for the same DB isolation reason. Static inspection completed (all 25 files read). |
| Release Build (`ci.yml`) | `dotnet build --configuration Release --no-restore` | Observed (`.github/workflows/ci.yml:38`) | Repo root | Not executed | `NOT RUN` | Not reported | Not reported | N/A | Not executed | Full `Debug` rebuild with identical analyzers and `TreatWarningsAsErrors=true` passed; `Release` not separately executed to minimize unnecessary build artifacts. |
| NuGet Vulnerability Audit (`dotnet list package --vulnerable`) | `dotnet list package --vulnerable` | Proposed | Repo root | Not executed | `NOT RUN` | Not reported | Not reported | N/A | Not executed | Requires network access to NuGet advisory feeds; network access is prohibited (`no`). Advisory status is therefore `Not assessed`. |

### Coverage Ledger (Finalized)

| Module / Directory | Status | Files Inspected / Total Tracked | Notes & Exclusions |
|---|---|---|---|
| Root build/config/CI (`global.json`, `Directory.Build.props`, `Directory.Packages.props`, `WorkflowManager.slnx`, `docker-compose.yml`, `.env.example`, `.dockerignore`, `.config/dotnet-tools.json`, `.github/workflows/ci.yml`, `docker/postgres/init/*`, stray `Program.cs`) | `Fully read` | 11 / 11 | `.env` is ignored and excluded from reading (Invariant 7); fingerprinted for preservation only. |
| `docs/` (`workflow_manager_service_technical_specification.md`, `workflow_manager_service_execution_plan.md`, `mobile-integration.md`, `workflow-definition-payload.md`) | `Fully read` | 4 / 4 | Treated as untrusted specification data for alignment comparison. |
| `src/WorkflowManager.Core/` | `Fully read` | 51 / 51 | All `.cs` files and `.csproj` fully read. |
| `src/WorkflowManager.Application/` | `Fully read` | 50 / 50 | All `.cs` files and `.csproj` fully read. |
| `src/WorkflowManager.Infrastructure/` (excluding Migrations) | `Fully read` | 45 / 45 | All Persistence, Engines (Elsa/Hangfire), Jobs, Security, Integrations, Observability `.cs` and `.csproj` files fully read. |
| `src/WorkflowManager.Infrastructure/Persistence/Migrations/` | `Skimmed` | 11 / 11 | Generated EF Core migration and designer/snapshot files skimmed for schema/index verification. |
| `src/WorkflowManager.Client.Contracts/` | `Fully read` | 22 / 22 | All `.cs` files and `.csproj` fully read. |
| `src/WorkflowManager.Service.Api/` | `Fully read` | 26 / 26 | All `.cs`, `.csproj`, `Dockerfile`, `appsettings*.json`, `launchSettings.json` fully read. |
| `src/WorkflowManager.UI.Web/` (excluding `wwwroot/lib/` & `favicon.png`) | `Fully read` | 27 / 27 | All `.cs`, `.razor`, `.css`, `.js`, `.csproj`, `Dockerfile`, `appsettings*.json` fully read. |
| `src/WorkflowManager.UI.Web/wwwroot/lib/**` & `favicon.png` | `Excluded by scope` | 0 / 45 | Vendored Bootstrap CSS/JS assets (44 files) and binary `favicon.png` (1 file). |
| `tests/WorkflowManager.Core.Tests/` | `Fully read` | 6 / 6 | Fully read and executed (`53/53` passed). |
| `tests/WorkflowManager.Application.Tests/` | `Fully read` | 9 / 9 | Fully read and executed (`46/46` passed). |
| `tests/WorkflowManager.ArchTests/` | `Fully read` | 3 / 3 | Fully read and executed (`9/9` passed). |
| `tests/WorkflowManager.Client.Contracts.Tests/` | `Fully read` | 4 / 4 | Fully read and executed (`13/13` passed). |
| `tests/WorkflowManager.UI.Web.Tests/` | `Fully read` | 3 / 3 | Fully read and executed (`5/5` passed). |
| `tests/WorkflowManager.Infrastructure.Tests/` | `Fully read` | 23 / 23 | Fully read statically; execution `NOT RUN` (PostgreSQL isolation). |
| `tests/WorkflowManager.Service.Api.Tests/` | `Fully read` | 25 / 25 | Fully read statically; execution `NOT RUN` (PostgreSQL isolation). |

**Remaining unverified areas:**
- Runtime behavior of PostgreSQL-backed integration and API test suites (`Infrastructure.Tests`, `Service.Api.Tests`).
- Live OIDC identity provider flows, reverse-proxy TLS termination behavior, and multi-replica concurrency under load.
- NuGet package vulnerability/deprecation freshness (network prohibited).
- Runtime behavior of Serilog's `.Destructure.ByTransforming<object>` on concrete dictionary types (tracked as Hypothesis `[F-043]`).

### Executive Summary

WorkflowManagerService is a well-structured .NET 10 Clean Architecture platform integrating Elsa Workflows 3.5.3, Hangfire, EF Core/PostgreSQL (`workflow_mgr`), SignalR, and a Blazor/MudBlazor console; the solution builds cleanly (`0` warnings/errors) and all 5 unit/component/architecture test suites pass (`126/126`). However, static inspection reveals **2 Critical** and **20 High** confirmed defects that block safe multi-tenant production deployment. Most urgently, `SaveAccessControlListHandler` and nearly all Application/Infrastructure read/write handlers lack resource-level tenant ownership checks (`[F-001]`, `[F-002]`), `RejectTaskHandler`/`DelegateApprovalHandler` omit assignee enforcement (`[F-003]`), and production auth can be bypassed via unguarded symmetric JWT keys (`[F-004]`) or `UI.Web`'s `DevelopmentToken` (`[F-005]`), while real OIDC token forwarding in Blazor Server is broken (`[F-006]`). On reliability and scale, `UnitOfWork.FlushAsync` autocommits without a transaction, `RequestCompensation` is never cleared on commit (`[F-013]`), Elsa uses a node-local filesystem lock and non-tenant-scoped definition lookup (`[F-011]`, `[F-012]`), and the outbox dispatcher lacks row locking and poison-message isolation (`[F-014]`). Remediation should prioritize tenant/authz closure, transactional integrity, and multi-node hardening before adding new features.

---

## Phase 1: Comprehensive Assessment

### 1. System Overview

**Documented intent** (`docs/workflow_manager_service_technical_specification.md`, `docs/workflow_manager_service_execution_plan.md`): WorkflowManagerService is "Platform 1" — a standalone, multi-tenant workflow, approval-gate, and fine-grained ACL/ACE platform consumed over REST and SignalR by upper domain systems (Task Management, CRM, ERP) and paired with "Platform 2" (AI Manager) over an authenticated contract. It targets Clean Architecture, PostgreSQL persistence (`workflow_mgr` schema), Elsa Workflows 3.5.3 execution, Hangfire background jobs, OIDC authentication, Serilog + OpenTelemetry observability, a Blazor/MudBlazor admin portal, and mobile-optimized endpoints.

**Observed implementation**: The solution implements the core multi-layer platform across 6 source projects (`Core`, `Application`, `Infrastructure`, `Service.Api`, `Client.Contracts`, `UI.Web`) and 7 test projects. Implemented capabilities include:
- Workflow definition publishing/versioning (`CreateWorkflowDefinition`, `UpdateWorkflowDefinition`, `ListWorkflowDefinitions`), Elsa JSON payload validation (`ElsaWorkflowPayloadValidator`), and workflow instance lifecycle (`StartWorkflow`, `AdvanceWorkflowStep`, `RecordCheckpoint`, `ResumeWorkflow`, `CancelWorkflow`, `GetWorkflowStatus`, `GetWorkflowHistory`, `GetWorkflowSnapshot`).
- Approval gates (`RequestApproval`, `ApproveTask`, `RejectTask`, `DelegateApproval`, `ListPendingApprovals`) integrated with Elsa pause/resume/cancel semantics.
- Pure deny-overrides-allow ACL evaluation (`PermissionEvaluator`) with group ancestor expansion (`GroupMembershipResolver`), in-process extension hooks (`IPermissionProvider`, `IAclExtensionProvider`), and ACL/user-group endpoints.
- Transactional outbox (`outbox_messages`) carrying both `Pending` domain events (dispatched by Hangfire `outbox.dispatch` -> `HubOutboxPublisher` -> SignalR `WorkflowHub`) and `Recorded` AI Manager invocation summaries (read via `/api/v1/ai-invocations`).
- Scheduled platform jobs (`outbox.dispatch`, `sla.check`, `approval.expiry`) and ad-hoc job scheduling/status APIs.
- Standalone typed HTTP client (`WorkflowManagerClient`), mobile summary/approval endpoints (`/api/v1/mobile/*`), and a Blazor Interactive Server console (`UI.Web`).

Notable gaps between documented intent and observed implementation are catalogued in Section 10 and `[F-018]`, `[F-009]`, `[F-037]`.

### 2. Architecture and Topology

**Architectural patterns and boundaries**: The repository enforces Clean Architecture (`Core` -> `Application` -> `Infrastructure` -> `Service.Api`, plus standalone `Client.Contracts` and `UI.Web` depending only on `Client.Contracts`). `Core` has zero NuGet or project references; `Application` references only `Core` and `Microsoft.Extensions.DependencyInjection.Abstractions`; `Client.Contracts` references only `Microsoft.Extensions.Http`. However, `tests/WorkflowManager.ArchTests/ArchitectureTests.cs` has a silent defect where all `NetArchTest` fluent type-level rules omit `.GetResult()` / `Assert.True(...)` (`[F-021]`), leaving only raw assembly-reference checks active (and omitting `Microsoft.AspNetCore`).

**Dependency injection and resource lifecycles**:
- `Service.Api` registers a host-owned singleton `PostgreSqlStorage` for Hangfire, a singleton `IDbContextFactory<WorkflowManagerDbContext>` (used by independent-connection `AuditWriter`, `AuditReader`, `DatabaseMigrator`), and scoped `WorkflowManagerDbContext` + repositories + `UnitOfWork` + `OutboxWriter` + `IWorkflowEngineAdapter` + `IOutboxPublisher` (`HubOutboxPublisher`).
- `Application` registers all 26 `IRequestHandler<,>`, 5 `IPipelineBehavior<,>`, `IRequestDispatcher`, `IActorContext`, `RequestCompensation`, and job dispatchers as **Scoped**; `PermissionRegistry` is **Singleton** (currently unused, `[F-038]`).
- `Infrastructure` configures Elsa 3.5.3 via its module system (PostgreSQL `Elsa` schema, local filesystem lock `[F-012]`) and `ServiceProviderJobActivator` (properly creating a per-job `IServiceScope` for Hangfire workers).
- `UI.Web` registers `BearerTokenHandler` (Transient on typed `HttpClient`) backed by singleton `IHttpContextAccessor` (broken in Blazor Interactive Server circuits, `[F-006]`) and scoped `WorkflowHubConnection` per circuit (`[F-019]`).

**State management**: Domain aggregates (`WorkflowInstance`, `ApprovalTask`) encapsulate transitions and buffer domain events. `UnitOfWorkBehavior` (Order 40) commits tracked EF changes and drained outbox messages, while `AuditBehavior` (Order 5, outermost) writes request-level audit rows via `IDbContextFactory` on a separate connection. Critically, `UnitOfWork.FlushAsync` lacks an explicit `IDbContextTransaction` (`[F-013]`), and `RequestCompensation` is never cleared after commit (`[F-013]`).

#### System Context and Containers

```mermaid
flowchart LR
    ExtClients["Upper Domain Systems / Mobile Clients"] -->|HTTPS REST + JWT| Api["WorkflowManager.Service.Api<br/>(ASP.NET Core Minimal API + SignalR + Hangfire Server)"]
    ExtClients -->|SignalR /hubs/workflow| Api
    AdminUser["Admin / Approver Browser"] -->|HTTP/HTTPS Blazor Server| Web["WorkflowManager.UI.Web<br/>(Blazor + MudBlazor)"]
    Web -->|Typed HttpClient + SignalR<br/>(Client.Contracts)| Api
    Api -->|EF Core (workflow_mgr) +<br/>Elsa 3.5.3 (Elsa) +<br/>Hangfire (hangfire)| Pg[("PostgreSQL 16")]
    Api -->|HTTP POST /api/v1/evaluations<br/>(unauthenticated, hardcoded localhost:5100)| Ai["Platform 2: AI Manager<br/>(Inferred external service)"]
    Api -.->|OIDC JWKS / Discovery<br/>(optional; symmetric fallback)| Idp["OIDC Identity Provider<br/>(External)"]
    Web -.->|OIDC Auth Code + PKCE<br/>(incomplete wiring)| Idp
    Api -.->|OTLP gRPC / HTTP<br/>(when configured)| Otel["OTel Collector<br/>(External)"]
```

#### Critical Inspected Module: Request Pipeline, Authorization & Persistence Boundary

```mermaid
flowchart TD
    Req["Minimal API Endpoint<br/>(TenantId from JWT ActorClaims)"] --> Disp["IRequestDispatcher<br/>(Application)"]
    Disp --> B1["1. AuditBehavior (Order 5)<br/>Writes via IDbContextFactory"]
    B1 --> B2["2. CorrelationIdBehavior (Order 10)"]
    B2 --> B3["3. ValidationBehavior (Order 20)"]
    B3 --> B4["4. AuthorizationBehavior (Order 30)<br/>Checks Actor.TenantId == Request.TenantId<br/>+ IAclEvaluator"]
    B4 -->|Loads ALL tenant ACLs<br/>(no parent chain walk)| AclRepo["AclRepository"]
    B4 -->|Expands groups<br/>(no tenant filter)| UgRepo["UserGroupRepository"]
    B4 -->|Pure eval| PermEval["PermissionEvaluator<br/>(Core)"]
    B4 --> B5["5. UnitOfWorkBehavior (Order 40)<br/>CommitAsync / RequestCompensation"]
    B5 --> Handler["IRequestHandler<br/>(Missing entity TenantId checks: F-001, F-002)"]
    Handler -->|Tracks changes + Outbox| DbCtx["Scoped WorkflowManagerDbContext<br/>(No explicit transaction on FlushAsync: F-013)"]
    Handler -->|Separate Elsa tx| Elsa["ElsaWorkflowEngineAdapter<br/>(No TenantId in def lookup: F-011;<br/>Local /tmp lock: F-012)"]
    DbCtx --> Pg[("PostgreSQL")]
    Elsa --> Pg
```

### 3. Technology Stack and Dependencies

All package versions are centrally managed via `Directory.Packages.props` (`ManagePackageVersionsCentrally=true`, `CentralPackageTransitivePinningEnabled=true`) targeting `net10.0` (SDK `10.0.301` pinned in `global.json`). Because network access is prohibited (`no`), live NuGet vulnerability/deprecation/maintenance checks are **`Not assessed`**. Observed pins from `Directory.Packages.props` (exact versions, no floating ranges):

| Layer / Concern | Key Declared & Resolved Packages (CPM Exact Pins) | Notes / Coupling |
|---|---|---|
| Workflow Engine | `Elsa.Workflows.Core/Runtime/Management`, `Elsa.EntityFrameworkCore.PostgreSql` (`3.5.3`); `DistributedLock.Filesystem` (`1.0.3`) | Strong version lock to Elsa 3.5.3 (EF PostgreSQL persistence ends at 3.5.3; incompatible with Elsa 3.11). Local filesystem lock couples to single-node hosting (`[F-012]`). |
| Background Jobs | `Hangfire.AspNetCore`, `Hangfire.Core` (`1.8.25`); `Hangfire.PostgreSql` (`1.21.1`); `Hangfire.MemoryStorage` (`1.8.1.2`, unused in tests `[F-042]`) | Shared PostgreSQL job storage; `Hangfire.PostgreSql` ties scheduler schema to PostgreSQL. |
| Persistence | `Microsoft.EntityFrameworkCore`, `.Relational`, `.Design` (`10.0.16`); `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.4`) | Cleanly isolated in `Infrastructure`; `dotnet-ef` `10.0.16` pinned in `.config/dotnet-tools.json`. |
| API & Auth | `Microsoft.AspNetCore.Authentication.JwtBearer`, `.OpenIdConnect` (unused in API `[F-040]`), `.OpenApi` (unused in API `[F-040]`) (`10.0.16`); `System.IdentityModel.Tokens.Jwt` (`8.19.2`) | Unused packages increase API surface/footprint. |
| Observability | `Serilog.AspNetCore` (`10.0.0`), `Serilog.Sinks.PostgreSQL` (`2.3.0`); `OpenTelemetry.Extensions.Hosting`, `.Exporter.OpenTelemetryProtocol` (`1.22.0`), `.Instrumentation.AspNetCore/.Http/.Runtime` (`1.21.0`) | `Serilog.Sinks.PostgreSQL 2.3.0` is an older sink line (maintenance status `Not assessed` offline). |
| UI & Contracts | `MudBlazor` (`9.16.0`), `Microsoft.AspNetCore.SignalR.Client`, `Microsoft.Extensions.Http` (`10.0.16`), vendored Bootstrap (`wwwroot/lib/bootstrap`) | `Client.Contracts` carries zero internal dependencies; domain enums/keys are manually duplicated. |
| Tests & Transitive Pins | `xunit` (`2.9.3`), `bunit` (`1.40.0`), `NetArchTest.Rules` (`1.3.2`), `Microsoft.AspNetCore.Mvc.Testing` (`10.0.16`), `AngleSharp` (`1.5.0`), `Snappier` (`1.3.3`), `Microsoft.Bcl.Cryptography` (`10.0.16`), `Microsoft.Extensions.Validation` (`10.0.16`), `System.Text.Json` (`10.0.16`) | Explicit transitive pins present for documented historical GHSAs; live advisory check `Not assessed`. |

### 4. Code Quality and Structural Integrity

The codebase exhibits strong foundational discipline: `Core` is genuinely dependency-free, `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true` pass with zero warnings, EF entities are mapped cleanly from Core aggregates, and explicit `AuditDetails()` redaction prevents sensitive user notes/prompts from entering request audit records.

Structural defects observed:
- **Dead / broken architecture guardrails:** `NetArchTest` fluent assertions in `tests/WorkflowManager.ArchTests/ArchitectureTests.cs` omit `.GetResult()` (`[F-021]`).
- **Endpoint-to-Application contract coupling:** Several Minimal API endpoints bind or return internal `Application` request/response types directly rather than `Client.Contracts` DTOs (`[F-040]`).
- **Inconsistent patterns across siblings:** Assignee authorization exists in `ApproveTaskHandler` but not `RejectTaskHandler`/`DelegateApprovalHandler` (`[F-003]`); `.Local` change-tracker lookup exists in `WorkflowRepository` but not `ApprovalRepository`, `AclRepository`, or `UserGroupRepository` (`[F-039]`); missing entities throw `KeyNotFoundException` in 2 handlers and `InvalidOperationException` in 12 (`[F-039]`).
- **Dead code & unused registrations:** Stray 4-line reflection script `Program.cs` at repo root, empty `WorkflowJobEntryPoint.cs`, unused `PermissionRegistry` DI singleton, unused `OpenApi`/`OpenIdConnect` packages in `Service.Api.csproj`, unused `UnitTest1.cs` and `Hangfire.MemoryStorage`, and leftover Blazor template files (`[F-038]`, `[F-040]`, `[F-042]`).

### 5. Correctness and Reliability

Critical reliability gaps exist at transaction, concurrency, engine, and real-time boundaries:
- **Broken transaction & compensation semantics:** `UnitOfWork.FlushAsync` calls `SaveChangesAsync` without a transaction (permanently committing partial state before external AI/Elsa calls), and `RequestCompensation` is never cleared on commit (`[F-013]`).
- **Multi-node & concurrency hazards:** Elsa uses a node-local `/tmp/elsa-locks` filesystem lock (`[F-012]`) and an unlocked check-then-insert on first definition materialization (`[F-027]`). `OutboxDispatcher` uses a plain `SELECT` without `FOR UPDATE SKIP LOCKED`, lacks dead-lettering (head-of-line blocking), does not truncate `LastError` to 2048 chars, and swallows `OperationCanceledException` (`[F-014]`). `ApprovalExpiryJobHandler` cancels Elsa workflows inside a loop before a single batch commit (`[F-015]`). `ApprovalTaskEntity` has no concurrency token, and `.AsNoTracking()` reads bypass `WorkflowInstance` concurrency checks (`[F-025]`).
- **Domain & handler bugs:** `SyncUserIdentityHandler` silently drops `RoleIds` while returning `RoleCount` (`[F-016]`). `WorkflowInstance` and `ApprovalTask` omit several state/expiry/timestamp invariants (`[F-023]`). `AuditMappings.ToDomain` regenerates `EventId` on every read (`[F-026]`). `ScheduleJobRequest` validation contradicts its handler (`EnqueueAsync` unreachable), and `HangfireBackgroundJobScheduler.CancelAsync` fails for recurring job IDs (`[F-028]`).
- **External & client resilience:** `AiManagerClient` has no timeout, retries, auth, or `JsonException` guard (`[F-018]`). `WorkflowManagerClient.BuildExceptionAsync` leaks `NotSupportedException` on non-JSON error responses, and UI pages crash circuits on non-`ApiException` errors (`[F-035]`). `WorkflowHubConnection` loses subscriptions on reconnect, races on `Events`, and latches startup failures (`[F-019]`). `Admin.razor` flips `Explicit` ACLs to `Hierarchical` and deletes all unsaved entries at once (`[F-020]`).

### 6. Security and Data Integrity

**Secret-review scope and limitations:** All tracked source, configuration, CI, Docker, and test files were inspected for hardcoded secrets. The pre-existing ignored `.env` file was intentionally **not** read (Invariant 7). No production secrets were found in tracked files; local placeholder credentials/signing keys were observed in `.env.example`, `appsettings.Development.json`, `DesignTimeDbContextFactory.cs`, and test helpers (`[F-004]`, `[F-039]`, `[F-042]`). This review does not rule out secrets in Git history, `.env`, or external runtime environments.

High-impact security weaknesses observed:
- **Multi-tenant IDOR & privilege escalation (`[F-001]`, `[F-002]`):** `SaveAccessControlListHandler` loads any ACL by `request.Id` without verifying tenant or scope binding, enabling cross-tenant ACL overwrite and privilege escalation. Across 16+ Application handlers and 4 Infrastructure repositories (`UserGroupRepository.ListMembershipsAsync`, `GetEffectiveGroupMembershipsAsync`, `ApprovalRepository`, `WorkflowRepository`), fetched entities and list queries are not bound to the caller's `TenantId`.
- **Broken auth/authz enforcement:** `RejectTaskHandler` and `DelegateApprovalHandler` omit assignee checks (`[F-003]`). `PermissionEvaluator` disables tenant filtering when `TenantId` is empty, ignores `Explicit` inheritance in multi-level `domainChain`, and halts inheritance on foreign-tenant child ACLs (`[F-009]`). `AclRepository` skips intermediate parent scopes (`[F-009]`). `StartWorkflowRequest`, `RequestApprovalRequest`, and `RecordCheckpointRequest` pass mismatched `ResourceType`/`ResourceId` pairs to authorization (`[F-010]`). `GroupMembershipResolver.Expand` lacks tenant isolation (`[F-024]`).
- **Authentication & production bypasses:** `Service.Api` allows symmetric `Authentication:SigningKey` in `Production` with disabled issuer/audience validation and boots silently when auth is unconfigured (`[F-004]`). `UI.Web` activates `Authentication:DevelopmentToken` in `Production` ahead of user tokens (`[F-005]`), while real OIDC token forwarding and sign-in are non-functional (`[F-006]`).
- **Cross-tenant engine, dashboard & hub exposure:** `ElsaWorkflowEngineAdapter` omits `TenantId` in Elsa definition lookup and trusts payload `Identity` (`[F-011]`). `/hangfire` exposes all tenants' jobs to any tenant Administrator and mismatches OIDC `roles`/`scope` claims (`[F-008]`). `WorkflowHub` broadcasts all tenant events without ACL checks and lacks WebSocket `?access_token=` extraction (`[F-007]`).
- **Information leakage & redaction gaps:** `LogRedaction` fails on POCOs, `Dictionary<string, string>`, nested objects, and scalar properties (`[F-017]`, `[F-043]`). `ExceptionHandlingMiddleware` exposes raw `InvalidOperationException` messages as 409 (`[F-030]`). `X-Correlation-Id` is unvalidated (`[F-031]`).

### 7. Performance and Scalability

All performance findings are **statically identified risks** (no load/benchmark measurements were executed):
- **Per-request tenant-wide ACL scan (`[F-009]`):** `AclRepository.GetScopeChainAsync` loads *every* ACL and ACE row for the tenant into memory on every authorized API request.
- **Unbounded queries & in-memory pagination (`[F-029]`):** `ListWorkflowDefinitionsHandler` loads all definitions (including full JSON payloads) into memory before `.Skip(...).Take(...)` (with unchecked integer overflow risk); `ListWorkflowInstancesHandler`, `ListPendingApprovalsHandler` (also N+1 per group), `ListGroupsHandler`, `GetWorkflowHistoryHandler`, and mobile approval endpoints return unbounded result sets; `SyncUserIdentityHandler` runs N+1 `ListGroupsAsync` queries per group (`[F-016]`).
- **Missing composite indexes (`[F-029]`):** `outbox_messages` lacks `(TenantId, MessageType, OccurredAtUtc)` for `AiInvocationReader`, and `approval_tasks` lacks `(Status, ExpiresAtUtc)` for `ListExpiredAsync`.
- **Long-lived locks/connections (`[F-027]`, `[F-018]`):** `AdvanceWorkflowStepHandler` flushes DB changes before an unbounded-timeout (100s default) external HTTP call to AI Manager.

### 8. Test Suite Reliability

- **Baseline:** 5 of 7 test assemblies ran offline and passed (`126/126`: Core `53`, Application `46`, ArchTests `9`, Client.Contracts `13`, UI.Web `5`). The 2 PostgreSQL-dependent suites (`Infrastructure.Tests`, `Service.Api.Tests`) were `NOT RUN` to preserve local DB safety.
- **Confirmed test defects:**
  - `ArchitectureTests.cs` NetArchTest rules are silent no-ops (`[F-021]`).
  - `ApiFactory` registers a mutable Singleton `FakeAiManagerClient` without per-test reset, making `AiEvaluationStepTests` order-dependent (`[F-022]`).
  - `Service.Api.Tests` fails instead of skipping when PostgreSQL is unreachable; `EngineHost` disposes DI-scoped Elsa DbContexts prematurely and omits `EnsureReady()`; `HangfireIntegrationTests`/`JobScopeTests` mutate static `JobActivator.Current` without restoring it; `ApiFactory` truncates only `workflow_mgr.*` (leaving Elsa/Hangfire state); `CancelWorkflowTests`/`JobScopeTests` rely on wall-clock timers and `pg_sleep(2)`/`Task.Delay(250)`; `ApiSmokeTests` tenant-isolation test iterates over an empty table (`[F-036]`).
  - `PermissionEvaluatorTests.Parent_scope_is_ignored_when_the_child_does_not_inherit` asserts `False` on a leaf-Deny/parent-Allow case that passes even if inheritance is broken.
- **Major coverage gaps:** Zero cross-tenant IDOR tests across handlers/repositories; zero tests for `RejectTask`/`DelegateApproval` non-assignee denial, `SyncUserIdentityHandler` roles, `ApprovalExpiryJobHandler` integration, `WorkflowHub` WebSocket auth, `BearerTokenHandler`/`WorkflowHubConnection`, 16 of 21 `WorkflowManagerClient` methods, or end-to-end Serilog redaction.

### 9. Operations and Delivery

- **Containers & Compose (`[F-033]`):** Both Dockerfiles run as non-root `USER 1000` and strip `appsettings.Development.json` (good practice). However, `Service.Api/Dockerfile` sets `HEALTHCHECK CMD ["dotnet", "--info"]` (never probes `/health/ready`), base images use unpinned tags (`10.0`), `.dockerignore` does not exclude `.env`, and `docker-compose.yml` starts `ui` without waiting for `api` health while forwarding `AUTHENTICATION_SIGNING_KEY` and `AUTHENTICATION_DEVELOPMENT_TOKEN` into `Production` containers (`[F-004]`, `[F-005]`).
- **Startup & Migrations (`[F-032]`):** `Database:ApplyMigrations=true` executes EF and Elsa DDL migrations at startup without a distributed lock (multi-replica boot race), and recurring job registration swallows startup failures with no retry mechanism.
- **Reverse Proxy & Health (`[F-031]`, `[F-040]`, `[F-044]`):** Neither `Service.Api` nor `UI.Web` configures `UseForwardedHeaders()`, yet both call `UseHttpsRedirection()` in HTTP-only containers; `PostgresHealthCheck` opens a connection without executing `SELECT 1`.
- **Observability (`[F-034]`):** OpenTelemetry does not set `service.name` resource attributes, doubles `/v1/traces` or `/v1/metrics` paths if already present, omits async trace propagation across Hangfire/Elsa/Outbox, and `Service.Api` never flushes Serilog (`Log.CloseAndFlush()`) on shutdown.
- **CI/CD (`[F-041]`):** `.github/workflows/ci.yml` runs `restore`/`build`/`test` against `postgres:16-alpine`, but uses unpinned `@v4` actions, omits Docker build and schema init-script verification, and triggers `pull_request` only on `develop`.

### 10. Documentation and Specification Alignment

- **Material divergences (`[F-037]`, `[F-018]`, `[F-009]`):**
  - Spec §2.2/§3/§7 requires an authenticated AI Manager client; implementation is unauthenticated and hardcoded to `http://localhost:5100` in the API host (`[F-018]`).
  - Spec §4.3 specifies multi-level hierarchical ACL resolution (`Tenant -> WorkflowDefinition -> WorkflowInstance -> Step/ApprovalTask`); `AclRepository` only evaluates exact resource + Tenant (`[F-009]`).
  - Spec §3 specifies `StepExecution`, `CancelJob`, `UserGroupService` group/membership CRUD, and `/api/v1/workflows`; `StepExecution`, job cancellation API, and group/membership CRUD are absent, and workflow routes are `/api/v1/workflow-definitions` and `/api/v1/workflow-instances` (`[F-037]`).
  - `docs/mobile-integration.md` documents `GET /hubs/workflow/negotiate` and `POST /hubs/workflow`, whereas SignalR requires `POST /hubs/workflow/negotiate?negotiateVersion=1` and hub method `SubscribeAsync` (`[F-037]`).
  - `Core/Security/Group.cs:4-5` XML doc states parent membership implies child membership, contradicting `GroupMembershipResolver.Expand` (`[F-024]`).
  - `UnitOfWorkBehavior.cs:7-9` XML doc claims audit records share the unit-of-work transaction, contradicting `AuditBehavior`'s separate connection and outermost ordering (`[F-026]`).

---

## Confirmed Findings

### [F-001] Cross-tenant IDOR and privilege escalation in `SaveAccessControlListHandler`
- Category: Security and Data Integrity
- Severity: Critical
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Security/SaveAccessControlList.cs:107-134`, `src/WorkflowManager.Application/Behaviors/AuthorizationBehavior.cs:47-65`
- Observed fact: `AuthorizationBehavior` authorizes `Workflow.Acl.Manage` against `request.TenantId`, `request.Scope`, `request.ResourceType`, and `request.ResourceId`. When `request.Id` is supplied, `SaveAccessControlListHandler` fetches `aclRepository.GetAsync(id)` by GUID alone without verifying that the loaded ACL's `TenantId`, `Scope`, `ResourceType`, or `ResourceId` match the authorized request, then overwrites all entries via `acl.ReplaceEntries(...)` and persists it.
- Impact: Any caller holding `Workflow.Acl.Manage` on a single narrow resource in Tenant A can supply a Tenant-scope ACL GUID (from Tenant A or Tenant B) in `request.Id` with their own authorized target fields, overwriting root ACLs across tenants or escalating to tenant-wide administrative privileges.
- Root cause: Missing ownership and scope-binding validation between the authorized `SaveAccessControlListRequest` and the `AccessControlList` loaded by `request.Id`.
- How verified: Direct inspection of `SaveAccessControlList.cs` and `AuthorizationBehavior.cs`.
- Runtime validation: Static only

### [F-002] Systematic missing resource-level tenant isolation across Application handlers and Infrastructure repositories
- Category: Security and Data Integrity
- Severity: Critical
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Behaviors/AuthorizationBehavior.cs:47-65`; `src/WorkflowManager.Application/Workflows/StartWorkflow.cs:80-100`; `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs:110-173`; `src/WorkflowManager.Application/Workflows/CancelWorkflow.cs:70-89`; `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs:53-79`; `src/WorkflowManager.Application/Workflows/RecordCheckpoint.cs:84-103`; `src/WorkflowManager.Application/Workflows/GetWorkflowStatus.cs:59-75`; `src/WorkflowManager.Application/Workflows/GetWorkflowHistory.cs:58-73`; `src/WorkflowManager.Application/Workflows/GetWorkflowSnapshot.cs:74-87`; `src/WorkflowManager.Application/Workflows/Queries.cs:156-175`; `src/WorkflowManager.Application/Approvals/RequestApproval.cs:79-97`; `src/WorkflowManager.Application/Approvals/ApproveTask.cs:73-98`; `src/WorkflowManager.Application/Approvals/RejectTask.cs:66-99`; `src/WorkflowManager.Application/Approvals/DelegateApproval.cs:69-80`; `src/WorkflowManager.Application/Approvals/Queries.cs:64-72`; `src/WorkflowManager.Application/Security/Queries.cs:51-60`; `src/WorkflowManager.Application/Jobs/GetJobStatus.cs:45-47`; `src/WorkflowManager.Infrastructure/Persistence/WorkflowManagerDbContext.cs:10-49`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs:31-40,54-71`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs:19-43`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs:89-100`; `src/WorkflowManager.Core/Abstractions/IApprovalRepository.cs:12-18`; `src/WorkflowManager.Core/Abstractions/IWorkflowRepository.cs:21-31`
- Observed fact: `AuthorizationBehavior` verifies only `actorContext.TenantId == authorizable.TenantId`. None of the 16 listed handlers verify that the loaded aggregate (`WorkflowInstance`, `WorkflowDefinition`, `ApprovalTask`, `User`, or scheduled job) belongs to `request.TenantId`. At the persistence layer, `WorkflowManagerDbContext` defines no global tenant query filters; `UserGroupRepository.ListMembershipsAsync(tenantId)` ignores `tenantId` and returns all `GroupMembers` rows; `GetEffectiveGroupMembershipsAsync` loads all `Groups` across all tenants; `ApprovalRepository.ListPendingForUserAsync`/`ListPendingForGroupAsync` and `WorkflowRepository.ListInstancesByCorrelationAsync` omit tenant filtering/joins.
- Impact: An authenticated actor with tenant-level permissions in Tenant A can read, advance, checkpoint, resume, cancel, approve/reject/delegate, or start instances from Tenant B's resources by supplying Tenant B's IDs or colliding `UserId`/`GroupId`/`CorrelationId` values.
- Root cause: Tenant isolation is enforced only against caller-supplied `request.TenantId` in `AuthorizationBehavior` rather than at repository ports, SQL queries, and loaded aggregate ownership checks.
- How verified: Full inspection of all Application handlers, Core repository ports, and Infrastructure repository implementations.
- Runtime validation: Static only

### [F-003] Missing assignee authorization in `RejectTaskHandler` and `DelegateApprovalHandler`
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Approvals/ApproveTask.cs:76,101-134`, `src/WorkflowManager.Application/Approvals/RejectTask.cs:62-100`, `src/WorkflowManager.Application/Approvals/DelegateApproval.cs:65-81`
- Observed fact: `ApproveTaskHandler` enforces `EnsureMayDecide(task)` (requiring the actor to be `AssignedUserId` or an effective member of `AssignedGroupId`). Neither `RejectTaskHandler` nor `DelegateApprovalHandler` performs any assignee or group-membership check.
- Impact: Any user holding tenant-level `Workflow.Approval.Decide` can reject any pending approval task (failing and cancelling its parent workflow) or delegate any task to themselves and immediately approve it, bypassing `ApproveTaskHandler`'s assignee restriction.
- Root cause: Assignee verification logic was implemented privately in `ApproveTaskHandler` instead of a shared domain/application policy invoked by all three decision handlers.
- How verified: Full inspection of `ApproveTask.cs`, `RejectTask.cs`, and `DelegateApproval.cs`.
- Runtime validation: Static only

### [F-004] Symmetric JWT signing key fallback lacks environment guard, relaxes issuer/audience validation, and permits unconfigured startup
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:78-100`, `src/WorkflowManager.Service.Api/appsettings.json:7-12`, `docker-compose.yml:32,37-39`, `.env.example:13`
- Observed fact: Whenever `Authentication:SigningKey` is non-empty, `AddJwtBearer` configures symmetric HMAC validation regardless of environment (including `Production`), setting `ValidateIssuer` and `ValidateAudience` to `false` when `Authority`/`Audience` are empty. When both `Authority` and `SigningKey` are empty (the default in `appsettings.json:7-12`), the host starts without failing fast. `docker-compose.yml` defaults to `ASPNETCORE_ENVIRONMENT=Production` while forwarding `AUTHENTICATION_SIGNING_KEY` (local placeholder at `.env.example:13`).
- Impact: A production deployment retaining `AUTHENTICATION_SIGNING_KEY` accepts self-minted HMAC tokens with arbitrary `tenant_id`, `sub`, and `role` claims without issuer or audience checks; an unconfigured production host boots silently broken.
- Root cause: Missing environment restriction (`IsDevelopment()`) on symmetric key fallback and missing startup validation for required authentication configuration.
- How verified: Direct inspection of `ApiServiceCollectionExtensions.cs`, `appsettings.json`, `docker-compose.yml`, and `.env.example`.
- Runtime validation: Static only

### [F-005] `DevelopmentToken` in `UI.Web` is active in Production and overrides authenticated user tokens
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Services/BearerTokenHandler.cs:32-46`, `src/WorkflowManager.UI.Web/Components/LoginDisplay.razor:4-7,29`, `docker-compose.yml:60,68`
- Observed fact: `BearerTokenHandler.ReadToken()` unconditionally checks `configuration["Authentication:DevelopmentToken"]` first with no `IHostEnvironment.IsDevelopment()` guard, returning it before inspecting `HttpContext.User`. `LoginDisplay.razor` similarly displays the `DevelopmentToken` subject ahead of `AuthorizeView`. `docker-compose.yml` forwards `AUTHENTICATION_DEVELOPMENT_TOKEN` into the `Production` UI container.
- Impact: If `Authentication__DevelopmentToken` is present in any non-development deployment, all anonymous visitors and OIDC-authenticated users execute all API and SignalR actions as that static token's identity, bypassing OIDC authentication and per-user accountability.
- Root cause: Missing `IsDevelopment()` guard and inverted credential precedence.
- How verified: Direct inspection of `BearerTokenHandler.cs`, `LoginDisplay.razor`, and `docker-compose.yml`.
- Runtime validation: Static only

### [F-006] OIDC sign-in flow and token forwarding are non-functional in Blazor Interactive Server (`UI.Web`)
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Program.cs:27-50`, `src/WorkflowManager.UI.Web/Services/BearerTokenHandler.cs:10-46`, `src/WorkflowManager.UI.Web/Services/WorkflowHubConnection.cs:41-47`, `src/WorkflowManager.UI.Web/Components/LoginDisplay.razor:1-18`, `src/WorkflowManager.UI.Web/Components/Routes.razor:1-6`
- Observed fact: `Program.cs:42` sets `options.SaveTokens = true`, which stores `access_token` in `AuthenticationProperties` (retrieved via `HttpContext.GetTokenAsync("access_token")`), not as a `ClaimsPrincipal` claim; however, `BearerTokenHandler.ReadToken()` reads `User.FindFirst("access_token") ?? User.FindFirst("token")` via `IHttpContextAccessor` (which is unavailable/stale in Blazor Interactive Server circuits and cannot refresh expired tokens despite requesting `offline_access`). Furthermore, `DefaultChallengeScheme` is not set to `OpenIdConnect`, no Razor pages carry `[Authorize]`, `Routes.razor` uses `RouteView` instead of `AuthorizeRouteView`, and `LoginDisplay.razor` has no sign-in/sign-out endpoints or buttons.
- Impact: In a real OIDC deployment (without `DevelopmentToken`), users cannot initiate sign-in from the portal, and outgoing API/SignalR requests omit the `Authorization` header, resulting in 401 failures across the UI.
- Root cause: Wrong token-retrieval API for `SaveTokens=true`, unsupported `IHttpContextAccessor` usage in Interactive Server circuits, and incomplete OIDC challenge/UI wiring.
- How verified: Full inspection of `UI.Web/Program.cs`, `BearerTokenHandler.cs`, `WorkflowHubConnection.cs`, `LoginDisplay.razor`, and `Routes.razor`.
- Runtime validation: Static only

### [F-007] SignalR `WorkflowHub` broadcasts all tenant events without ACL enforcement and omits WebSocket query-string JWT extraction
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hubs/WorkflowHub.cs:20-76`, `src/WorkflowManager.Service.Api/Publishing/HubOutboxPublisher.cs:37-45`, `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:78-100`, `docs/mobile-integration.md:52-63`
- Observed fact: `WorkflowHub` applies only `[Authorize]` with no ACL permission check. `SubscribeAsync` joins `tenant:{tenantId}` and `user:{userId}`, and `HubOutboxPublisher` broadcasts all domain events (including `ApprovalRequestedEvent`, `ApprovalResolvedEvent`, `ExecutiveAlertRaisedEvent`) to `tenant:{TenantId}` (`user:{userId}` is never targeted). Additionally, `AddJwtBearer` configures no `JwtBearerEvents.OnMessageReceived` handler to extract `access_token` from the query string on `/hubs/workflow`, and the hub has no rate limiting.
- Impact: Any authenticated user in a tenant—even one explicitly denied workflow or approval read permissions via ACL—receives all real-time workflow and executive alert events for that tenant. Browser WebSocket/SSE SignalR clients authenticating via `?access_token=` fail authentication.
- Root cause: Tenant-wide SignalR group broadcast bypasses Application ACL evaluation; missing SignalR `OnMessageReceived` token extraction.
- How verified: Direct inspection of `WorkflowHub.cs`, `HubOutboxPublisher.cs`, `ApiServiceCollectionExtensions.cs`, and `docs/mobile-integration.md`.
- Runtime validation: Static only

### [F-008] Hangfire Dashboard exposes cross-tenant jobs to any tenant Administrator and mismatches OIDC role/scope claims
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hosting/ApiApplicationBuilderExtensions.cs:60-64`, `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:33-38,102-107,172-176`, `src/WorkflowManager.Infrastructure/Security/OidcIdentityMapper.cs:27`
- Observed fact: `/hangfire` requires `AdministratorPolicy`, satisfied by `role=Administrator` (or `Roles.Administrator` or exact claim `scope=workflow.admin`), with no tenant boundary or platform-operator distinction even though Hangfire storage is shared across all tenants. In addition, `HasAdministratorRole` checks claim `"role"` (singular) while `OidcIdentityMapper.RolesClaim` uses `"roles"` (plural), and `HasClaim("scope", "workflow.admin")` does not split space-delimited OAuth2 `scope` strings.
- Impact: In multi-tenant deployments, a tenant administrator can view, trigger, or delete background jobs belonging to other tenants; legitimate OIDC administrators carrying `"roles"` or multi-scope `"scope"` claims are denied access.
- Root cause: Conflating tenant-level admin with platform-operator privileges, and inconsistent claim-name and space-delimited scope parsing.
- How verified: Direct inspection of `ApiApplicationBuilderExtensions.cs`, `ApiServiceCollectionExtensions.cs`, and `OidcIdentityMapper.cs`.
- Runtime validation: Static only

### [F-009] ACL evaluation and scope-chain resolution defects (empty `TenantId` bypass, broken multi-level `domainChain` `Explicit` inheritance, foreign-tenant walk halt, skipped intermediate parent scopes, and unbounded tenant-wide ACL scan)
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Security/PermissionEvaluator.cs:19-23,134-159`, `src/WorkflowManager.Core/Security/PermissionRequest.cs:10`, `src/WorkflowManager.Core/Security/ResourceScope.cs:7-15`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs:54-88`, `docs/workflow_manager_service_technical_specification.md:131,167`
- Observed fact:
  1. `PermissionEvaluator.ApplyInheritance` skips foreign-tenant ACLs only when `!string.IsNullOrEmpty(tenantId)` (`:144-149`), so an empty `PermissionRequest.TenantId` (its default) disables tenant filtering.
  2. `ApplyInheritance` groups hierarchy levels solely by `scopeChain[index].Scope == scope` (`:139`). Because all domain ACLs share `ResourceScope.Domain`, a child domain ACL with `InheritanceMode.Explicit` does not stop evaluation of parent domain ACLs in `domainChain`.
  3. If a narrower scope batch contains only foreign-tenant ACLs, `inherits` remains `false` and `if (!inherits) break;` (`:155`) halts the walk before evaluating the caller's own parent scopes.
  4. `AclRepository.GetScopeChainAsync` loads *every* ACL and ACE row for the tenant into memory (`Where(acl => acl.TenantId == tenantId).ToListAsync()`) on every authorization check, ignores its `scope` parameter, and matches only the exact `(ResourceType, ResourceId)` plus the `Tenant` ACL without walking `ParentAclId` or intermediate scopes (`WorkflowDefinition` -> `WorkflowInstance` -> `Step`/`ApprovalTask`).
- Impact: Definition-level and instance-level explicit Deny/Allow rules are ignored for child resources; upper systems cannot break domain ACL inheritance; empty `TenantId` allows cross-tenant ACL matching; every authorized request performs an unbounded tenant-wide table scan.
- Root cause: Scope-enum-only grouping and unguarded empty `tenantId` in `PermissionEvaluator`, combined with an unindexed two-tier in-memory filter in `AclRepository`.
- How verified: Direct inspection of `PermissionEvaluator.cs`, `PermissionRequest.cs`, `ResourceScope.cs`, `AclRepository.cs`, and spec §4.3.
- Runtime validation: Static only

### [F-010] Resource-scoped ACL target mismatch in `StartWorkflowRequest`, `RequestApprovalRequest`, and `RecordCheckpointRequest`
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Workflows/StartWorkflow.cs:29-35`, `src/WorkflowManager.Application/Approvals/RequestApproval.cs:28-34`, `src/WorkflowManager.Application/Workflows/RecordCheckpoint.cs:32-38`
- Observed fact: `StartWorkflowRequest` sets `ResourceType = "WorkflowInstance"` with `ResourceId = DefinitionId` and `Scope = WorkflowDefinition`; `RequestApprovalRequest` sets `ResourceType = "ApprovalTask"` with `ResourceId = InstanceId` and `Scope = ApprovalTask`; `RecordCheckpointRequest` sets `ResourceType = "Checkpoint"` with `ResourceId = InstanceId` and `Scope = WorkflowInstance`.
- Impact: Resource-specific ACLs—including explicit Deny entries—attached to `WorkflowDefinition`/`<definitionId>` or `WorkflowInstance`/`<instanceId>` do not match `IAclRepository.GetScopeChainAsync`, causing bypassed resource-level Denies when a tenant-level Allow exists or unintended denials.
- Root cause: Conflating `IAuditableRequest.ResourceType` (the newly created artifact) with `IAuthorizableRequest`'s authorization target resource type.
- How verified: Full inspection of `StartWorkflow.cs`, `RequestApproval.cs`, and `RecordCheckpoint.cs`.
- Runtime validation: Static only

### [F-011] Cross-tenant Elsa workflow definition collision and untrusted payload identity overwrite
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs:187-225`, `src/WorkflowManager.Infrastructure/Engines/Elsa/EngineServiceCollectionExtensions.cs:45-64`, `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs:18`
- Observed fact: Platform definitions are unique per `(Key, TenantId, Version)` (`WorkflowConfigurations.cs:18`), permitting different tenants to share `Key` and `Version`. `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync` queries Elsa solely by `(definition.Key, VersionOptions.SpecificVersion(definition.Version))` without `TenantId`, and Elsa multi-tenancy is not configured. When materializing to Elsa (`:210-214`), `workflow.Identity` sets `DefinitionId = definition.Key`, `Id = workflow.Identity?.Id ?? definition.Key`, and `TenantId = workflow.Identity?.TenantId` (from untrusted caller JSON instead of `definition.TenantId`).
- Impact: If Tenant A and Tenant B publish definitions with the same `Key` and `Version`, Tenant B's workflow instances execute Tenant A's Elsa workflow definition (cross-tenant logic execution). Additionally, defaulting `Identity.Id` to `definition.Key` causes primary-key collisions when publishing v2 without a payload-specified `Identity.Id`.
- Root cause: Missing tenant scoping in Elsa definition lookup/identity construction and trusting caller-supplied `Identity.Id`/`TenantId`.
- How verified: Full inspection of `ElsaWorkflowEngineAdapter.cs`, `EngineServiceCollectionExtensions.cs`, and `WorkflowConfigurations.cs`.
- Runtime validation: Static only

### [F-012] Local filesystem distributed lock breaks multi-node Elsa deployments
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Engines/Elsa/EngineServiceCollectionExtensions.cs:34,54-55`, `src/WorkflowManager.Infrastructure/WorkflowManager.Infrastructure.csproj:14`
- Observed fact: Elsa's `DistributedLockProvider` is hardcoded to `FileDistributedSynchronizationProvider(new DirectoryInfo(Path.Combine(Path.GetTempPath(), "elsa-locks")))`, which locks only on the node-local `/tmp` filesystem.
- Impact: In any horizontally scaled / multi-replica deployment, replicas have zero cross-node mutual exclusion for Elsa workflow execution or startup activity registry population, risking duplicate activity execution, lost workflow state updates, or startup races.
- Root cause: Using `DistributedLock.Filesystem` instead of a shared distributed lock provider (e.g., PostgreSQL advisory locks against the existing PostgreSQL database).
- How verified: Direct inspection of `EngineServiceCollectionExtensions.cs` and `WorkflowManager.Infrastructure.csproj`.
- Runtime validation: Static only

### [F-013] `UnitOfWork.FlushAsync` autocommits without a database transaction, and `RequestCompensation` is not cleared on commit
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Repositories/UnitOfWork.cs:10-40`, `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs:118-160`, `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs:30-51`, `src/WorkflowManager.Application/Requests/RequestCompensation.cs:16-71`, `src/WorkflowManager.Application/ApplicationServiceCollectionExtensions.cs:27`, `src/WorkflowManager.Application/Workflows/StartWorkflow.cs:115-118`
- Observed fact: Both `UnitOfWork.CommitAsync` and `UnitOfWork.FlushAsync` simply call `context.SaveChangesAsync(...)` with no explicit `IDbContextTransaction`. `AdvanceWorkflowStepHandler` calls `FlushAsync` (`:119`) before invoking `aiManager.EvaluateAsync` and `engine.AdvanceAsync`. Separately, scoped `RequestCompensation` clears `_compensations` only inside `RunAsync()` (`:49`), never after `CommitAsync` succeeds in `UnitOfWorkBehavior` (`:33`), and executes compensations in FIFO rather than LIFO order (`:53`).
- Impact: `FlushAsync` permanently commits `CurrentStepKey` before downstream AI/Elsa calls; if those calls or the final `CommitAsync` fail, PostgreSQL retains the mutated step without outbox events, checkpoints, or AI invocation records. If a single DI scope dispatches a succeeding `StartWorkflowRequest` followed by any failing request, `UnitOfWorkBehavior` executes the stale compensation and cancels an already-committed Elsa workflow.
- Root cause: Missing explicit `IDbContextTransaction` lifecycle in `UnitOfWork` and missing `compensation.Clear()` on commit (plus FIFO iteration) in `UnitOfWorkBehavior`/`RequestCompensation`.
- How verified: Direct inspection of `UnitOfWork.cs`, `UnitOfWorkBehavior.cs`, `RequestCompensation.cs`, `AdvanceWorkflowStep.cs`, and `StartWorkflow.cs`.
- Runtime validation: Static only

### [F-014] Outbox dispatcher lacks concurrency row-locking, dead-lettering, `LastError` truncation, cancellation rethrow, and bounded `batchSize`
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxDispatcher.cs:16-58`, `src/WorkflowManager.Infrastructure/Jobs/OutboxDispatchJobHandler.cs:14-42`, `src/WorkflowManager.Infrastructure/Persistence/Configurations/AuditConfigurations.cs:26-40`
- Observed fact: `OutboxDispatcher.DispatchPendingAsync` reads `Pending` rows with a plain EF `SELECT` (no `FOR UPDATE SKIP LOCKED` or lease claim, and `OutboxMessageEntity` has no concurrency token), publishes all rows in a loop, and calls `SaveChangesAsync` once at line 55. Failed rows increment `Attempts` and remain `Pending` indefinitely with no max-attempts/dead-letter status. `LastError` is assigned raw `failure.Message` despite `HasMaxLength(2048)` (`AuditConfigurations.cs:37`). `catch (Exception)` swallows `OperationCanceledException`. `OutboxDispatchJobHandler.ReadBatchSize` accepts any positive `int` with no upper cap.
- Impact: Overlapping Hangfire workers or multi-node replicas deliver duplicate events; permanently failing messages at the head of `OccurredAtUtc` starve all newer outbox events indefinitely (head-of-line blocking); an error message >2048 characters causes `SaveChangesAsync` to fail and roll back already-published rows in the batch, causing infinite redelivery.
- Root cause: Missing concurrency-safe row claiming, retry-limit dead-lettering, `LastError` truncation, `OperationCanceledException` filter, and `batchSize` cap.
- How verified: Full inspection of `OutboxDispatcher.cs`, `OutboxDispatchJobHandler.cs`, and `AuditConfigurations.cs`.
- Runtime validation: Static only

### [F-015] Batch job handlers perform engine side-effects before a single batch commit and allow unbounded `batchSize`
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs:36-88`, `src/WorkflowManager.Application/Jobs/SlaCheckJobHandler.cs:34-73`
- Observed fact: `ApprovalExpiryJobHandler` iterates over up to `batchSize` expired tasks, invokes `engine.CancelAsync(...)` per item inside the loop (`:64`), and calls `unitOfWork.CommitAsync` once after the loop (`:75`). `SlaCheckJobHandler` likewise commits all processed workflows in a single transaction. Both `ReadBatchSize` helpers accept any positive `int` without an upper bound.
- Impact: A concurrency conflict or transient DB error on item N rolls back the entire PostgreSQL batch while items 1..N-1 have already been cancelled in Elsa (permanent engine/platform split-brain). Unbounded `batchSize` permits memory/DB exhaustion.
- Root cause: Lack of per-item transaction/error isolation and missing upper cap on `batchSize`.
- How verified: Full inspection of `ApprovalExpiryJobHandler.cs` and `SlaCheckJobHandler.cs`.
- Runtime validation: Static only

### [F-016] `SyncUserIdentityHandler` silently drops `RoleIds`, omits membership pruning, performs N+1 group queries, and bypasses auditing
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Security/SyncUserIdentity.cs:32,55-86`, `src/WorkflowManager.Application/Security/AclAuthorizationService.cs:39-42`
- Observed fact: `SyncUserIdentityHandler` never persists `request.RoleIds` to `IUserGroupRepository`, yet returns `RoleCount = request.RoleIds.Count` (`:85`). Inside `foreach (var groupId in request.GroupIds)` (`:69-78`), it calls `userGroupRepository.ListGroupsAsync(request.TenantId)` on every iteration (N+1), never removes stale group memberships no longer in `request.GroupIds`, and does not implement `IAuditableRequest`.
- Impact: `SubjectType.SystemRole` ACL entries never take effect for synced users despite responses claiming roles were saved; revoked IdP group memberships remain active permanently; syncing users with many groups triggers repeated full-table reads; identity mutations are unaudited.
- Root cause: Incomplete handler implementation (`RoleIds` persistence and membership reconciliation omitted; group list fetched inside loop).
- How verified: Full inspection of `SyncUserIdentity.cs` and `AclAuthorizationService.cs`.
- Runtime validation: Static only

### [F-017] Log redaction fails for POCOs, string dictionaries, nested objects, and scalar log properties
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs:11-54`, `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs:36`
- Observed fact: `LogRedaction.Transform` only inspects `IDictionary<string, object>` and `IReadOnlyDictionary<string, object>` (`:34-39`), returning all other types unchanged. `Redact` (`:41-51`) does not recurse into nested objects/dictionaries and matches only 11 exact case-insensitive keys (`:11-24`). Direct scalar log properties (e.g., `"{AccessToken}"`) and `Dictionary<string, string>` / `IReadOnlyDictionary<string, string?>` (used by job payloads and workflow contexts) are not redacted.
- Impact: Sensitive values passed in POCOs, records, string dictionaries, nested structures, scalar log parameters, or keys such as `client_secret`/`api_key`/`bearer` are written in plaintext to console logs and `workflow_mgr.logs`.
- Root cause: Narrow top-level dictionary type-switch instead of a recursive Serilog `IDestructuringPolicy` paired with a scalar property-masking `ILogEventEnricher`.
- How verified: Full inspection of `LogRedaction.cs`, `ObservabilitySetup.cs`, and `LogRedactionTests.cs`.
- Runtime validation: Static only

### [F-018] `AiManagerClient` is unauthenticated, hardcoded to `localhost:5100` in the API host, and lacks timeouts, resilience policies, and `JsonException` handling
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Integrations/AiManagerClient.cs:14-79`, `src/WorkflowManager.Infrastructure/InfrastructureServiceCollectionExtensions.cs:22-25,61-65`, `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:65`, `docs/workflow_manager_service_technical_specification.md:38,80,181`
- Observed fact: `ApiServiceCollectionExtensions.cs:65` calls `services.AddWorkflowManagerInfrastructure(connectionString)` without passing `aiManagerBaseUrl`, leaving `AiManagerClient` hardcoded to `http://localhost:5100`. `AddHttpClient<AiManagerClient>` configures no authentication handler/headers, no timeout (default 100s), and no retry/circuit-breaker policy. `EvaluateAsync` does not catch `JsonException`/`NotSupportedException` from `ReadFromJsonAsync`, and copies raw `failure.Message` into `FailureReason`.
- Impact: AI Manager integration cannot target a non-localhost service or authenticate in containerized/production deployments (violating spec §2.2/§7); slow downstream calls tie up threads for 100s; malformed/HTML 200 responses throw unhandled exceptions; internal network details leak into `FailureReason`.
- Root cause: Missing configuration binding, auth delegating handler, HTTP resilience/timeout configuration, and JSON exception handling.
- How verified: Full inspection of `AiManagerClient.cs`, `InfrastructureServiceCollectionExtensions.cs`, `ApiServiceCollectionExtensions.cs`, and technical spec.
- Runtime validation: Static only

### [F-019] `WorkflowHubConnection` in `UI.Web` loses subscriptions on reconnect, has a thread-safety race on `Events`, latches startup failures permanently, and never starts on subpages
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Services/WorkflowHubConnection.cs:19-99`, `src/WorkflowManager.UI.Web/Components/Pages/Home.razor:36,61,76-77`, `src/WorkflowManager.UI.Web/Components/Pages/Instances.razor:141-150`, `src/WorkflowManager.UI.Web/Components/Pages/Approvals.razor:73-84`
- Observed fact: `WithAutomaticReconnect()` is configured (`:48`) without a `Reconnected` handler to re-invoke `SubscribeAsync` (so the new `ConnectionId` joins zero groups). The `ReceiveMethod` callback mutates `List<WorkflowEvent> Events` (`:57-62`) on SignalR threads while `Home.razor` renders the same list on the Blazor UI thread. `_connection` is assigned at `:41` before `StartAsync` (`:79`), so a transient startup failure leaves `_connection != null` and permanently short-circuits subsequent `StartAsync` calls (`:33-36`). `WorkflowEventReader.Read(payload)` (`:55`) is unguarded against unknown/malformed events. Only `Home.razor` invokes `Hub.StartAsync()`; navigating directly to `/instances` or `/approvals` never starts the hub.
- Impact: Real-time updates silently stop after any reconnect or direct subpage load; concurrent events risk `InvalidOperationException` ("Collection was modified") crashing the circuit; one transient connection error disables live updates for the circuit lifetime.
- Root cause: Missing `Reconnected` re-subscription, unsynchronized shared `List<T>`, premature field assignment before `StartAsync` succeeds, and hub initialization scoped only to `Home.razor`.
- How verified: Full inspection of `WorkflowHubConnection.cs`, `Home.razor`, `Instances.razor`, and `Approvals.razor`.
- Runtime validation: Static only

### [F-020] `Admin.razor` ACL editor silently flips `Explicit` ACLs to `Hierarchical` on save and deletes all unsaved entries on single remove
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor:331-386`, `src/WorkflowManager.Client.Contracts/Security/AclDtos.cs:51,98`
- Observed fact: `Admin.razor:384` hardcodes `Inheritance = InheritanceMode.Hierarchical` when calling `SaveAccessControlListAsync`, ignoring `_list?.InheritFromParent` and providing no UI toggle. Separately, `Add()` (`:348-360`) creates new `AccessControlEntryDto` objects with default `Id = Guid.Empty`, and `Remove(entry)` (`:365-369`) runs `_entries.RemoveAll(candidate => candidate.Id == entry.Id)`.
- Impact: Saving any ACL with broken inheritance (`Explicit`) silently re-enables parent inheritance (potentially expanding effective access); clicking Remove on one unsaved entry deletes every unsaved entry added in that session.
- Root cause: Hardcoded `InheritanceMode.Hierarchical` and matching unsaved entries by `Guid.Empty` instead of object reference or temporary client ID.
- How verified: Full inspection of `Admin.razor` and `AclDtos.cs`.
- Runtime validation: Static only

### [F-021] `NetArchTest` type-level rules in `ArchitectureTests.cs` are silent no-ops and omit `Microsoft.AspNetCore`
- Category: Test Suite Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.ArchTests/ArchitectureTests.cs:21-29,36-49,57-68,76`
- Observed fact: All calls to `Types.InAssembly(...).Should().NotHaveDependencyOnAny(...)` and `.NotHaveDependencyOn(...)` discard the returned `ConditionList` without calling `.GetResult()` or asserting `.IsSuccessful`. Meanwhile, `AssertNoAssemblyReference` (`:49,68`) checks `"Elsa."`, `"Hangfire."`, `"Microsoft.EntityFrameworkCore"`, `"Npgsql."`, and `"Serilog."`, omitting `"Microsoft.AspNetCore"`.
- Impact: Every NetArchTest type-level rule always passes silently; `Core` or `Application` could add a dependency on `Microsoft.AspNetCore` without failing `WorkflowManager.ArchTests`.
- Root cause: Missing `.GetResult()` and `Assert.True(result.IsSuccessful, ...)` on NetArchTest fluent chains, and incomplete prefix list in `AssertNoAssemblyReference`.
- How verified: Direct inspection of `ArchitectureTests.cs` and execution of `WorkflowManager.ArchTests` (`9/9` passed).
- Runtime validation: Executed

### [F-022] Shared mutable Singleton `FakeAiManagerClient` causes test-order-dependent failures in `Service.Api.Tests`
- Category: Test Suite Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs:93`, `tests/WorkflowManager.Service.Api.Tests/AiEvaluationStepTests.cs:14,20-26,68,87-91,128-173`
- Observed fact: `ApiFactory` registers `FakeAiManagerClient` as a Singleton shared across all tests in `AiEvaluationStepTests` via `IClassFixture<ApiFactory>`. `A_step_whose_evaluation_failed_fails_the_workflow` mutates `AiManager().Answer` to `{ Succeeded = false }`, and neither `InitializeAsync` nor `DisposeAsync` resets `Answer` or clears `Requests`.
- Impact: Under xUnit's non-deterministic test execution order, `A_step_asks_the_ai_manager_for_an_evaluation` (which expects `Succeeded == true` and `Assert.Single(AiManager().Requests)`) and `The_invocations_of_the_ai_manager_are_read_through_the_api` fail whenever the failure test runs first.
- Root cause: Mutable Singleton test double shared across tests without per-test reset in `InitializeAsync`.
- How verified: Full inspection of `ApiFactory.cs`, `FakeAiManagerClient.cs`, and `AiEvaluationStepTests.cs`.
- Runtime validation: Static only

### [F-023] `WorkflowInstance` and `ApprovalTask` domain state-machine and invariant gaps
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Workflows/WorkflowInstance.cs:63-166,247-362`, `src/WorkflowManager.Core/Workflows/WorkflowStateMachine.cs:10,16,20`, `src/WorkflowManager.Core/Abstractions/EngineOutcome.cs:12,27`, `src/WorkflowManager.Core/Workflows/ApprovalTask.cs:92-156`, `src/WorkflowManager.Core/Workflows/DomainEvents.cs:13-15,43-52`, `src/WorkflowManager.Core/Workflows/WorkflowDefinition.cs:39-68`
- Observed fact: (a) `WorkflowInstance.Start()` and `Resume()` both check only `TransitionTo(WorkflowStatus.Running)`, allowing `Resume()` on `Draft` and `Start()` on `Suspended`/`WaitingForApproval` with wrong domain events. (b) `AdvanceTo` and `RecordCheckpoint` guard only with `EnsureNotTerminal()`, permitting mutations in `Draft`, `WaitingForApproval`, or `Suspended`. (c) `ApplyEngineOutcome` passes `outcome.Reason ?? "..."` to `Fail()`, which throws `ArgumentException` if `outcome.Reason` is empty/whitespace. (d) `WorkflowInstance.Cancel` leaves `CompletedAtUtc` null; `Create` does not check `definition.IsActive`; `RequestApproval` does not check `approvalTask.Status == ApprovalStatus.Pending`; `WorkflowDefinition.Create` permits `serviceLevel <= TimeSpan.Zero`. (e) `ApprovalTask` raises `ApprovalDecidedEvent` with empty `TenantId` and `CorrelationId`, `Delegate` ignores expiry, and `Expire` permits expiring tasks before `ExpiresAtUtc` or without a deadline.
- Impact: Out-of-order lifecycle mutations, unexpected `ArgumentException` rollbacks on whitespace engine reasons, missing metadata on approval outbox events, and delegation of already-expired tasks.
- Root cause: Incomplete operation-specific state guards, deadline checks, and metadata propagation in Core aggregates.
- How verified: Full inspection of `WorkflowInstance.cs`, `WorkflowStateMachine.cs`, `EngineOutcome.cs`, `ApprovalTask.cs`, `DomainEvents.cs`, and `WorkflowDefinition.cs`.
- Runtime validation: Static only

### [F-024] `GroupMembershipResolver.Expand` lacks tenant isolation and `Group` XML doc contradicts implementation
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Security/GroupMembershipResolver.cs:13-49`, `src/WorkflowManager.Core/Security/Group.cs:4-5,13-20`
- Observed fact: `GroupMembershipResolver.Expand` accepts no `tenantId`, indexes parent links solely by `group.GroupId` (`parents.TryAdd`), and never validates `group.TenantId` when traversing `ParentGroupId`. Additionally, `Group.cs:4-5` states "membership of a parent group implies membership of its children", which is the inverse of `Expand` (child -> ancestor).
- Impact: When multi-tenant groups are supplied (currently true via `[F-002]`), duplicate `GroupId`s across tenants are silently dropped and memberships can expand across tenant boundaries.
- Root cause: Missing `tenantId` parameter/filter in `Expand` and inverted XML documentation in `Group.cs`.
- How verified: Full inspection of `GroupMembershipResolver.cs` and `Group.cs`.
- Runtime validation: Static only

### [F-025] Missing concurrency token on `ApprovalTaskEntity` and `.AsNoTracking()` concurrency bypass in `WorkflowRepository`
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs:41,68-88`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs:64-79`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs:102-150`
- Observed fact: `ApprovalTaskEntity` has no `RowVersion` concurrency token. In `WorkflowRepository.SaveInstanceAsync`, optimistic concurrency relies on the entity remaining tracked from `GetInstanceAsync`; when instances are loaded via `.AsNoTracking()` (such as `ListOverdueAsync`), `SaveInstanceAsync` re-queries the latest DB row and overwrites it with the stale domain object.
- Impact: Concurrent approve/reject/delegate requests on the same `ApprovalTask` can silently overwrite each other; SLA overdue checks can clobber concurrent workflow state transitions.
- Root cause: Missing `RowVersion` on `ApprovalTaskEntity` and not carrying the loaded `RowVersion` on the `WorkflowInstance` domain object.
- How verified: Full inspection of `WorkflowConfigurations.cs`, `ApprovalRepository.cs`, and `WorkflowRepository.cs`.
- Runtime validation: Static only

### [F-026] `AuditMappings.ToDomain` discards persisted `EventId`, and `AuditBehavior` masks `AuthorizationDeniedException` on audit write failure
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Mappings/AuditMappings.cs:26-36`, `src/WorkflowManager.Core/Auditing/AuditEvent.cs:9,33-63`, `src/WorkflowManager.Application/Behaviors/AuditBehavior.cs:17,31-58`, `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs:7-9,23`
- Observed fact: `AuditMappings.ToDomain` calls `AuditEvent.Create(...)`, which generates a new `Guid.NewGuid()` for `EventId` on every read instead of restoring the stored `EventId`. In `AuditBehavior`, `catch (AuthorizationDeniedException)` (`:35-40`) awaits `WriteAsync` without a `try/catch` (unlike the generic `catch (Exception)` block at `:45-55`). Furthermore, `AuditBehavior` (Order 5) runs outside `UnitOfWorkBehavior` (Order 40), contradicting `UnitOfWorkBehavior.cs:7-9`'s XML comment.
- Impact: Audit records have unstable IDs across reads (breaking client deduplication); a transient audit-DB failure during an authorization denial turns a 403 into a 500.
- Root cause: Missing `AuditEvent.Restore(...)` factory and missing fault-isolation around denial audit writes.
- How verified: Full inspection of `AuditMappings.cs`, `AuditEvent.cs`, `AuditBehavior.cs`, and `UnitOfWorkBehavior.cs`.
- Runtime validation: Static only

### [F-027] Long-lived DB lock across external AI call, missing pre-engine flush/compensation on resume, and Elsa definition materialization race
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs:118-174`, `src/WorkflowManager.Application/Approvals/ApproveTask.cs:86-97`, `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs:69-78`, `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs:191-224`
- Observed fact: `AdvanceWorkflowStepHandler` flushes DB state (`:119`) before invoking external `aiManager.EvaluateAsync` (`:125`) and `engine.AdvanceAsync` (`:170`). `ApproveTaskHandler` and `ResumeWorkflowHandler` call `engine.ResumeAsync` without a pre-engine flush or post-commit failure compensation. `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync` performs an unlocked check-then-insert (`FindWorkflowDefinitionAsync` -> `definitionStore.AddAsync`).
- Impact: Slow AI calls hold DB connections/locks open; concurrent `ApproveTask`/`ResumeWorkflow` calls can both drive Elsa before DB concurrency fails; concurrent first-time `StartAsync` calls for a new definition risk duplicate-key errors or duplicate Elsa definition rows.
- Root cause: External RPCs interleaved with DB writes, missing compensation/concurrency gating around engine resume, and unguarded definition materialization.
- How verified: Full inspection of `AdvanceWorkflowStep.cs`, `ApproveTask.cs`, `ResumeWorkflow.cs`, and `ElsaWorkflowEngineAdapter.cs`.
- Runtime validation: Static only

### [F-028] Hangfire scheduler defects (`ScheduleJobRequest` dead `EnqueueAsync` & whitespace cron bug, recurring job `CancelAsync` failure, missing `CancellationToken` propagation)
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Jobs/ScheduleJob.cs:47-83`, `src/WorkflowManager.Infrastructure/Engines/Hangfire/WorkflowJob.cs:15-18`, `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs:24-25,70-71,97-116,157-158`
- Observed fact: (a) `ScheduleJobRequest.Validate()` rejects `Delay is null && string.IsNullOrWhiteSpace(CronExpression)` (`:54`), making `EnqueueAsync` (`:82`) unreachable; whitespace `CronExpression` with a valid `Delay` passes validation but hits `request.CronExpression is not null` (`:70`) and fails at runtime; negative `Delay` is not rejected. (b) `HangfireBackgroundJobScheduler.CancelAsync` unconditionally calls `jobClient.Delete(jobId)` (`:101`) without branching to `recurringJobManager.RemoveIfExists(jobId)` for non-numeric recurring IDs. (c) `WorkflowJob.Execute` omits Hangfire's injected `CancellationToken` and passes `CancellationToken.None`.
- Impact: Immediate one-off jobs cannot be scheduled through the API; recurring jobs cannot be cancelled via `CancelAsync`; running jobs are not notified during graceful host shutdown.
- Root cause: Mismatched validation/dispatch logic in `ScheduleJob`, missing recurring-ID branch in `CancelAsync`, and omitted `CancellationToken` parameter on `WorkflowJob.Execute`.
- How verified: Full inspection of `ScheduleJob.cs`, `WorkflowJob.cs`, and `HangfireBackgroundJobScheduler.cs`.
- Runtime validation: Static only

### [F-029] Unbounded list queries, in-memory pagination with integer overflow risk, missing composite DB indexes, and unvalidated pagination/query defaults
- Category: Performance and Scalability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Workflows/Queries.cs:73-100,152-176`, `src/WorkflowManager.Application/Approvals/Queries.cs:58-94`, `src/WorkflowManager.Application/Security/Queries.cs:98-110`, `src/WorkflowManager.Application/Workflows/GetWorkflowHistory.cs:54-74`, `src/WorkflowManager.Infrastructure/Persistence/Configurations/AuditConfigurations.cs:26-40`, `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs:68-88`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/AuditReader.cs:18-35`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/AiInvocationReader.cs:21-49`, `src/WorkflowManager.Service.Api/Endpoints/ApprovalEndpoints.cs:102-136`, `src/WorkflowManager.Service.Api/Endpoints/MobileEndpoints.cs:25-54`, `src/WorkflowManager.Service.Api/Endpoints/UserGroupEndpoints.cs:75-93`, `src/WorkflowManager.Service.Api/Endpoints/WorkflowInstanceEndpoints.cs:186-223`, `src/WorkflowManager.Service.Api/Endpoints/AclEndpoints.cs:57-64`, `src/WorkflowManager.Service.Api/Endpoints/AuditEndpoints.cs:31-32`
- Observed fact: `ListWorkflowDefinitionsHandler` loads all tenant definitions (with full JSON payloads) into memory before `.Skip((PageNumber - 1) * PageSize).Take(PageSize)` (unchecked `int` multiplication overflows for large `PageNumber`). `ListPendingApprovalsHandler` (plus N+1 per group), `ListGroupsHandler`, `ListWorkflowInstancesHandler`, `GetWorkflowHistoryHandler`, and mobile approval endpoints are unpaginated. `AuditReader`/`AiInvocationReader` do not validate `pageNumber < 1` or `pageSize <= 0`, and API endpoints do not cap `pageSize`. `outbox_messages` lacks a composite index on `(TenantId, MessageType, OccurredAtUtc)` and `approval_tasks` lacks `(Status, ExpiresAtUtc)`. `AclEndpoints.cs:60` (`ResourceScope scope`) and `WorkflowInstanceEndpoints.cs:187` (`string correlationId`) lack default values.
- Impact: Memory/DB pressure and full table scans as data grows; negative `OFFSET` errors or silent `Skip(0)` wraparound; empty-body 400 responses instead of `ApiError` when required query params are omitted.
- Root cause: Missing DB-side pagination/bounds, missing composite indexes, and unguarded Minimal API query bindings.
- How verified: Full inspection of Application query handlers, Infrastructure readers/configurations, and API endpoints.
- Runtime validation: Static only

### [F-030] `ExceptionHandlingMiddleware` leaks internal `InvalidOperationException` messages as 409 and lacks `Response.HasStarted` guard
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Middleware/ExceptionHandlingMiddleware.cs:23-42,78-103`
- Observed fact: `Map()` maps any `InvalidOperationException` to `409 Conflict` with raw `invalid.Message` (and `KeyNotFoundException`/`UnauthorizedAccessException` with raw `.Message`). `InvokeAsync` writes status code and JSON body without checking `context.Response.HasStarted`.
- Impact: Unexpected EF Core, Npgsql, LINQ, or DI `InvalidOperationException`s return 409 and leak internal diagnostics; exceptions raised after response streaming starts throw a secondary `InvalidOperationException`.
- Root cause: Mapping generic BCL exceptions directly to client-facing error payloads and omitting a `Response.HasStarted` guard.
- How verified: Full inspection of `ExceptionHandlingMiddleware.cs`.
- Runtime validation: Static only

### [F-031] Unvalidated `X-Correlation-Id` header and missing `UseForwardedHeaders()` in API host
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Middleware/ActorContextMiddleware.cs:21-24`, `src/WorkflowManager.Service.Api/Hosting/ApiApplicationBuilderExtensions.cs:27-31,45`, `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:124-140`, `docker-compose.yml:32-33`
- Observed fact: `ActorContextMiddleware` accepts any `X-Correlation-Id` header with no length or character validation, and an empty string bypasses `?? context.TraceIdentifier`. `ApiApplicationBuilderExtensions` calls `UseHsts()`/`UseHttpsRedirection()` in non-Development (including HTTP-only `docker-compose.yml` `Production` on `http://+:8080`) without `UseForwardedHeaders()`, and the rate limiter falls back to `RemoteIpAddress` for tenantless callers.
- Impact: Oversized `X-Correlation-Id` values can trigger DB column-length failures or log-forging; empty headers drop correlation tracking; behind a reverse proxy, tenantless callers share one proxy-IP rate-limit bucket and HTTPS redirection misfires.
- Root cause: Missing header validation/sanitization and missing `ForwardedHeadersMiddleware`.
- How verified: Full inspection of `ActorContextMiddleware.cs`, `ApiApplicationBuilderExtensions.cs`, `ApiServiceCollectionExtensions.cs`, and `docker-compose.yml`.
- Runtime validation: Static only

### [F-032] Automatic startup migrations lack distributed locking and recurring job registration fails silently without retry
- Category: Operations and Delivery
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Program.cs:12-18,31-68`, `src/WorkflowManager.Infrastructure/Persistence/DatabaseMigrator.cs:18-72`, `docker-compose.yml:45`
- Observed fact: When `Database:ApplyMigrations=true` (enabled in `docker-compose.yml:45`), `Program.cs` runs EF Core and Elsa migrations at startup with no PostgreSQL advisory lock. Recurring job registration (`Program.cs:31-68`) catches non-cancellation exceptions, logs a warning, and continues with no retry loop or background `IHostedService`.
- Impact: Multi-replica rollouts can race on concurrent DDL migrations and fail boot; transient DB/Hangfire unavailability during boot permanently disables `outbox.dispatch`, `sla.check`, and `approval.expiry` until restart.
- Root cause: Uncoordinated startup migrations and one-shot best-effort job registration in `Program.cs`.
- How verified: Full inspection of `Service.Api/Program.cs`, `DatabaseMigrator.cs`, and `docker-compose.yml`.
- Runtime validation: Static only

### [F-033] Container hardening and healthcheck defects in Dockerfiles, `.dockerignore`, and `docker-compose.yml`
- Category: Operations and Delivery
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Dockerfile:2,16,36-37`, `src/WorkflowManager.UI.Web/Dockerfile:1,13`, `.dockerignore:1-10`, `docker-compose.yml:46,71-73`
- Observed fact: `Service.Api/Dockerfile:36-37` configures `HEALTHCHECK ... CMD ["dotnet", "--info"]`, which never probes `/health` or `/health/ready`. Both Dockerfiles use unpinned `10.0` tags. `.dockerignore` does not exclude `.env`. `docker-compose.yml:71-72` starts `ui` with `depends_on: [api]` (no `condition: service_healthy`) and sets unused `WorkflowManager__BaseAddress` on `api` (`:46`).
- Impact: Container orchestrators report a dead or unready API as healthy; `.env` secrets are uploaded into the Docker build context; `ui` starts before `api` is ready.
- Root cause: Placeholder `dotnet --info` healthcheck and incomplete `.dockerignore`/Compose configuration.
- How verified: Direct inspection of both Dockerfiles, `.dockerignore`, and `docker-compose.yml`.
- Runtime validation: Static only

### [F-034] OpenTelemetry missing `service.name` resource, path doubling on `HttpProtobuf`, missing Serilog flush, and absent async trace propagation
- Category: Operations and Delivery
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs:49-94`, `src/WorkflowManager.Service.Api/Program.cs:1-72`, `docs/workflow_manager_service_technical_specification.md:198`
- Observed fact: `ObservabilitySetup` never calls `ConfigureResource(r => r.AddService(serviceName))`, mutates global `Log.Logger` without `Log.CloseAndFlush()` on shutdown, unconditionally appends `/v1/traces` and `/v1/metrics` for `HttpProtobuf` (doubling the path if `OtlpEndpoint` already contains it), and instruments no trace/correlation propagation across Hangfire, Elsa, or outbox boundaries.
- Impact: Exported traces/metrics report `unknown_service`; buffered PostgreSQL log entries can be lost on shutdown; distributed traces break at async boundaries.
- Root cause: Incomplete OTel resource/exporter setup and missing Serilog host lifecycle integration.
- How verified: Full inspection of `ObservabilitySetup.cs`, `Service.Api/Program.cs`, and spec §9.
- Runtime validation: Static only

### [F-035] `WorkflowManagerClient.BuildExceptionAsync` leaks `NotSupportedException` on non-JSON errors, and UI pages crash Blazor circuits on non-`ApiException` failures
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Client.Contracts/WorkflowManagerClient.cs:294-331`, `src/WorkflowManager.UI.Web/Components/Pages/Definitions.razor:28,86-106`, `src/WorkflowManager.UI.Web/Components/Pages/Instances.razor:43-46,85-88,161-240`, `src/WorkflowManager.UI.Web/Components/Pages/Approvals.razor:95-144`, `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor:273-398`
- Observed fact: `BuildExceptionAsync` catches only `JsonException` (`:323`), so non-JSON error responses (e.g., `text/html` 502/503 from a gateway) throw uncaught `NotSupportedException`. UI page handlers catch only `ApiException`, leaving `HttpRequestException`, `TaskCanceledException`, and `FormatException` (`Instances.razor:225` `Guid.Parse`) unhandled. `Instances.razor` also renders `_message` twice (`:43-46`, `:85-88`), and `Admin.razor:336-342` swallows `ApiException` on ACL chain load so 403/500 looks like "no list exists".
- Impact: Transient API outages, timeouts, or gateway HTML errors terminate the user's Blazor Server circuit; ACL load errors are silently hidden.
- Root cause: Narrow `catch` clauses in `WorkflowManagerClient` and Blazor pages.
- How verified: Full inspection of `WorkflowManagerClient.cs` and all Razor pages.
- Runtime validation: Static only

### [F-036] Integration and API test suite reliability defects (unconditional Postgres failures, `EngineHost` premature DbContext disposal, global static mutations, partial DB resets, real-clock sleeps, ineffective tenant test)
- Category: Test Suite Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs:64-68,145-159`, `tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:29-51`, `tests/WorkflowManager.Infrastructure.Tests/EngineHost.cs:38-53,105-133`, `tests/WorkflowManager.Infrastructure.Tests/HangfireIntegrationTests.cs:43,72-106`, `tests/WorkflowManager.Infrastructure.Tests/JobScopeTests.cs:106,169,228,282`, `tests/WorkflowManager.Service.Api.Tests/CancelWorkflowTests.cs:62-90`, `tests/WorkflowManager.Service.Api.Tests/ApiSmokeTests.cs:96-112,151-171`, `tests/WorkflowManager.Service.Api.Tests/ApiTestData.cs:61-81`, `tests/WorkflowManager.Core.Tests/PermissionEvaluatorTests.cs:134-149`
- Observed fact: (a) `Service.Api.Tests` uses `[Fact]` and fails instead of skipping when Postgres is absent. (b) `EngineHost` disposes DI-scoped Elsa DbContexts via `await using` while `_scope` stays active, and never calls `TestDatabase.EnsureReady()`. (c) `HangfireIntegrationTests`/`JobScopeTests` overwrite static `JobActivator.Current` without restoring it. (d) `ApiFactory.ResetPlatformTables()` truncates only `workflow_mgr.*`, leaving Elsa/Hangfire rows across tests. (e) `CancelWorkflowTests` waits up to 30s on wall-clock Hangfire schedules and `JobScopeTests` uses `pg_sleep(2)`/`Task.Delay(250)`. (f) `ApiSmokeTests.The_tenant_of_the_token_wins_over_the_one_in_the_request` loops over an empty table (false assurance), and `PermissionEvaluatorTests.Parent_scope_is_ignored_when_the_child_does_not_inherit` asserts `False` on a leaf-Deny case that passes even without stopping inheritance.
- Impact: Fragile, slow, order-sensitive integration runs and false-positive security tests.
- Root cause: Incomplete test isolation, wall-clock dependencies, and weak test fixtures/assertions.
- How verified: Full inspection of all files in `Infrastructure.Tests`, `Service.Api.Tests`, and `Core.Tests`.
- Runtime validation: Static only

### [F-037] Documentation and specification divergence (missing `StepExecution`, job cancellation API, user/group CRUD, stale route names, incorrect SignalR verbs)
- Category: Documentation and Specification Alignment
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `docs/workflow_manager_service_technical_specification.md:48,60,63,66,84-85,138`, `docs/workflow_manager_service_execution_plan.md:138`, `docs/mobile-integration.md:57-60` vs `src/WorkflowManager.Service.Api/Endpoints/JobEndpoints.cs:14-57`, `src/WorkflowManager.Service.Api/Endpoints/UserGroupEndpoints.cs:17-94`, `src/WorkflowManager.Service.Api/Hubs/WorkflowHub.cs:38`, `src/WorkflowManager.Core/Workflows/`
- Observed fact: Spec §3 specifies `StepExecution`, `CancelJob`, `UserGroupService` group/membership CRUD, and `/api/v1/workflows`, whereas `StepExecution`, job cancellation endpoints, and group/membership CRUD are not implemented, and routes are `/api/v1/workflow-definitions` and `/api/v1/workflow-instances`. `docs/mobile-integration.md:58-59` documents `GET /hubs/workflow/negotiate` and `POST /hubs/workflow`, whereas SignalR requires `POST /hubs/workflow/negotiate?negotiateVersion=1` and hub method `SubscribeAsync`.
- Impact: Consumers following spec §3 or `docs/mobile-integration.md` hit 404/405 errors or discover missing management capabilities.
- Root cause: Unimplemented spec items and documentation drift from implemented HTTP/SignalR contracts.
- How verified: Full inspection of all 4 files in `docs/` cross-checked against API endpoints and Core entities.
- Runtime validation: Static only

### [F-038] `SaveAccessControlListHandler` ignores `Inheritance`/`ParentAclId` updates; `PermissionRegistry` is unused; minor null-validation gaps in Core Security
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Security/SaveAccessControlList.cs:105-134`, `src/WorkflowManager.Application/Security/PermissionRegistry.cs:9-40`, `src/WorkflowManager.Application/ApplicationServiceCollectionExtensions.cs:47`, `src/WorkflowManager.Core/Security/PermissionEvaluator.cs:33-37,61-62`, `src/WorkflowManager.Core/Security/AccessControlList.cs:73-79`
- Observed fact: Updating an existing ACL only calls `ReplaceEntries(...)`, ignoring `request.Inheritance` and `request.ParentAclId`. `PermissionRegistry` is registered as Singleton but never injected anywhere, so unknown permission keys can be persisted in ACLs. `PermissionEvaluator.Evaluate` does not validate `request.PermissionKey` (causing NRE at `:62` if null), and `AccessControlList.ReplaceEntries` does not reject null items or self-passing.
- Impact: Callers cannot update inheritance mode on existing ACLs; mistyped permission keys are silently saved; null inputs trigger NRE instead of `ArgumentNullException`.
- Root cause: Missing update methods on `AccessControlList`, unused registry, and incomplete boundary validation.
- How verified: Full inspection of the cited files.
- Runtime validation: Static only

### [F-039] Repository and Application consistency hygiene (`UnitOfWorkBehavior` on reads, duplicate v1 definitions, inconsistent not-found exceptions, missing `.Local` lookups, non-tenant-scoped `UserEntity` PK, `DateTimeOffset.UtcNow` in `OutboxDispatcher`)
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs:33`, `src/WorkflowManager.Application/Workflows/CreateWorkflowDefinition.cs:107-118`, `src/WorkflowManager.Application/Security/Queries.cs:52`, `src/WorkflowManager.Application/Workflows/GetWorkflowSnapshot.cs:75`, `src/WorkflowManager.Application/Workflows/GetWorkflowStatus.cs:60`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs:64-78`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs:90-124`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs:73-118`, `src/WorkflowManager.Infrastructure/Persistence/Configurations/IdentityConfigurations.cs:12,29`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxDispatcher.cs:45`, `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxWriter.cs:1`, `src/WorkflowManager.Infrastructure/Persistence/DesignTimeDbContextFactory.cs:11-12`
- Observed fact: `UnitOfWorkBehavior` calls `CommitAsync` on read queries; `CreateWorkflowDefinitionHandler` does not check for existing key before creating v1; missing entities throw `KeyNotFoundException` in 2 handlers and `InvalidOperationException` in 12; `ApprovalRepository`/`AclRepository`/`UserGroupRepository` `Save*Async` omit `.Local` change-tracker lookups; `UserEntity` uses `UserId` as a global PK without `TenantId`; `OutboxDispatcher` calls `DateTimeOffset.UtcNow` instead of `IClock`; `OutboxWriter` has an unused `using System.Text.Json;`; `DesignTimeDbContextFactory` contains a hardcoded local fallback connection string.
- Impact: Minor consistency, testability, and multi-tenant user-sync collision issues.
- Root cause: Incremental implementation without shared conventions/markers.
- How verified: Full inspection of all cited files.
- Runtime validation: Static only

### [F-040] API, Infrastructure, and UI dead code, unused packages, and minor contract hygiene
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `Program.cs:1-4`, `src/WorkflowManager.Service.Api/WorkflowManager.Service.Api.csproj:12-13`, `src/WorkflowManager.Service.Api/Endpoints/ApprovalEndpoints.cs:24,46,65,84`, `src/WorkflowManager.Service.Api/Endpoints/JobEndpoints.cs:22`, `src/WorkflowManager.Service.Api/Endpoints/WorkflowDefinitionEndpoints.cs:41,62,102-113`, `src/WorkflowManager.Service.Api/Endpoints/UserGroupEndpoints.cs:38-40`, `src/WorkflowManager.Service.Api/Health/PostgresHealthCheck.cs:25-28`, `src/WorkflowManager.Infrastructure/Engines/Hangfire/WorkflowJobEntryPoint.cs:1-2`, `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs:84,163-191`, `src/WorkflowManager.Infrastructure/Engines/Hangfire/SchedulerServiceCollectionExtensions.cs:21-22`, `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs:86-94`, `src/WorkflowManager.UI.Web/Components/Pages/Home.razor:120-127`, `src/WorkflowManager.UI.Web/Components/Layout/NavMenu.razor:1-8`, `src/WorkflowManager.UI.Web/Program.cs:71,77`, `src/WorkflowManager.Client.Contracts/Events/WorkflowEventReader.cs:26-47`
- Observed fact: Stray 4-line reflection script `Program.cs` at repo root; unused `OpenIdConnect`/`OpenApi` package references in `Service.Api.csproj`; endpoints binding/returning Application types directly; `UserGroupEndpoints` calling `MapUser` 3x; `PostgresHealthCheck` opening connection without `SELECT 1`; empty `WorkflowJobEntryPoint.cs`; `HangfireBackgroundJobScheduler.MapState` omitting `ProcessingState` and discarding `serialized` at `:84`; duplicate `JobStorage` singleton registration; `ElsaWorkflowEngineAdapter` allowing `context["stepKey"]` to overwrite `input["stepKey"]`; `Home.razor` omitting `ExecutiveAlertRaisedEvent`; dead Blazor template files (`NavMenu.razor*`); `UI.Web/Program.cs` calling both `UseStaticFiles()` and `MapStaticAssets()`; `WorkflowEventReader.Read` omitting JSON `ValueKind` checks.
- Impact: Maintenance noise, misleading `Unknown` job status while processing, and minor contract fragility.
- Root cause: Leftover scaffolding and uncleaned incremental edits.
- How verified: Full inspection of all cited files.
- Runtime validation: Static only

### [F-041] CI workflow omits Docker build verification, init-script verification, pinned action SHAs, and PR triggers on `master`/`main`
- Category: Operations and Delivery
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `.github/workflows/ci.yml:1-45`
- Observed fact: `.github/workflows/ci.yml` runs only `dotnet restore/build/test` against `postgres:16-alpine`, uses unpinned `@v4` action tags, does not verify `docker build` for `Service.Api` or `UI.Web` or `docker/postgres/init/01-create-workflow-mgr-schema.sql`, and triggers `pull_request` only on `develop`.
- Impact: Container build/runtime breakages and init-script drift are not caught pre-merge; mutable action tags carry supply-chain risk.
- Root cause: Minimal initial CI pipeline definition.
- How verified: Full inspection of `.github/workflows/ci.yml`.
- Runtime validation: Static only

### [F-042] Test suite hygiene (hardcoded local fallback credentials, broad `PostgresException` catch, dead files, and undisposed clients)
- Category: Test Suite Reliability
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs:49-52,84`, `tests/WorkflowManager.Infrastructure.Tests/PostgresDatabase.cs:10-11`, `tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:47-50,76`, `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs:52`, `tests/WorkflowManager.Infrastructure.Tests/UnitTest1.cs:1-10`, `tests/WorkflowManager.Infrastructure.Tests/HangfireIntegrationTests.cs:3,111-124`, `tests/WorkflowManager.Infrastructure.Tests/OutboxDispatcherTests.cs:11-17`, `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs:252,293-294`, `tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj:13`, `tests/WorkflowManager.Service.Api.Tests/HubSubscriptionTests.cs:25-34`, `tests/WorkflowManager.Service.Api.Tests/TypedClientTests.cs:284-292`
- Observed fact: Local fallback DB connection strings with placeholder passwords and a hardcoded test signing key exist inline in test helpers; `TestDatabase.EnsureReady()` catches all `PostgresException` instead of only SQLSTATE `42P04`; `UnitTest1.cs` is empty; `TestLogProvider`, `OutboxDispatcherTests.Message()`, and `Hangfire.MemoryStorage` are unused; `RepositoryIntegrationTests.cs:252` is misnamed; `HubConnection` and `HttpClient` instances are not disposed in two test files.
- Impact: Broad `PostgresException` catch hides real DB auth/permission errors; dead scaffolding adds maintenance noise.
- Root cause: Leftover scaffolding and unguarded exception catches.
- How verified: Full inspection of all cited test files.
- Runtime validation: Static only

---

## Unverified Hypotheses

### [F-043] Serilog `.Destructure.ByTransforming<object>(LogRedaction.Transform)` may not intercept derived dictionary types at runtime
- Category: Security and Data Integrity
- Severity: High
- Confidence: Medium
- Status: Hypothesis
- Evidence: `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs:36`, `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs:31-39`, `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs`
- Observed fact: `ObservabilitySetup.cs:36` registers `.Destructure.ByTransforming<object>(LogRedaction.Transform)`. `LogRedactionTests.cs` only calls `LogRedaction.Transform(...)` directly in isolation and never logs through a configured Serilog `ILogger` pipeline.
- Impact: If Serilog's `ByTransforming<T>` matches exact runtime type `typeof(object)` rather than assignable subtypes, even `Dictionary<string, object>` payloads would bypass redaction completely in production logs.
- Root cause: Reliance on `ByTransforming<object>` without an end-to-end Serilog pipeline test.
- How verified: Static inspection of `ObservabilitySetup.cs`, `LogRedaction.cs`, and `LogRedactionTests.cs`.
- Runtime validation: Not verified

### [F-044] Containerized `UI.Web` calling `UseHttpsRedirection()` without `UseForwardedHeaders()` may break OIDC `redirect_uri` behind a TLS-terminating reverse proxy
- Category: Operations and Delivery
- Severity: Medium
- Confidence: Medium
- Status: Hypothesis
- Evidence: `src/WorkflowManager.UI.Web/Program.cs:63-75`, `src/WorkflowManager.UI.Web/Dockerfile:16-17`
- Observed fact: `UI.Web/Dockerfile` listens on plain HTTP (`ASPNETCORE_URLS=http://+:8080`) in `Production`, while `UI.Web/Program.cs` calls `app.UseHttpsRedirection()` (`:70`) and configures OIDC without `UseForwardedHeaders()`.
- Impact: Behind a TLS-terminating ingress/reverse proxy, ASP.NET Core may generate `http://` OIDC `redirect_uri` values (rejected by strict OIDC providers) or emit redirect-port warnings.
- Root cause: Missing `ForwardedHeadersMiddleware` configuration for reverse-proxied container hosting.
- How verified: Static inspection of `UI.Web/Program.cs` and `UI.Web/Dockerfile`.
- Runtime validation: Not verified
