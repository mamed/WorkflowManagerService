# WorkflowManagerService — Architectural & Code Audit

## Phase 0: Baseline Discovery and Environment Introspection

### Audit Context & Constraints
- **Primary goal:** `none` (general production readiness, maintainability, security, correctness, and operational audit)
- **Hard constraints:** `none`
- **Prioritized / excluded areas:** `none`
- **Dependencies installed locally:** Confirmed available in local NuGet/build cache (`obj/project.assets.json` present); no restore or installation performed (`--no-restore`).
- **Network access:** `no` (`DOTNET_CLI_TELEMETRY_OPTOUT=1` enforced on CLI invocations).
- **Per-command time limit:** 10 minutes (`timeout --kill-after=10s 600s`).

### Command Provenance & Execution Baseline

| Gate / Suite | Exact Redacted Command | Provenance | Working Directory | Status | Exit Code | Duration | Warnings / Counts | Notes & Limitations |
|---|---|---|---|---|---|---|---|---|
| Solution Release Build | `DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 timeout --kill-after=10s 600s dotnet build WorkflowManager.slnx --configuration Release --no-restore` | Observed (`.github/workflows/ci.yml:52`, `--no-restore` added for offline invariant) | `.` | `PASS` | `0` | 3.78s (wall 3,918 ms) | 0 warnings, 0 errors | Builds all 13 projects (`TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest`). |
| Formatting / Style Check | `DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 timeout --kill-after=10s 600s dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` | Derived (`.editorconfig` + .NET SDK `dotnet format`) | `.` | `FAIL` | `2` | wall 5,520 ms | 16 `WHITESPACE` in `AclRepository.cs`; 1 `WHITESPACE` in `ApiFactory.cs`; 22 `IMPORTS` across 22 `.cs` files; semantic analyzer step incomplete | Semantic style/analyzer pass printed `Required references did not load... Run dotnet restore prior to formatting`; whitespace & `IMPORTS` checks failed as noted. |
| Architecture Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 ... dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore` | Derived (per-project subset of `.github/workflows/ci.yml:55`) | `.` | `PASS` | `0` | runner 218 ms (wall 902 ms) | Total: 9, Passed: 9, Failed: 0, Skipped: 0 | Pure reflection/NetArchTest rules in memory. |
| Core Domain Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 ... dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `PASS` | `0` | runner 34 ms (wall 669 ms) | Total: 86, Passed: 86, Failed: 0, Skipped: 0 | Pure domain unit tests. |
| Application Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 ... dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `PASS` | `0` | runner 65 ms (wall 697 ms) | Total: 91, Passed: 91, Failed: 0, Skipped: 0 | In-memory fakes/stubs; no DB or network. |
| Client Contracts Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 ... dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `PASS` | `0` | runner 58 ms (wall 668 ms) | Total: 14, Passed: 14, Failed: 0, Skipped: 0 | Mock `HttpMessageHandler`; no network. |
| UI Web Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 ... dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `PASS` | `0` | runner 485 ms (wall 1,119 ms) | Total: 13, Passed: 13, Failed: 0, Skipped: 0 | bUnit + `WebApplicationFactory` + loopback `HttpListener` OIDC stub. |
| Infrastructure Integration Tests | `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-build` | Derived | `.` | `NOT RUN` | N/A | N/A | Not reported | Blocked under Invariant 5: `[PostgresFact]`/`[PostgresHangfireFact]` constructors probe `localhost:5432` during xUnit discovery, and `TestDatabase.EnsureReady()` creates/migrates/truncates DBs on the live `workflow-manager-postgres` stack using unapproved/fallback credentials. |
| Service API Integration Tests | `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build` | Derived | `.` | `NOT RUN` | N/A | N/A | Not reported | Blocked under Invariant 5: `[PostgresFact]` constructors probe `localhost:5432` during discovery and `TestDatabase.EnsureReady()` mutates `workflow_manager_api_test` on the live `workflow-manager-postgres` server. |
| Container & Compose Checks | `docker compose config --quiet` / `docker build` | Observed (`.github/workflows/ci.yml:59-66`) | `.` | `NOT RUN` | N/A | N/A | Not reported | Skipped under Invariants 4–5: `.env` is present and not inspected; `docker build` mutates local Docker image store and runs `dotnet restore` over network. |

---

## Coverage Ledger

- **Audit date & timezone:** `2026-12-20T17:30:32+04:00` (`+04:00`)
- **Commit SHA & branch:** `7c865c47d095971b8310fd75d6f1a2dfcf6a8b83` (`develop`)
- **Invocation directory & repository root:** `/home/fekry/Projects/WorkflowManagerService`
- **Initial working-tree caveats:** Pre-existing `docs/01_assessment.md`, `docs/02_recommendations.md`, and `docs/03_tasks.md` were moved to `docs/archive/rev2-2026-12-19/` per explicit user archival authorization before Phase 0 baseline capture. Tracked non-report files matched `HEAD`; `.env` (git-ignored) and `bin/`/`obj/` directories pre-existed.
- **Preservation-check scope & limitations:** All 421 tracked files remaining at their paths (plus 3 archived report files) and `.env` (hashed only, contents never read) were SHA-256 fingerprinted before and after every build/format/test command with zero unexpected changes. Disposable `bin/` and `obj/` contents were excluded from content-preservation diffs.
- **Submodule and nested-repository scope:** None observed (`git submodule status` returned empty).
- **Observed tool versions:** `.NET SDK 10.0.301` (`global.json` pin `10.0.301`, `rollForward: latestFeature`), `git version 2.53.0`.
- **Approved disposable output locations:** `src/*/bin/`, `src/*/obj/`, `tests/*/bin/`, `tests/*/obj/` (all `.gitignore`-matched).
- **Generated artifacts created or changed by commands:** Compiled outputs and MSBuild/test artifacts within `bin/Release/net10.0/` and `obj/Release/net10.0/`.
- **Target snapshot of findings:** Committed `HEAD` (`7c865c47d095971b8310fd75d6f1a2dfcf6a8b83`) on branch `develop`.
- **External evidence sources consulted:** None (network access `no`).

### Module Coverage Table

| Module / Area | Status | Notes |
|---|---|---|
| Root manifests, CI, Docker & Compose | `Fully read` | `WorkflowManager.slnx`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.github/workflows/ci.yml`, `docker-compose*.yml`, Dockerfiles, `.env.example`, `.editorconfig`, `.config/dotnet-tools.json`, `.gitignore` |
| `src/WorkflowManager.Service.Api` | `Fully read` | All 29 non-`bin`/`obj` files inspected (`Program.cs`, `appsettings*.json`, `launchSettings.json`, `Hosting/*`, `Middleware/*`, `Health/*`, `Hubs/*`, `Publishing/*`, `Endpoints/*`) |
| `src/WorkflowManager.Application` | `Fully read` | All 53 non-`bin`/`obj` files inspected (`ApplicationServiceCollectionExtensions.cs`, `Behaviors/*`, `Requests/*`, `Security/*`, `Workflows/*`, `Approvals/*`, `Jobs/*`, `Auditing/*`) |
| `src/WorkflowManager.UI.Web` | `Fully read` | All non-vendored source, Razor, config, and JS/service files inspected (`Program.cs`, `appsettings*.json`, `launchSettings.json`, `Services/*`, `Components/**`) |
| `src/WorkflowManager.Core` | `Skimmed` | 28 of 63 files read covering all domain aggregates, state machine, ACL evaluator, group resolver, job catalog/ownership, and ports; remaining thin enum/exception/interface files not read individually |
| `src/WorkflowManager.Infrastructure` | `Skimmed` | All repositories, `WorkflowManagerDbContext`, configurations, mappings, `DatabaseMigrator`, `DesignTimeDbContextFactory`, Elsa/Hangfire adapters, `AiManagerClient`, `OidcIdentityMapper`, and `ObservabilitySetup`/`LogRedaction` read; generated `Persistence/Migrations/**` and entity/trivial option classes omitted |
| `src/WorkflowManager.Client.Contracts` | `Skimmed` | 16 of 22 files read (`WorkflowManagerClient.cs`, `ClientContractsServiceCollectionExtensions.cs`, `Events/*`, `AI/*`, `Security/*`, `Mobile/*`, `Common/*`, `Jobs/*`, `WorkflowRequests.cs`, `ApprovalRequests.cs`); remaining pure DTO/enum files omitted |
| `tests/*` | `Skimmed` | `ArchTests`, `TestDatabase*`, `PostgresFactAttribute`, `ApiFactory`, `AdminPageTests`, `BearerTokenHandlerTests`, `ProxyForwardingTests`, `WorkflowLifecycleTests`, `OrphanedEngineWorkflowTests`, `JobTenantIsolationTests`, `TenantlessCallerTests`, `HubSubscriptionTests`, `RateLimitTests`, `HealthProbeTests`, `AuthenticationConfigurationTests`, `HangfireIntegrationTests`, `HangfireTenantJobTests`, `JobScopeTests`, `ObservabilityTests`, `RepositoryIntegrationTests` read; `CorrelationIdTests.cs` byte-inspected |
| `docs/*` | `Fully read` | All 4 spec/integration docs read (`workflow_manager_service_technical_specification.md`, `workflow_manager_service_execution_plan.md`, `mobile-integration.md`, `workflow-definition-payload.md`) |
| `docs/archive/**` | `Excluded by scope` | Prior archived audit revisions excluded from independent audit inspection |
| `.env` (git-ignored) | `Excluded by scope` | Secret-handling invariant: hashed for integrity only, never read |
| `src/WorkflowManager.UI.Web/wwwroot/lib/bootstrap/**` | `Excluded by scope` | Vendored third-party Bootstrap CSS/JS assets |

**Remaining unverified areas (at the time of the audit):** PostgreSQL-backed integration tests (`WorkflowManager.Infrastructure.Tests`, `WorkflowManager.Service.Api.Tests`) and Docker image/compose builds were `NOT RUN`; online NuGet advisory checks (`dotnet list package --vulnerable`) were not executed due to `network: no`.

**Addendum — re-verification after the remedy (release `master` @ `6a9ca21`):** every area that was left unverified at the time of the audit has since been executed, and the statement above no longer holds:

- **PostgreSQL-backed integration suites — executed and green.** `WorkflowManager.Infrastructure.Tests` (111 tests) and `WorkflowManager.Service.Api.Tests` (126 tests) run against the disposable PostgreSQL of the audit (`wms-disposable-pg`, port `5444`), never against the live stack on `5432`. The whole suite of the repository is **508 passing / 0 failing** across 7 suites (96 Core, 15 Client.Contracts, 129 Application, 9 ArchTests, 22 UI.Web, 126 Service.Api, 111 Infrastructure).
- **Docker image and compose builds — executed and green.** The CI workflow (`.github/workflows/ci.yml`) builds every image of `src/*/Dockerfile` against the pinned digests and brings the compose stack up on its own PostgreSQL service; the runs of the release (`develop` `50653868330`, `master` `50654465357`) and of the docs alignment (`50655301098`) are green.
- **NuGet advisory check — executed and clean.** `dotnet list package --vulnerable --include-transitive` was run against all 13 projects with network access: **no vulnerable packages** in any project.

---

## Executive Summary

`WorkflowManagerService` implements a disciplined Clean Architecture and SOA workflow platform on `.NET 10`, with a passing Release build (0 warnings) and 213 passing unit/architecture tests across 5 non-DB suites (at the time of the audit; the repository now runs **508 passing / 0 failing** across 7 suites, and the areas the audit left unverified have since been executed — see the addendum in the Coverage Ledger). Core architecture boundaries are strictly enforced by `NetArchTest` rules, and the Elsa 3.5 / Hangfire / transactional outbox / compensation design shows strong engineering rigor. However, static inspection identified 17 confirmed defects—most critically: global primary keys in `users`/`groups` and tenantless `user_roles` permitting cross-tenant group overwrite and role leakage during OIDC sync (`F-001`), raw OIDC bearer tokens serialized into browser HTML via Blazor `PersistentComponentState` (`F-002`), missing `MudBlazor.min.js` breaking portal controls (`F-003`), EF Core `ChangeTracker` poisoning across batch job loops (`F-004`), and orphaned `ApprovalTask`s on workflow cancellation (`F-005`). A fault-injection test against a disposable PostgreSQL instance confirmed an 18th defect at runtime (`F-018`): the engine and the platform can disagree about a workflow that has been approved. A runtime probe of the log sink confirmed a 19th (`F-019`): a least-privilege log role loses every diagnostic log silently, and the live log table already holds 648,812 rows and 812 MB after three days with no retention. The release of the remedy of `F-019` was red on the CI, and the run behind it confirmed a 20th defect (`F-020`): the connection of the diagnostic logs was resolved with a null check, so a deployment that names no database for the logs does not start, and the host of the tests wrote its trail into the log table of the live stack. The release of the remedy of `F-020` was red on the CI as well, and that run confirmed a 21st defect (`F-021`): the round that drives the engine again repairs a drive that the request that asked for it is still working on, so the engine runs the step twice and the request loses the race for its own workflow. PostgreSQL integration suites were run against the disposable container of `T-001` only; the live local stack on port `5432` was never touched.

---

## Phase 1: Comprehensive Assessment

### 1. System Overview

`WorkflowManagerService` (Platform 1) is a standalone workflow orchestration, human-in-the-loop approval, background job, and hierarchical ACL/ACE service designed to serve upstream domain applications (Task Management, CRM, ERP), a Blazor Server desktop portal (`WorkflowManager.UI.Web`), and an external Flutter mobile companion (`docs/workflow_manager_service_technical_specification.md:11-39`, `docs/mobile-integration.md`).

Observed implemented capabilities:
- **Workflow Definitions & Instances:** Versioned definition publishing (`POST/PUT/GET /api/v1/workflow-definitions`) with Elsa 3.5 payload validation (`ElsaWorkflowPayloadValidator`), instance lifecycle (`Start`, `Advance`, `RecordCheckpoint`, `Resume`, `Cancel`, `GetStatus`, `GetHistory`, `ListByCorrelation`), SLA due-date tracking (`DueAtUtc`), and external entity correlation (`ExternalEntityType`, `ExternalEntityId`).
- **Approvals & Mobile Surface:** Approval task creation, approve/reject/delegate flows (`ApprovalEndpoints`), and lean executive endpoints (`GET /api/v1/mobile/approvals`, `POST /api/v1/mobile/approvals/{id}/decision`, `GET /api/v1/mobile/instances/{id}/snapshot`) in `MobileEndpoints.cs`.
- **Identity & Hierarchical ACL/ACE Security:** OIDC/JWT bearer auth, `/api/v1/users-groups/sync` claim sync, hierarchical `Group` expansion (`GroupMembershipResolver`), `PermissionEvaluator` (deny-overrides-allow across separate platform and domain hierarchies), and in-process extension hooks (`IPermissionProvider`, `IAclExtensionProvider`).
- **Background Jobs & Transactional Outbox:** Hangfire PostgreSQL scheduler (`HangfireBackgroundJobScheduler`) with tenant ownership metadata, platform recurring jobs (`outbox.dispatch`, `sla.check`, `approval.expiry`), and a secured Hangfire Dashboard (`/hangfire`).
- **Real-time & AI Integration:** SignalR `WorkflowHub` (`/hubs/workflow`) fed by `HubOutboxPublisher`, and an HTTP `AiManagerClient` (`api/v1/evaluations`) whose non-secret metadata is recorded in `outbox_messages` (`Recorded` status) and exposed via `GET /api/v1/ai-invocations`.

Material differences between documented intent and observed implementation are captured in Section 10 and Findings `F-011`, `F-015`.

---

### 2. Architecture and Topology

The codebase enforces Clean Architecture via 6 source assemblies and 6 `NetArchTest` rules (`tests/WorkflowManager.ArchTests/ArchitectureTests.cs`):
- **`WorkflowManager.Core`**: Pure domain entities, aggregates (`WorkflowInstance`, `ApprovalTask`), `WorkflowStateMachine`, `PermissionEvaluator`, `GroupMembershipResolver`, and port interfaces. Zero external NuGet packages (`WorkflowManager.Core.csproj`).
- **`WorkflowManager.Application`**: MediatR-style `RequestDispatcher` (`Order`-sorted behaviors: `AuditBehavior` [5] -> `CorrelationIdBehavior` [10] -> `ValidationBehavior` [20] -> `AuthorizationBehavior` [30] -> `UnitOfWorkBehavior` [40] -> Handler), domain event/AI outbox writers, and `RequestCompensation`. References only `Microsoft.Extensions.DependencyInjection.Abstractions`.
- **`WorkflowManager.Infrastructure`**: EF Core `WorkflowManagerDbContext` (`workflow_mgr` schema), `UnitOfWork` (explicit `IDbContextTransaction` on `FlushAsync`), `AuditWriter` (independent `IDbContextFactory` connection), Elsa 3.5 adapter (`Elsa` schema), Hangfire adapter (`hangfire` schema), `AiManagerClient`, Serilog PostgreSQL sink (`workflow_mgr.logs`), and OpenTelemetry exporters.
- **`WorkflowManager.Service.Api`**: Minimal APIs, `ActorContextMiddleware`, `ExceptionHandlingMiddleware`, SignalR `WorkflowHub`, tenant-partitioned fixed-window rate limiter, health/readiness probes, and `PlatformJobsRegistrationHostedService`.
- **`WorkflowManager.Client.Contracts`**: Standalone DTOs, `PermissionKeys`, `WorkflowEvent` types, and `WorkflowManagerClient` (references only `Microsoft.Extensions.Http`).
- **`WorkflowManager.UI.Web`**: Blazor Server portal consuming `WorkflowManagerClient` and `WorkflowHubConnection`.

#### System Context & Containers

```mermaid
flowchart TB
    Browser["Browser (Blazor User)"] -->|HTTPS/WSS| UI["WorkflowManager.UI.Web (Blazor Server)"]
    Mobile["Flutter Mobile / Upper Domain Systems (inferred consumer)"] -->|REST + SignalR + OIDC JWT| API["WorkflowManager.Service.Api (.NET 10 Minimal API + SignalR)"]
    UI -->|REST + SignalR via WorkflowManagerClient & BearerTokenHandler| API
    API -->|OIDC Discovery / JWKS| IdP["External OIDC Identity Provider (configured via Authority)"]
    UI -->|OIDC Auth Code + PKCE| IdP
    API -->|HTTP POST api/v1/evaluations| AI["AI Manager Service (Platform 2)"]
    API -->|OTLP gRPC/HTTP| OTel["OTLP Collector (optional)"]
    API -->|workflow_mgr, Elsa, hangfire schemas| PG[("PostgreSQL 16")]
```

#### Critical Inspected Module: Request Pipeline, Authorization & Engine/Outbox Flow

```mermaid
flowchart TD
    EP["Minimal API Endpoint (ActorClaims -> IActorContext)"] --> Disp["RequestDispatcher.SendAsync"]
    Disp --> Audit["AuditBehavior (Order 5) - writes via AuditWriter (separate DbContext)"]
    Audit --> Corr["CorrelationIdBehavior (Order 10)"]
    Corr --> Val["ValidationBehavior (Order 20)"]
    Val --> AuthZ["AuthorizationBehavior (Order 30) -> AclAuthorizationService -> PermissionEvaluator"]
    AuthZ --> UoW["UnitOfWorkBehavior (Order 40)"]
    UoW --> Handler["Use-case Handler (e.g. StartWorkflow / ApproveTask / AdvanceStep)"]
    Handler -->|FlushAsync opens DB tx| DB[("PostgreSQL workflow_mgr")]
    Handler -->|Separate Elsa DbContexts| Elsa["ElsaWorkflowEngineAdapter (Elsa schema)"]
    Handler -->|On StartWorkflow failure| Comp["RequestCompensation -> engine.CancelAsync"]
    UoW -->|CommitAsync| DB
    Job["Hangfire Worker (ServiceProviderJobActivatorScope)"] -->|OutboxDispatchJobHandler| Outbox["OutboxDispatcher (SKIP LOCKED)"]
    Outbox --> HubPub["HubOutboxPublisher -> WorkflowHub"]
```

*(Note: Upstream consumers such as Flutter Mobile / Task Management System and runtime OTLP/IdP/AI Manager services are labeled per spec/configuration; their external implementations reside outside this repository.)*

---

### 3. Technology Stack and Dependencies

| Concern | Declared Package / Runtime | Version | Source |
|---|---|---|---|
| Runtime / SDK | `.NET` (`net10.0`) / SDK | `10.0.301` | `global.json:3-4`, `Directory.Build.props:4` |
| Workflow Engine | `Elsa.Workflows.Core/Runtime/Management`, `Elsa.EntityFrameworkCore.PostgreSql` | `3.5.3` | `Directory.Packages.props:8-11` |
| Distributed Lock | `DistributedLock.Postgres` | `1.3.2` | `Directory.Packages.props:18` |
| Background Jobs | `Hangfire.PostgreSql`, `Hangfire.AspNetCore`, `Hangfire.Core` | `1.21.1` / `1.8.25` | `Directory.Packages.props:43-46` |
| Persistence | `Microsoft.EntityFrameworkCore.*`, `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.16` / `10.0.4` | `Directory.Packages.props:49-52` |
| Auth / JWT | `Microsoft.AspNetCore.Authentication.JwtBearer/OpenIdConnect`, `System.IdentityModel.Tokens.Jwt` | `10.0.16` / `8.19.2` | `Directory.Packages.props:24,55-56` |
| Observability | `Serilog.AspNetCore`, `Serilog.Sinks.PostgreSQL`, `OpenTelemetry.*` | `10.0.0` / `2.3.0` / `1.21.0–1.22.0` | `Directory.Packages.props:25-27,65-68` |
| UI | `MudBlazor`, Bootstrap (vendored in `wwwroot/lib/bootstrap`) | `9.16.0` | `Directory.Packages.props:71` |
| Transitive Security Pins | `Snappier`, `Microsoft.Bcl.Cryptography`, `Microsoft.Extensions.Validation`, `System.Text.Json`, `AngleSharp` | `1.3.3` / `10.0.16` / `1.5.0` | `Directory.Packages.props:40,98-108` |
| Testing | `xunit`, `NetArchTest.Rules`, `bunit`, `Microsoft.AspNetCore.Mvc.Testing`, `coverlet.collector` | `2.9.3` / `1.3.2` / `1.40.0` / `10.0.16` / `6.0.4` | `Directory.Packages.props:21,34,87-91` |

- **Dependency hygiene:** Central Package Management (`ManagePackageVersionsCentrally=true`) and `CentralPackageTransitivePinningEnabled=true` (`Directory.Build.props:21-22`) cleanly govern versions, and `TreatWarningsAsErrors=true` catches NuGet audit warnings during restore-enabled builds.
- **Vulnerability / deprecation check:** **`Not assessed`** — network access is `no`, so live advisory feeds (`dotnet list package --vulnerable`) were not queried; offline `dotnet build --no-restore` succeeded with 0 NuGet warnings.
- **Vendor coupling:** Engine (`Elsa` 3.5.3) and scheduler (`Hangfire`) are well-isolated inside `Infrastructure`; PostgreSQL is deeply coupled via Npgsql `pg_advisory_lock`, `FOR UPDATE SKIP LOCKED`, `jsonb`, and `DistributedLock.Postgres`.

---

### 4. Code Quality and Structural Integrity

Overall code quality is high: small, cohesive handlers, explicit XML comments explaining *why*, clean separation of domain state machines from EF Core entities (`WorkflowMappings`, `SecurityMappings`), and strict Clean Architecture checks (`WorkflowManager.ArchTests`).

Concrete structural issues observed:
- **Formatting drift (`F-012`):** `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` fails with exit code `2` due to 16 `WHITESPACE` errors in `AclRepository.cs:157-176`, 1 `WHITESPACE` error in `ApiFactory.cs:231`, and 22 `IMPORTS` ordering violations across `src/` and `tests/`, because `dotnet format` is not run in `.github/workflows/ci.yml`.
- **Binary-classified C# test file (`F-013`):** `tests/WorkflowManager.Service.Api.Tests/CorrelationIdTests.cs` embeds a raw `0x00` byte at offset `753` inside `[InlineData("corr\x0042")]`, causing text tools (`grep`, `file`, editors) to treat the file as binary.
- **Minor handler/UI inconsistencies:** `UserGroupEndpoints.cs:40-42` invokes `mapper.MapUser(context.User, actor.TenantOf())` three redundant times per `/sync` call; `Admin.razor:444` reads `failure.Message` rather than `failure.Error.Message` (unlike `Admin.razor:385`); `GetWorkflowHistoryHandler` (`GetWorkflowHistory.cs:75-83`) queries checkpoints before running `TenantOwnershipGuard.EnsureSameTenant`.

---

### 5. Correctness and Reliability

- **Batch `ChangeTracker` poisoning (`F-004`):** `SlaCheckJobHandler.cs:48-75` and `ApprovalExpiryJobHandler.cs:50-62` share one scoped `WorkflowManagerDbContext` across an entire batch loop. A commit failure on one item leaves dirty tracked entities and pending `OutboxMessageEntity` rows in the `ChangeTracker`, causing every remaining item in the batch to fail on `CommitAsync`.
- **Orphaned pending `ApprovalTask`s on cancel (`F-005`):** `CancelWorkflowHandler.cs:60-98` transitions a `WaitingForApproval` workflow to `Cancelled` without cancelling its pending `ApprovalTask`s, leaving them actionable in approval queues and `ApproveTaskHandler`.
- **Disconnected `RowVersion` bypass (`F-008`):** `WorkflowRepository.SaveInstanceAsync` (`WorkflowRepository.cs:150-175`) reads `token = entity.RowVersion` from the freshly queried DB row instead of honoring `instance.RowVersion` (for `AsNoTracking()` callers like `ListOverdueAsync`) and does not call `instance.AcceptRowVersion(...)`.
- **Definition duplicate/concurrency 500s (`F-014`):** `CreateWorkflowDefinitionHandler` and `UpdateWorkflowDefinitionHandler` do not handle unique constraint `(Key, TenantId, Version)` violations (`WorkflowConfigurations.cs:18`), returning `500 UnexpectedError` instead of `409 Conflict`.
- **`AuditBehavior` edge failures (`F-009`):** `AuditBehavior.cs:32,90-101` throws `ArgumentException` when `actorContext.TenantId` is empty, and wraps post-commit `AuditWriter` failures inside the handler `catch` block into a 500 `AggregateException`.
- **UI broken MudBlazor JS & incomplete Definitions page (`F-003`, `F-011`):** `App.razor` omits `MudBlazor.min.js`, and `Definitions.razor` lacks `CreateDefinitionAsync` and defaults payload to invalid `"{}"`.
- **Cross-transaction Elsa boundary (`F-018`, Confirmed by fault injection):** `ApproveTask`, `AdvanceWorkflowStep`, and `ResumeWorkflow` run `engine.ResumeAsync`/`AdvanceAsync` (Elsa's independent DbContexts) between `FlushAsync` and `UnitOfWork.CommitAsync` without compensation. A commit that fails after the engine ran leaves the engine's workflow `Finished` while the platform still waits for the decision that was never written.

---

### 6. Security and Data Integrity

Strengths observed:
- `ActorContextMiddleware` + `EndpointHelpers.TenantOf()` consistently override request-body `TenantId` with JWT `tenant_id`/`tid` claims; `ApiServiceCollectionExtensions` forbids symmetric `SigningKey` outside `Development`; `LogRedaction` masks sensitive property names in Serilog destructuring and enrichment; `ForwardedHeaders` restricts `KnownProxies` via config.

Confirmed security and isolation weaknesses:
- **Multi-tenant identity collision & cross-tenant overwrite/leak (`F-001`, Critical):** `UserEntity` (`UserId`), `GroupEntity` (`GroupId`), and `UserRoleEntity` (`(UserId, RoleId)`) lack `TenantId` in their primary keys and repository filters. `POST /api/v1/users-groups/sync` (`SyncUserIdentityHandler`) can overwrite another tenant's `Group.TenantId` on a colliding `GroupId` and overwrites/reads `UserRoles` globally across tenants.
- **OIDC `access_token` exposed in HTML DOM (`F-002`, High):** `AccessTokenBridge.razor:42-46` calls `State.PersistAsJson(TokenKey, token)`, embedding the raw bearer JWT in prerendered HTML comments sent to the browser.
- **Unscoped SignalR `user:{userId}` group (`F-006`, Medium):** `WorkflowHub.cs:73-76` and `HubOutboxPublisher.cs:64-67` route `ApprovalRequestedEvent` to `user:{userId}` without a `tenantId` prefix or permission check, leaking approval notifications across tenants if `userId` values collide.
- **Cross-tenant state oracle in `AdvanceWorkflowStepHandler` (`F-007`, Medium):** `AdvanceWorkflowStep.cs:114-120` validates workflow status (`AdvanceTo`) before `TenantOwnershipGuard`, returning `409 Conflict` with the instance's current state rather than `403 Forbidden`.
- **Reserved `__platform__` tenant sentinel (`F-015`, Medium):** `ActorClaims.TenantOf` does not reject `tenant_id = "__platform__"`, allowing a caller holding that claim and `Workflow.Job.Manage` to satisfy `PlatformJobOwnership.MaySchedule`.
- **Extension ACL shadowing (`F-010`, Medium):** `AclAuthorizationService.cs:45-49` appends `IAclExtensionProvider` entries at the tail of `domainChain`, so any persisted `ResourceScope.Domain` ACL with `InheritanceMode.Explicit` short-circuits evaluation before `IAclExtensionProvider` (including domain `Deny` rules) is reached.

---

### 7. Performance and Scalability

- **Database indexing & pagination:** Queries across definitions, instances by correlation, pending approvals, checkpoints, audit events, AI invocations, and groups use server-side `Skip`/`Take` clamped by `PageRequest` (`MaxPageSize = 200`), backed by composite indexes (`WorkflowConfigurations.cs`, `AuditConfigurations.cs`). `OutboxDispatcher` uses `FOR UPDATE SKIP LOCKED` with bounded batches (`MaxBatchSize = 500`) to avoid multi-worker contention.
- **Unbounded group/membership reads per permission check (`Static observation`):** `AclAuthorizationService` -> `UserGroupRepository.GetEffectiveGroupMembershipsAsync` loads all `Groups` of a tenant and all `GroupMembers` of the user on each authorizable request (`UserGroupRepository.cs:87-96`), and `ListAuditEvents`/`ListWorkflowDefinitions`/etc. issue separate `CountAsync` round-trips. No performance defect is claimed without runtime profiling, though large tenants with thousands of groups would benefit from caching or recursive CTEs (noted for future scaling).
- **Log table growth (`F-019`, Confirmed by a runtime probe):** `workflow_mgr.logs` uses `needAutoCreateTable: true` with no observed retention/archival job. A least-privilege log role cannot write to the sink at all - the create-table statement is refused with `42501 permission denied for schema workflow_mgr` and every log event is dropped without a word - and the live table holds 648,812 rows and 812 MB after three days.

---

### 8. Test Suite Reliability

- **Passing baseline (5 of 7 test assemblies):** `ArchTests` (9), `Core.Tests` (86), `Application.Tests` (91), `Client.Contracts.Tests` (14), and `UI.Web.Tests` (13) all passed (213/213, 0 failures, 0 skipped) offline with `--no-build --no-restore`.
- **Integration suite isolation blocker (`F-017`):** `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` could not be executed (`NOT RUN`) because `[PostgresFact]`/`[PostgresHangfireFact]` constructors invoke `PostgresDatabase.IsReachable()` during xUnit discovery, probing `localhost:5432` and risking mutations against the live local `workflow-manager-postgres` container stack.
- **Test blind spots:** `AdminPageTests` uses `JSRuntimeMode.Loose`, masking the missing `MudBlazor.min.js` in `App.razor` (`F-003`), and no automated test covers `AccessTokenBridge` HTML output (`F-002`), `CancelWorkflow` with pending approvals (`F-005`), multi-tenant `GroupId`/`UserId` collision during `/sync` (`F-001`), or batch job failure isolation (`F-004`).

---

### 9. Operations and Delivery

- **CI Pipeline (`.github/workflows/ci.yml`):** Pins GitHub Actions by commit SHA, provisions `postgres:16-alpine` pinned by digest, initializes `workflow_mgr`, runs `restore`, `Release` build, `test`, `docker compose config`, and multi-stage `docker build` for API and UI. Missing: `dotnet format --verify-no-changes` gate (`F-012`) and vulnerability scan step.
- **Container & hosting posture:** Multi-stage Dockerfiles pin base images by SHA-256 digest, drop `appsettings.Development.json`, run as unprivileged `USER 1000`, and wire HTTP readiness `--healthcheck` (`HealthProbe.cs`) on the API (`Dockerfile:39-40`). `UI.Web/Dockerfile` omits a `HEALTHCHECK`, and `Service.Api/appsettings.Development.json` + `ApiFactory`/`TestDatabase` hold local-only placeholder credentials (excluded from production images).
- **Config validation (`F-016`):** Non-positive `RateLimiting:PermitLimit` fails at request time instead of startup; local dev ports differ between `UI.Web/Program.cs` (`5050`), `Service.Api/launchSettings.json` (`5052`), and `UI.Web/launchSettings.json` (`5031`).
- **Observability:** Serilog console + PostgreSQL sink (`workflow_mgr.logs`) with redaction, plus OpenTelemetry ASP.NET Core / HttpClient / Runtime instrumentation with OTLP path normalization (`/v1/traces`, `/v1/metrics`).

---

### 10. Documentation and Specification Alignment

- **Well-aligned:** Clean Architecture boundaries, `workflow_mgr` schema isolation, Elsa 3.5 payload validation (`docs/workflow-definition-payload.md`), mobile endpoints (`docs/mobile-integration.md`), and AI invocation outbox recording (`docs/workflow_manager_service_technical_specification.md:181`) match the code closely.
- **Observed discrepancies:**
  - `docs/workflow_manager_service_technical_specification.md:63` lists `CancelJob`, whereas `JobEndpoints.cs` only exposes `POST /api/v1/jobs` and `GET /api/v1/jobs/{jobId}` (`F-015`).
  - `docs/workflow_manager_service_technical_specification.md:149` states the Hangfire Dashboard uses `Workflow.Admin`, whereas `ApiApplicationBuilderExtensions.cs:66-70` and `PlatformOperatorPolicy.cs` enforce `Workflow.Platform.Operator` / `workflow.platform.admin` (an intentional security tightening not yet reflected in the spec).
  - `docs/workflow_manager_service_execution_plan.md:142` expects the desktop portal to publish/manage workflows end-to-end, which is currently blocked by `Definitions.razor` (`F-011`) and missing `MudBlazor.min.js` (`F-003`).

---

## Confirmed Findings

### [F-001] Global PK collisions and cross-tenant overwrite/leakage in users, groups, and user_roles
- Category: Security and Data Integrity
- Severity: Critical
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Configurations/IdentityConfigurations.cs:12-71`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs:10-17,68-78,104-140,213-249`; `src/WorkflowManager.Application/Security/SyncUserIdentity.cs:92-121`; `src/WorkflowManager.Application/Security/AclAuthorizationService.cs:40-43`; `src/WorkflowManager.Service.Api/Endpoints/UserGroupEndpoints.cs:28-50`
- Observed fact: `users` uses `UserId` as its sole primary key, `groups` uses `GroupId` as its sole primary key, `user_roles` uses `(UserId, RoleId)` with no `TenantId`, and `UserGroupRepository` (`GetUserAsync`, `ListUserRolesAsync`, `SaveUserAsync`, `SaveGroupAsync`, `ReplaceUserRolesAsync`) queries and updates rows without filtering by `TenantId`.
- Impact: Any caller calling `POST /api/v1/users-groups/sync` with a `GroupId` already used by another tenant overwrites that group's `TenantId` via `SaveGroupAsync` (removing the group from the original tenant's `GetEffectiveGroupMembershipsAsync` / `ListGroupsAsync`). A shared `UserId`/`sub` across tenants overwrites `users.TenantId` and `user_roles` globally, leaking `SystemRole` grants evaluated by `AclAuthorizationService.EvaluateAsync` across tenants.
- Root cause: Identity tables and `UserGroupRepository` model `UserId`, `GroupId`, and `UserRole` globally instead of scoping primary keys and lookups by `TenantId`.
- How verified: Inspected EF configurations, repository queries, `SyncUserIdentityHandler`, `AclAuthorizationService`, and `UserGroupEndpoints`.
- Runtime validation: Static only (`WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` `NOT RUN`).

### [F-002] AccessTokenBridge serializes raw OIDC access_token into HTML DOM via PersistentComponentState
- Category: Security and Data Integrity
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Components/AccessTokenBridge.razor:33-47`; `src/WorkflowManager.UI.Web/Components/App.razor:19`; `src/WorkflowManager.UI.Web/Components/Routes.razor:14`
- Observed fact: `AccessTokenBridge` reads `httpContext.GetTokenAsync("access_token")` during server prerendering and calls `State.PersistAsJson(TokenKey, token)`, which Blazor serializes into an HTML comment in the rendered page sent to the client browser.
- Impact: Exposes the raw OIDC bearer access token in the HTML response body to XSS scripts, browser extensions, or HTML caches, undermining cookie-based `HttpOnly` token protection despite `UI.Web` executing API calls from the server circuit.
- Root cause: `PersistentComponentState` transfers state through the HTML response payload and was used to pass the access token from the prerender HTTP request to the Interactive Server circuit.
- How verified: Inspected `AccessTokenBridge.razor`, `Routes.razor`, `App.razor`, `CircuitTokenProvider.cs`, and `BearerTokenHandler.cs`.
- Runtime validation: Static only.

### [F-003] Missing MudBlazor.min.js script in App.razor breaks MudBlazor interactive components
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Components/App.razor:9-23`; `src/WorkflowManager.UI.Web/Components/Layout/MainLayout.razor:4-7`; `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor:44-50,120-147`; `src/WorkflowManager.UI.Web/Components/Pages/Instances.razor:25-30`; `tests/WorkflowManager.UI.Web.Tests/AdminPageTests.cs:96`
- Observed fact: `App.razor` includes `_content/MudBlazor/MudBlazor.min.css` and `_framework/blazor.web.js` but omits `<script src="_content/MudBlazor/MudBlazor.min.js"></script>`.
- Impact: MudBlazor components requiring JS interop (`MudSelect`, `MudPopoverProvider`, `MudDialogProvider`, `MudSnackbarProvider`) fail at runtime in real browsers on `/admin` and `/instances`. Existing bUnit tests mask this because `AdminPageTests` sets `JSInterop.Mode = JSRuntimeMode.Loose` and does not render `App.razor`.
- Root cause: Missing MudBlazor JavaScript reference in `App.razor`.
- How verified: Inspected `App.razor`, `MainLayout.razor`, `Admin.razor`, `Instances.razor`, and `AdminPageTests.cs`.
- Runtime validation: Static only.

### [F-004] EF Core ChangeTracker poisoning in SlaCheckJobHandler and ApprovalExpiryJobHandler batch loops
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Jobs/SlaCheckJobHandler.cs:48-75`; `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs:50-62,76-121`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/UnitOfWork.cs:21-33,85-100`
- Observed fact: Both handlers loop over a batch of instances/tasks using a single scoped `IUnitOfWork` / `WorkflowManagerDbContext` and catch per-item exceptions around `unitOfWork.CommitAsync(cancellationToken)` without clearing tracked entities on failure.
- Impact: If any item in a batch fails `CommitAsync` (e.g., `WorkflowConcurrencyException`), its mutated entity and added `OutboxMessageEntity` remain tracked in `WorkflowManagerDbContext.ChangeTracker`, causing `SaveChangesAsync` for every subsequent item in the same batch to fail with the same error.
- Root cause: Per-item `try/catch` error isolation shares one mutable `DbContext` / `ChangeTracker` across iterations without resetting failed tracked state or isolating each item in its own scope.
- How verified: Inspected `SlaCheckJobHandler.cs`, `ApprovalExpiryJobHandler.cs`, `UnitOfWork.cs`, `OutboxWriter.cs`, and `WorkflowRepository.cs`.
- Runtime validation: Static only (`WorkflowManager.Infrastructure.Tests` `NOT RUN`).

### [F-005] CancelWorkflowHandler leaves pending ApprovalTasks active on WaitingForApproval workflows
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Workflows/WorkflowStateMachine.cs:19`; `src/WorkflowManager.Core/Workflows/ApprovalTask.cs:136-142`; `src/WorkflowManager.Application/Workflows/CancelWorkflow.cs:60-98`; `src/WorkflowManager.Application/Approvals/ApproveTask.cs:89-115`
- Observed fact: `WorkflowStateMachine` allows `WaitingForApproval -> Cancelled` and `ApprovalTask.Cancel(string? reason)` exists, yet `CancelWorkflowHandler` never loads or cancels pending `ApprovalTask`s belonging to the cancelled `WorkflowInstance`.
- Impact: Orphaned `Pending` tasks remain visible in desktop/mobile approval queues (`/api/v1/approvals/pending`, `/api/v1/mobile/approvals`), can still be approved/rejected/delegated (with `ApproveTaskHandler` transitioning the task to `Approved` on a `Cancelled` workflow and calling `engine.ResumeAsync`), or later processed by `ApprovalExpiryJobHandler`.
- Root cause: `IApprovalRepository` exposes no query for pending tasks by `InstanceId`, and `CancelWorkflowHandler` does not cascade cancellation to pending approval tasks.
- How verified: Inspected `WorkflowStateMachine.cs`, `ApprovalTask.cs`, `CancelWorkflow.cs`, `ApproveTask.cs`, and `IApprovalRepository.cs`.
- Runtime validation: Static only.

### [F-006] WorkflowHub subscribes to unscoped user group without tenant boundary
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hubs/WorkflowHub.cs:29,52-77`; `src/WorkflowManager.Service.Api/Publishing/HubOutboxPublisher.cs:56-71`
- Observed fact: `WorkflowHub.ChangeGroupsAsync` joins every authenticated connection with a non-empty `userId` to `user:{userId}` without a `tenantId` prefix or ACL permission check, and `HubOutboxPublisher.TargetGroup` publishes `ApprovalRequestedEvent` to `user:{assignedUserId}`.
- Impact: If two tenants share a `userId` identifier (e.g., `"user-1"` or shared OIDC `sub`), a connected user in Tenant A receives `ApprovalRequestedEvent` payloads (containing `TenantId`, `InstanceId`, `ApprovalTaskId`, `StepKey`) belonging to Tenant B.
- Root cause: SignalR user-group naming lacks tenant scoping (`tenant:{tenantId}:user:{userId}`) and permission verification.
- How verified: Inspected `WorkflowHub.cs`, `HubOutboxPublisher.cs`, and `HubSubscriptionTests.cs`.
- Runtime validation: Static only (`Service.Api.Tests` `NOT RUN`; `HubSubscriptionTests` tests only single-tenant `"tenant-1"`).

### [F-007] AdvanceWorkflowStepHandler validates state before TenantOwnershipGuard, leaking cross-tenant status
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs:111-120`; `src/WorkflowManager.Service.Api/Middleware/ExceptionHandlingMiddleware.cs:67-73,117-124`
- Observed fact: `AdvanceWorkflowStepHandler` calls `instance.AdvanceTo(request.StepKey)` on line 114 before calling `TenantOwnershipGuard.EnsureSameTenant(...)` on line 118.
- Impact: A caller in Tenant A targeting an `InstanceId` belonging to Tenant B receives `409 Conflict` (`WorkflowTransitionException` message disclosing the instance's `WorkflowStatus`) whenever Tenant B's instance is not `Running`, instead of `403 Forbidden`.
- Root cause: State transition check precedes tenant-ownership check in `AdvanceWorkflowStepHandler`.
- How verified: Inspected `AdvanceWorkflowStep.cs` and `ExceptionHandlingMiddleware.cs`.
- Runtime validation: Static only.

### [F-008] WorkflowRepository.SaveInstanceAsync ignores disconnected aggregate RowVersion
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs:127-175`; `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs:122-131`
- Observed fact: Unlike `ApprovalRepository.SaveAsync` (which restores `OriginalValue` from `approvalTask.RowVersion` when it differs from the tracked entity's DB token and calls `approvalTask.AcceptRowVersion(token + 1)`), `WorkflowRepository.SaveInstanceAsync` always uses the freshly loaded `entity.RowVersion` as `OriginalValue` and never calls `instance.AcceptRowVersion`.
- Impact: Updates on `WorkflowInstance` aggregates loaded via `AsNoTracking()` (such as `ListOverdueAsync` in `SlaCheckJobHandler`) silently overwrite concurrent modifications instead of raising `WorkflowConcurrencyException`.
- Root cause: Concurrency-token propagation added to `ApprovalRepository.SaveAsync` was not mirrored in `WorkflowRepository.SaveInstanceAsync`.
- How verified: Inspected `WorkflowRepository.cs`, `ApprovalRepository.cs`, and `WorkflowInstance.cs`.
- Runtime validation: Static only (`WorkflowManager.Infrastructure.Tests` `NOT RUN`).

### [F-009] AuditBehavior throws ArgumentException on tenantless failure and masks post-commit audit failures
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Behaviors/AuditBehavior.cs:32-68,90-101`; `src/WorkflowManager.Core/Auditing/AuditEvent.cs:44`; `src/WorkflowManager.Application/Behaviors/AuthorizationBehavior.cs:39-45`
- Observed fact: `AuditBehavior.WriteAsync` passes `actorContext.TenantId ?? string.Empty` to `AuditEvent.Create`, which throws `ArgumentException` when whitespace; additionally, `WriteAsync(..., AuditOutcome.Succeeded, ...)` sits inside the `try` block that catches handler exceptions and attempts a second `WriteAsync(..., Failed, ...)`.
- Impact: In-process callers of `IRequestDispatcher` without a `TenantId` fail to record denial/failure audit events and receive `AggregateException` (`500`) on non-auth failures; transient audit DB errors after `UnitOfWork.CommitAsync` return `500` even though the business transaction committed.
- Root cause: `AuditBehavior` lacks a tenant-missing guard/fallback and places post-commit success auditing inside the handler `try/catch`.
- How verified: Inspected `AuditBehavior.cs`, `AuditEvent.cs`, `AuthorizationBehavior.cs`, and `UnitOfWorkBehavior.cs`.
- Runtime validation: Static only.

### [F-010] AclAuthorizationService appends IAclExtensionProvider at the end of domainChain, risking Explicit-mode shadowing
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Security/AclAuthorizationService.cs:32-33,45-49,79-96`; `src/WorkflowManager.Core/Security/PermissionEvaluator.cs:143-195`
- Observed fact: `AclAuthorizationService` puts persisted `ResourceScope.Domain` ACLs first in `domainChain` and appends the `IAclExtensionProvider` list (`domainList`) at the end.
- Impact: If any persisted `ResourceScope.Domain` ACL has `InheritanceMode.Explicit` (the default), `PermissionEvaluator.ApplyInheritance` halts at that list and ignores all entries from `IAclExtensionProvider`, including domain-level explicit `Deny` entries.
- Root cause: `AclAuthorizationService` appends `domainList` after persisted domain lists without aligning level ordering or merging same-resource entries before `ApplyInheritance`.
- How verified: Inspected `AclAuthorizationService.cs` and `PermissionEvaluator.cs`.
- Runtime validation: Static only.

### [F-011] Definitions.razor UI cannot create version 1 definitions and defaults payload to invalid "{}"
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.UI.Web/Components/Pages/Definitions.razor:27-30,66,90-95`; `src/WorkflowManager.Application/Workflows/UpdateWorkflowDefinition.cs:96-105`; `docs/workflow-definition-payload.md:136-140`
- Observed fact: `Definitions.razor` initializes `_payload = "{}"` and `PublishAsync` calls only `Client.UpdateDefinitionAsync(...)` (which returns `404` when a key does not yet exist). It also exposes no inputs for `Description` or `ServiceLevelMinutes`.
- Impact: Operators cannot create a new workflow definition key from the Blazor portal, and submitting the default `"{}"` payload fails engine validation (`400 ValidationFailed`).
- Root cause: `Definitions.razor` implements only `UpdateDefinitionAsync` without a create path or valid starter payload.
- How verified: Inspected `Definitions.razor`, `UpdateWorkflowDefinition.cs`, `CreateWorkflowDefinition.cs`, and `docs/workflow-definition-payload.md`.
- Runtime validation: Static only.

### [F-012] dotnet format verify-no-changes fails on whitespace and import ordering, and is absent from CI
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: Phase 0 execution of `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` (exit code `2`): 16 `WHITESPACE` errors in `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs`, 1 `WHITESPACE` error in `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs`, and 22 `IMPORTS` errors across `src/` and `tests/`; `.github/workflows/ci.yml:49-56`; `.editorconfig:22`
- Observed fact: `dotnet format --verify-no-changes --no-restore` fails with 39 formatting diagnostics across 24 files, and CI does not enforce `dotnet format`. Semantic analyzer checks in `dotnet format` also reported `Required references did not load` under `--no-restore`.
- Impact: Source formatting drifts from `.editorconfig`, increasing noise in future PR diffs.
- Root cause: Lack of an automated formatting check in CI.
- How verified: Executed `dotnet format` in Phase 0 and inspected `.github/workflows/ci.yml` and `.editorconfig`.
- Runtime validation: Executed (`FAIL`, exit code `2`).

### [F-013] Literal NUL byte (0x00) in CorrelationIdTests.cs causes tools to classify the file as binary
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.Service.Api.Tests/CorrelationIdTests.cs` byte offset `753` (`0x00` inside `b'[InlineData("corr\x0042")]'`); `file` reports `data`; `grep` reports `binary file matches`; `read_file` rejects it as binary.
- Observed fact: `CorrelationIdTests.cs` contains a literal `0x00` byte inside a C# string literal rather than an escaped Unicode/control sequence (e.g., `"corr\u000042"`).
- Impact: Standard search, diff, and text-inspection tools classify the file as binary and skip or refuse to display it.
- Root cause: Unescaped NUL byte embedded in test source.
- How verified: Inspected raw bytes of `CorrelationIdTests.cs` via Python and `file`.
- Runtime validation: Static only (`dotnet build` compiled the file).

### [F-014] WorkflowDefinition create/update lacks duplicate conflict handling and concurrency control
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs:18`; `src/WorkflowManager.Application/Workflows/CreateWorkflowDefinition.cs:96-118`; `src/WorkflowManager.Application/Workflows/UpdateWorkflowDefinition.cs:92-129`; `src/WorkflowManager.Service.Api/Middleware/ExceptionHandlingMiddleware.cs:63-153`
- Observed fact: `workflow_definitions` enforces a unique index on `(Key, TenantId, Version)`, `CreateWorkflowDefinitionHandler` does not check for an existing key before inserting `Version = 1`, `WorkflowDefinition` has no `RowVersion` concurrency token for `UpdateWorkflowDefinitionHandler`, and `DbUpdateException` is unmapped in `ExceptionHandlingMiddleware`.
- Impact: Re-creating an existing definition key or concurrently updating the same key fails with `500 UnexpectedError` instead of `409 Conflict`.
- Root cause: Missing pre-insert conflict check / `WorkflowDefinition` concurrency token and missing PostgreSQL unique-violation translation in `UnitOfWork`.
- How verified: Inspected `WorkflowConfigurations.cs`, `CreateWorkflowDefinition.cs`, `UpdateWorkflowDefinition.cs`, `UnitOfWork.cs`, and `ExceptionHandlingMiddleware.cs`.
- Runtime validation: Static only.

### [F-015] Reserved __platform__ tenant sentinel is not blocked at caller boundary, and CancelJob endpoint is absent
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Abstractions/BackgroundJobTenants.cs:17`; `src/WorkflowManager.Core/Jobs/PlatformJobOwnership.cs:17-19`; `src/WorkflowManager.Service.Api/Hosting/ActorClaims.cs:29-31`; `src/WorkflowManager.Service.Api/Endpoints/JobEndpoints.cs:14-57`; `docs/workflow_manager_service_technical_specification.md:63`
- Observed fact: `ActorClaims.TenantOf` accepts `"__platform__"` from a token claim without rejecting the reserved sentinel (`BackgroundJobTenants.Platform`), and `JobEndpoints` omits a cancel route (`DELETE /api/v1/jobs/{jobId}`) despite `IBackgroundJobScheduler.CancelAsync` and spec §3 (`CancelJob`).
- Impact: A caller carrying `tenant_id = "__platform__"` and `Workflow.Job.Manage` passes `PlatformJobOwnership.MaySchedule` and shares the recurring-job ID/owner namespace with platform-internal jobs (`outbox.dispatch`, `sla.check`, `approval.expiry`). Tenants also cannot cancel scheduled jobs via REST.
- Root cause: Sentinel reservation is checked only inside `PlatformJobOwnership` rather than rejected at actor extraction/validation, and `CancelJob` was not wired into `Application`/`Service.Api`.
- How verified: Inspected `BackgroundJobTenants.cs`, `PlatformJobOwnership.cs`, `ActorClaims.cs`, `JobEndpoints.cs`, `HangfireBackgroundJobScheduler.cs`, and tech spec §3.
- Runtime validation: Static only.

### [F-016] Unvalidated RateLimiting:PermitLimit, mismatched local dev URLs, and minor UI error message inconsistency
- Category: Operations and Delivery
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:189-205`; `src/WorkflowManager.UI.Web/Program.cs:19`; `src/WorkflowManager.Service.Api/Properties/launchSettings.json:8`; `src/WorkflowManager.Service.Api/appsettings.Development.json:11`; `src/WorkflowManager.UI.Web/Properties/launchSettings.json:8`; `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor:385,444`
- Observed fact: `RateLimiting:PermitLimit` is read per request without startup validation (`<= 0` throws `ArgumentException` at runtime); `UI.Web/Program.cs` defaults `WorkflowManager:BaseAddress` to `http://localhost:5050` while `Service.Api/launchSettings.json` binds `http://localhost:5052`; `Admin.razor:444` displays `failure.Message` rather than `failure.Error.Message`.
- Impact: Invalid `PermitLimit` config crashes API requests at runtime; running API and UI locally via `dotnet run` fails to connect without manual URL overrides.
- Root cause: Missing startup options validation and unaligned local development defaults.
- How verified: Inspected `ApiServiceCollectionExtensions.cs`, `UI.Web/Program.cs`, `launchSettings.json`, `appsettings.Development.json`, and `Admin.razor`.
- Runtime validation: Static only.

### [F-017] Integration test attributes probe localhost:5432 at xUnit discovery time, preventing isolated unit runs in those assemblies
- Category: Test Suite Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `tests/WorkflowManager.Infrastructure.Tests/PostgresFactAttribute.cs:7-30`; `tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs:73-91`; `tests/WorkflowManager.Service.Api.Tests/PostgresFactAttribute.cs:9-54`; `tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:73-83`; Phase 0 `docker ps` showing running `workflow-manager-postgres` on port `5432`
- Observed fact: `[PostgresFact]` and `[PostgresHangfireFact]` evaluate `PostgresDatabase.IsReachable()` in their attribute constructors during xUnit test discovery, attempting an Npgsql connection to `localhost:5432` with fallback credentials when `ConnectionStrings__WorkflowManager` is unset and exposing `TestDatabase.EnsureReady()` database creation/migration/truncation.
- Impact: Non-DB unit tests inside `Infrastructure.Tests` and `Service.Api.Tests` cannot be executed via `--filter` without triggering discovery-time connections to a live local PostgreSQL instance.
- Root cause: Mixing non-DB unit tests with `[PostgresFact]` integration tests in the same assemblies and running reachability checks inside `FactAttribute` constructors.
- How verified: Inspected `PostgresFactAttribute.cs` and `TestDatabase.cs` in both test projects.
- Runtime validation: Static only (`Infrastructure.Tests` and `Service.Api.Tests` marked `NOT RUN`).

### [F-018] Cross-transaction split-brain between UnitOfWork and Elsa DbContexts on post-engine commit failure
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Approvals/ApproveTask.cs:107-115`; `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs:152-186`; `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs:85-91`; `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs:106-138`; `tests/WorkflowManager.Service.Api.Tests/SplitBrainVerificationTests.cs`
- Observed fact: Handlers flush platform mutations into an open `UnitOfWork` transaction, drive Elsa (`AdvanceAsync`/`ResumeAsync`), reconcile outcomes, and only then commit `UnitOfWork` in `UnitOfWorkBehavior` without `RequestCompensation`.
- Impact: If `UnitOfWork.CommitAsync` fails after Elsa executes `RunInstanceAsync` (e.g., transient PostgreSQL disconnect or timeout), `UnitOfWork` rolls back platform state while Elsa's own tables keep the advanced/completed workflow state. The platform then waits for a decision that was never written, while the engine has already run the workflow to its end: a later approval drives an engine instance that is over, and the clients of the tenant are told a wrong state.
- Root cause: Elsa 3.5 commits to its own persistence context independently of `WorkflowManagerDbContext`, and the compensation mechanism (`RequestCompensation`) has no compensation registered for a request that drives the engine after the start.
- How verified: Inspected `ApproveTask.cs`, `AdvanceWorkflowStep.cs`, `ResumeWorkflow.cs`, `UnitOfWork.cs`, and `ElsaWorkflowEngineAdapter.cs`; then ran a fault-injection test (`T-025`).
- Runtime validation: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`). The test decorates the scoped `IUnitOfWork` of the host: `FlushAsync` passes through, `CommitAsync` throws once, after `ElsaWorkflowEngineAdapter.ResumeAsync` has run. The decision of the gate answered `500 UnexpectedError`, and the state of the two schemas afterwards was:

  | Row | State after the failed commit | Expected without the fault |
  |---|---|---|
  | `workflow_mgr.workflow_instances.Status` | `WaitingForApproval` | `Completed` |
  | `workflow_mgr.approval_tasks.Status` | `Pending` | `Approved` |
  | `"Elsa"."WorkflowInstances".Status` / `SubStatus` | `Finished` / `Finished` | `Finished` / `Finished` |

  Before the decision the engine's instance was `Running` (created, not started), so the engine was moved by the failing request itself: the split-brain is produced by the platform's own rollback and not by an earlier run. Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~SplitBrainVerificationTests"` → **Passed** (1/1).
- Planned remedy (implemented since - the task `T-028`, the story `WM-78`): the engine must not be driven inside the platform's transaction. Two shapes were open - (a) a compensation that undoes the engine's advance when the commit is refused, the way `StartWorkflow` already undoes the engine's workflow, or (b) an outbox-driven execution, where the platform writes its decision and lets a job drive the engine after the commit. Option (b) removes the cross-transaction window entirely and is the shape the specification's outbox already describes.
- Shape chosen (2026-12-20): **(b), commit-then-drive.** The request commits the decision of the platform first and drives Elsa afterwards; a drive that fails leaves the platform committed and is retried by a job. The remedy is a story of its own.
- Remedy (implemented - `WM-78`): the drive of the engine is never inside the transaction of the platform. The five handlers that drive the engine (`ApproveTask`, `RejectTask`, `AdvanceWorkflowStep`, `ResumeWorkflow`, `CancelWorkflow`) ask the coordinator (`EngineDriveCoordinator`), and the coordinator does it in this order: it reads the state of the engine, records the drive that is pending on the instance, writes the row and **commits the decision of the platform**, and only then drives Elsa. The outcome of the engine is written and committed on its own. A drive that fails does not undo the decision - the platform stays committed, the drive stays open, and the request answers with the state the platform committed. The drive is recorded with the decision (the column `PendingDrive`, a `jsonb`), so a job finds it even when the request that asked for it is gone; it carries the moment the engine's workflow was last written before the drive, so the job tells a drive that never happened from a drive whose outcome was never written. The job `engine.sync` (`EngineSyncJobHandler`, a job of the platform that the tenants may not schedule) closes the gap: it drives the engine again when the engine did not move, it writes the outcome of the engine when it did, and it closes the drive when the engine has no workflow for the instance.
- Runtime validation of the remedy: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`). The fault injection of `T-025` was inverted: the commit of the request succeeds and the **drive** of the engine fails (the adapter of the host is wrapped by a decorator that refuses to run what the platform asks for). The decision of the gate was answered `200 OK`, the gate was `Approved` in the platform's own tables, the instance carried an open drive, and the engine's workflow was still waiting (`Running`). The engine was repaired and the job `engine.sync` was run: the drive was closed, the engine's workflow was `Finished` / `Finished`, and the platform's row was `Completed`.

  | Row | After the failed drive | After the job of the platform |
  |---|---|---|
  | `workflow_mgr.approval_tasks.Status` | `Approved` | `Approved` |
  | `workflow_mgr.workflow_instances.PendingDrive` | the drive of the engine | empty |
  | `workflow_mgr.workflow_instances.Status` | `Running` | `Completed` |
  | `"Elsa"."WorkflowInstances".Status` / `SubStatus` | `Running` (waiting) | `Finished` / `Finished` |

  The other direction was verified as well: a commit that is refused now happens **before** the engine is driven, so the two schemas stay together - the platform waits for the decision that was never written and the engine waits for the platform. The test of `T-025` (`SplitBrainVerificationTests`) was inverted with it. Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~EngineDriveTests|FullyQualifiedName~SplitBrainVerificationTests"` → **Passed** (2/2).

### [F-019] Serilog PostgreSQL sink auto-table creation and unbounded log table growth in production
- Category: Operations and Delivery
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs:49-57`; `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:109`; `src/WorkflowManager.Service.Api/Hosting/PlatformJobsRegistrationHostedService.cs:117-119`; runtime probe against the disposable PostgreSQL of `T-001` (host port `5444`), and a read-only inspection of the live local stack (`workflow-manager-postgres`, port `5432`)
- Observed fact: `ObservabilitySetup` configures `WriteTo.PostgreSQL(..., needAutoCreateTable: true)` targeting `workflow_mgr.logs`, and no EF migration or cleanup job manages that table. The sink creates the table itself (`CREATE TABLE IF NOT EXISTS "workflow_mgr"."logs"`) and never creates the schema.
- Impact: two defects in one. (1) **Every diagnostic log is lost, silently, for a least-privilege deployment.** The sink's create-table statement needs `CREATE` on the schema `workflow_mgr`; a role that holds only `USAGE` and DML on the tables - the posture the least-privilege doctrine asks for - cannot satisfy it, and the failure is swallowed by the sink: the host starts, serves requests and reports nothing, and every log event is dropped. The platform looks healthy while it has no diagnostic trail at all. (2) **The table grows without bound.** The live stack holds 648,812 rows and 812 MB in a plain, unpartitioned table after three days of operation, and none of the three platform jobs (`outbox.dispatch`, `sla.check`, `approval.expiry`) touches it.
- Root cause: the DDL and the lifecycle of the log table are left to the sink's auto-creation, which makes `CREATE` on the schema a runtime requirement of the platform's log role and leaves the retention to nobody.
- How verified: inspected `ObservabilitySetup.cs`, the job registration of the host and `Persistence/Migrations/`; then ran the real API host against a disposable PostgreSQL with the logs connection string pointing at a least-privilege role, and a throwaway probe of the sink with Serilog's `SelfLog` enabled.
- Runtime validation: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`), on the database `wms_logs_probe` that the host migrated itself. The role `app_rw` was created with `USAGE` on `workflow_mgr` and `SELECT`/`INSERT`/`UPDATE`/`DELETE` on its tables, and **without** `CREATE` on the schema and without `CREATE` on the database.

  | Run | Role for the logs connection string | Table after the run | Rows written | What the sink reported |
  |---|---|---|---|---|
  | Least privilege, table missing | `app_rw` | not created | 0 | `42501 permission denied for schema workflow_mgr` |
  | Least privilege, table present and `INSERT` granted | `app_rw` | present | 0 | `42501 permission denied for schema workflow_mgr` |
  | Owner (control) | `workflow_manager` | created by the sink | 3 per run | no error |

  The host itself was unaffected in every run: it started, migrated, served and shut down normally, and the error was visible **only** through Serilog's `SelfLog`, which the platform does not enable. The second row of the table is the sharp edge: even with the table already there and `INSERT` granted, the sink still issues its create-table statement on every start, so a least-privilege role can never write to the sink - not even for a table that exists.
- Remedy (implemented - `WM-77`): (a) **the platform owns the table.** `workflow_mgr.logs` is created by the platform - by its own EF migration (`20261220161429_AddDiagnosticLogTable`) and by a startup provisioner (`DiagnosticLogTableProvisioner`) that brings the schema and the table up on the connection of the logs, so a deployment whose log role may not create anything still finds the table there - and the sink runs with `needAutoCreateTable: false`, so the log role needs `USAGE` on the schema and `INSERT` on the table and nothing more. A table that is already there is left alone, so a deployment that keeps its own shape keeps it. (b) **the table has a retention.** The job `logs.retention` (`LogRetentionJobHandler`) removes the logs that are older than a window of days - fourteen by default, a minimum of one - and the host schedules it every day at three in the morning (`Jobs:LogRetentionCron`, `Observability:LogRetentionDays`). The store of the logs is a port of the core (`IDiagnosticLogStore`), so the job does not know how the table is written. (c) **a failure of the sink is not silent any more:** Serilog's own `SelfLog` is enabled on the error stream of the process, so a sink that cannot write is a line in the log of the container.
- Runtime validation of the remedy: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`), on the database `wms_logs_probe2` that the host migrated and provisioned itself. The role `app_rw` was created with `USAGE` on `workflow_mgr` and `INSERT` on `workflow_mgr.logs` only - **without** `CREATE` on the schema and without `CREATE` on the database. The host was started twice against that database: the first run as the owner (the table is brought up), the second run with the connection string of the logs pointing at `app_rw`.

  | Run | Role for the logs connection string | Table after the run | Rows written | What the sink reported |
  |---|---|---|---|---|
  | Owner (the table is brought up) | `workflow_manager` | present, the shape of the sink | 134 | no error |
  | Least privilege, table present, `INSERT` granted | `app_rw` | present, untouched | 197 (134 + 63 of the run) | **no error** - zero `42501` in the log of the host |

  The role is still refused the creation of a table (`ERROR: permission denied for schema workflow_mgr`), which is the point: the platform no longer asks for it. The first run of the proof wrote nothing through the sink because the harness granted the privileges without `-i` and the statements never reached the server; the grants were the harness, not the platform.


---

### [F-020] The log connection of the deployment and of the tests is not the connection the host writes to
- Category: Operations and Delivery
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:59`; `src/WorkflowManager.Service.Api/appsettings.json:4-5`; `src/WorkflowManager.Service.Api/appsettings.Development.json:4-5`; `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs`; the run `50650662694` of the workflow `build` (PR #148), which failed with 92 of the 122 API tests
- Observed fact: the connection of the logs was read as `configuration.GetConnectionString("WorkflowManagerLogs") ?? connectionString`. An **empty** value is not absent, and the configuration of the platform ships an empty value (`appsettings.json`); the host of the API therefore tried to open an empty connection string and could not start. The host of the tests took the connection of the configuration of the development, which names the database of the live stack (`localhost:5432`, `change-me-local-only`): the tests wrote their logs into the trail of a stack the tests do not own, and the CI - whose password is `ci-only-password` - saw a host that could not start at all.
- Impact: a deployment that names no database for the logs does not start at all; the tests of the API fill the log table of the live stack; and the release that carried the remedy of `F-019` was red on the CI (92 of the 122 API tests failed with `28P01: password authentication failed for user "workflow_manager"`).
- Root cause: the connection of the logs was resolved with a null check instead of a check for a value that can be used, and the host of the tests named the data of the platform but not its trail.
- How verified: read the run `50650662694` of the workflow `build`; then reproduced it locally - the configuration of the development was given a password that does not authenticate (the CI's situation), and the API suite failed with the very same error; the same configuration with the fix in place passes the whole suite.
- Remedy (implemented - `WM-79`): an empty name is no name - `DiagnosticLogConnection.Resolve` falls back to the connection of the platform when the deployment names no database for the logs, so a host never fails to start over the empty value the configuration ships. The host of the tests names the database of the tests (`ConnectionStrings:WorkflowManagerLogs`), so the tests write their trail into the database they own and not into the one of a stack they do not. The CI names the database of the logs as well, the way the compose stack does.
- Runtime validation of the remedy: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`). With the configuration of the development given a password that does not authenticate, the whole API suite passes (124 tests), and the log table of the live stack does not grow any more - the rows land in `workflow_manager_api_test.workflow_mgr.logs` (8,209 rows) instead. Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test -c Release` → **Passed** (504 tests, 0 failed).

---

### [F-021] The round that drives the engine again repairs a drive that the request that asked for it is still working on
- Category: Concurrency and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Workflows/EngineDriveCoordinator.cs`; `src/WorkflowManager.Application/Jobs/EngineSyncJobHandler.cs`; `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs`; the run `50656527047` of the workflow `build` (master, PR #156), which failed with 1 of the 124 API tests
- Observed fact: the platform commits its decision **and** the record of the open drive before it drives the engine (`EngineDriveCoordinator.DriveAsync`), so the drive is visible to the round of the job `engine.sync` (every 30 seconds by default) while the request is still driving the engine. The round cannot tell a drive that was abandoned from a drive that is in flight: it repairs both. The round drives the engine again - the step of the engine runs twice - and it writes the row of the workflow, so the request that owns the row loses the race and answers with a `409` although its decision was committed. The host of the tests scheduled the round with the cron of the deployment (`*/30 * * * * *`) instead of the cron that never fires, so the round ran against the tables of the tests while the tests worked on them; the recurring job was read out of the storage of the scheduler of the test database with `Cron = */30 * * * * *` and a `LastExecution` that advanced every 30 seconds.
- Impact: a workflow whose drive outlives the round is driven twice by the engine, and the request that asked for it answers with a conflict although its decision is a fact. On the CI the round of the test host broke the mobile surface with a `409` (`MobileSurfaceTests.The_queue_holds_the_gate_and_the_decision_ends_the_workflow`).
- Root cause: the record of an open drive carries no lease - nothing says that the request that asked for it may still be working on it - and the host of the tests left the round of the engine on the cron of the deployment.
- How verified: read the run `50656527047`; reproduced it locally (the round of the test host on the cron of the deployment and a window of zero): the API suite failed three times out of three with the very same kind of conflict; with the round idle and the window in place the whole suite passes (three consecutive runs).
- Remedy (implemented - `WM-82`): the round leaves a drive that was asked for a moment ago to the request that asked for it - a drive has to be open for `Jobs:EngineSyncMinimumDriveAgeSeconds` (two minutes by default) before the round repairs it, and a deployment may set the window itself. The host of the tests schedules the round with the cron that never fires, like the other jobs of the platform.
- Runtime validation of the remedy: **Executed** against the disposable PostgreSQL of `T-001` (`Host=localhost;Port=5444`). The whole suite passes: 508 tests passed, 0 failed (96 Core, 15 Contracts, 129 Application, 9 ArchTests, 22 UI.Web, 126 Service.Api, 111 Infrastructure); the API suite was run three times in a row without a conflict. `codecheck .` reports 0 findings and `dotnet format --verify-no-changes --no-restore` exits 0.

---

## Unverified Hypotheses

_None: every finding of this assessment (F-001 … F-021) has been confirmed by inspection or by a runtime probe._

---

## Secret Review Scope and Limitations

- **Scope inspected:** Root manifests, `.env.example`, `docker-compose*.yml`, Dockerfiles, `appsettings*.json`, `launchSettings.json`, and all inspected C# / Razor files in `src/` and read `tests/`.
- **Observed placeholder credentials (not reproduced):** `src/WorkflowManager.Service.Api/appsettings.Development.json:4-5` contains a local-only PostgreSQL placeholder connection string (`Service.Api/Dockerfile:32` removes this file from production images). Test fixtures (`tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs:85`, `tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:77`, `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs:54`, `tests/WorkflowManager.Service.Api.Tests/AuthenticationConfigurationTests.cs:15`) and `.env.example` contain local-only placeholder keys/passwords. No real production secrets were observed in inspected tracked files.
- **Limitations:** Git-ignored `.env` was excluded by policy (hashed only, contents never read). Git commit history, compiled `bin/`/`obj/` binaries, `docs/archive/**`, and unread files in `Core`/`Infrastructure`/`Client.Contracts`/`tests` were not scanned for secrets. Every possible secret cannot be ruled out.
