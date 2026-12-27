# WorkflowManagerService — Architectural & Code Audit (rev4)

## Phase 0: Baseline Discovery and Environment Introspection

### Audit Context & Constraints
- **Primary goal:** `none` (general production readiness, maintainability, security, correctness, performance, and operational audit of `HEAD` after rev3 remediations `T-001`–`T-030` / PRs #144–#159)
- **Hard constraints:** `none`
- **Prioritized / excluded areas:** `none` (`docs/archive/**` excluded as prior audit history; `.env` hashed only and never read)
- **Dependencies installed locally:** Confirmed available in local NuGet/build cache (`--no-restore` succeeded); no restore or installation performed
- **Network access:** `no` (`DOTNET_CLI_TELEMETRY_OPTOUT=1` enforced on .NET CLI invocations)
- **Permitted network destinations and transmitted data:** `none`
- **Per-command time limit:** 10 minutes (`timeout --kill-after=10s 600s`)

### Command Provenance & Execution Baseline

| Gate / Suite | Exact Redacted Command | Provenance | Working Directory | Status | Exit Code | Duration | Warnings / Counts | Notes & Limitations |
|---|---|---|---|---|---|---|---|---|
| Solution Release Build | `DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 timeout --kill-after=10s 600s dotnet build WorkflowManager.slnx --configuration Release --no-restore` | Observed (`.github/workflows/ci.yml:60`) | `.` | `PASS` | `0` | 5.14s (wall 5,287 ms) | 0 warnings, 0 errors | Builds all 13 projects (`TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest`). |
| Formatting / Style Check | `DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 timeout --kill-after=10s 600s dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` | Observed (`.github/workflows/ci.yml:57`) | `.` | `PASS` | `0` | wall 5,751 ms | 0 formatting diffs reported | Printed `Required references did not load... Run dotnet restore prior to formatting` (26 lines), so semantic analyzer pass was incomplete under offline `--no-restore`. |
| Architecture Tests | `DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 timeout --kill-after=10s 600s dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore --verbosity minimal` | Derived (subset of `.github/workflows/ci.yml:63`) | `.` | `PASS` | `0` | runner 230 ms (wall 909 ms) | Total: 9, Passed: 9, Failed: 0, Skipped: 0 | Pure in-memory architecture rule tests. |
| Core Domain Tests | `... dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-build --no-restore --verbosity minimal` | Derived | `.` | `PASS` | `0` | runner 35 ms (wall 663 ms) | Total: 96, Passed: 96, Failed: 0, Skipped: 0 | Pure domain unit tests. |
| Application Tests | `... dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-build --no-restore --verbosity minimal` | Derived | `.` | `PASS` | `0` | runner 82 ms (wall 729 ms) | Total: 129, Passed: 129, Failed: 0, Skipped: 0 | In-memory fakes/stubs; no DB or network. |
| Client Contracts Tests | `... dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --configuration Release --no-build --no-restore --verbosity minimal` | Derived | `.` | `PASS` | `0` | runner 54 ms (wall 715 ms) | Total: 15, Passed: 15, Failed: 0, Skipped: 0 | Mock `HttpMessageHandler`; no network. |
| UI Web Tests | `... dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-build --no-restore --verbosity minimal` | Derived | `.` | `PASS` | `0` | runner 439 ms (wall 1,931 ms) | Total: 22, Passed: 22, Failed: 0, Skipped: 0 | bUnit + `WebApplicationFactory` tests. |
| Mechanical Quality Gate (`codecheck`) | `timeout --kill-after=10s 600s codecheck .` | Observed (`AGENTS.md` / global policy) | `.` | `INCOMPLETE` | Not reported (cancelled) | ~120s before cancel | 0 bytes written to log | Cancelled after ~2 minutes with no output; never counted as a pass. |
| Infrastructure Integration Tests | `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `NOT RUN` | Not reported | Not reported | Not reported | Live `workflow-manager-postgres` stack is running on port `5432` alongside `workflow-manager-api` (`8090`) and `workflow-manager-ui` (`8091`); executing DB tests against shared/live state violates Invariant 5. |
| Service API Integration Tests | `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore` | Derived | `.` | `NOT RUN` | Not reported | Not reported | Not reported | Same blocker as Infrastructure Integration Tests (live local stack on `5432`). |
| Container Config / Image Build | `docker compose config --quiet` / `docker build ...` | Observed (`.github/workflows/ci.yml:68-74`) | `.` | `NOT RUN` | Not reported | Not reported | Not reported | `docker build` requires network/cache and writes images outside approved disposable output locations; static inspection completed. |

### Coverage Ledger

- **Audit date & timezone:** `2026-12-21T12:31:11+04:00` (`+04:00`)
- **Commit SHA & branch:** `e1cffa36e596a8582247b8b0a7aedbfce1dc3c16` (`develop`)
- **Invocation directory & repository root:** `/home/fekry/Projects/WorkflowManagerService`
- **Initial working-tree caveats:** Prior to capturing the rev4 baseline, the user explicitly authorized archiving the pre-existing rev3 reports (`docs/01_assessment.md`, `docs/02_recommendations.md`, `docs/03_tasks.md`) into `docs/archive/rev3-2026-12-20/` (`mv -n`). All tracked non-report files matched `HEAD`; `.env` (git-ignored) was hashed only and never read.
- **Preservation-check scope & limitations:** SHA-256 baseline captured for 465 paths (all tracked non-report files + archived rev3 reports + `.env`) in private temp dir `/tmp/wm-audit-rev4-YacKbq/`. Compiled `bin/` and `obj/` directories are git-ignored disposable build outputs.
- **Submodule & nested-repository scope:** None (`.gitmodules` absent).
- **Observed tool versions:** `.NET SDK 10.0.301` (`8.0.422`, `9.0.315`, `10.0.301` installed), `git version 2.53.0`, `Docker version 29.10.2, build 57d3ebd`.
- **Approved disposable output locations:** `src/**/bin/`, `src/**/obj/`, `tests/**/bin/`, `tests/**/obj/`, and private temp dir `/tmp/wm-audit-rev4-YacKbq/`.
- **Generated artifacts created/changed by commands:** Release build outputs under `src/**/bin/Release/net10.0/` and `tests/**/bin/Release/net10.0/` (git-ignored).
- **Findings basis:** Committed repository content at `e1cffa36e596a8582247b8b0a7aedbfce1dc3c16`.
- **External evidence sources & transmitted data:** None (fully offline audit).

#### Directory / Module Coverage Table

| Path / Module | Coverage Status | Notes |
|---|---|---|
| Root manifests, CI & Docker (`global.json`, `Directory.Build.props`, `Directory.Packages.props`, `WorkflowManager.slnx`, `.github/workflows/ci.yml`, `docker-compose*.yml`, `.editorconfig`, `src/*/Dockerfile`) | `Fully read` | All in-scope configuration, build, and container files inspected. |
| `src/WorkflowManager.Application/Jobs/**` | `Fully read` | `EngineSyncJobHandler.cs`, `LogRetentionJobHandler.cs`, `CancelJob.cs`, `PlatformJobs.cs`, `JobItemScopeFactory.cs`, `WorkflowJobNames.cs`, `SlaCheckJobHandler.cs`, `ApprovalExpiryJobHandler.cs`. |
| `src/WorkflowManager.Application/Workflows/**` | `Skimmed` | `EngineDriveCoordinator.cs`, `EngineOutcomeReconciler.cs`, `AdvanceWorkflowStep.cs`, `ResumeWorkflow.cs`, `CancelWorkflow.cs`, `StartWorkflow.cs` fully read; remaining query/definition handlers not re-read line-by-line. |
| `src/WorkflowManager.Application/Behaviors/**` & `Requests/**` & `Approvals/**` & `Security/**` | `Skimmed` | `AuditBehavior.cs`, `UnitOfWorkBehavior.cs`, `RequestContext.cs`, `ApproveTask.cs`, `RejectTask.cs`, `AclAuthorizationService.cs`, `SyncUserIdentity.cs`, `ApplicationServiceCollectionExtensions.cs` fully read. |
| `src/WorkflowManager.Core/**` | `Skimmed` | `WorkflowInstance.cs`, `PendingEngineDrive.cs`, `PermissionEvaluator.cs` fully read; remaining entities/value objects not re-read line-by-line. |
| `src/WorkflowManager.Infrastructure/Engines/**` | `Skimmed` | `ElsaWorkflowEngineAdapter.cs`, `HangfireBackgroundJobScheduler.cs` fully read. |
| `src/WorkflowManager.Infrastructure/Persistence/**` | `Skimmed` | `WorkflowRepository.cs`, `UnitOfWork.cs`, `OutboxDispatcher.cs`, `AclRepository.cs`, `UserGroupRepository.cs`, `AuditWriter.cs`, `DatabaseMigrator.cs`, `PendingDriveJson.cs`, `WorkflowConfigurations.cs` fully read; EF `Migrations/` excluded as generated code. |
| `src/WorkflowManager.Infrastructure/Observability/**`, `Integrations/**`, `Security/**` | `Fully read` | `DiagnosticLogConnection.cs`, `DiagnosticLogTableProvisioner.cs`, `PostgresDiagnosticLogStore.cs`, `ObservabilitySetup.cs`, `LogRedaction.cs`, `AiManagerClient.cs`, `OidcIdentityMapper.cs`, `InfrastructureServiceCollectionExtensions.cs`. |
| `src/WorkflowManager.Service.Api/**` | `Skimmed` | `Program.cs`, `ApiServiceCollectionExtensions.cs`, `ApiApplicationBuilderExtensions.cs`, `ActorClaims.cs`, `PlatformOperatorPolicy.cs`, `PlatformJobsRegistrationHostedService.cs`, `WorkflowHub.cs`, `HubOutboxPublisher.cs`, `ExceptionHandlingMiddleware.cs`, `ActorContextMiddleware.cs`, `PostgresHealthCheck.cs`, `JobEndpoints.cs`, `WorkflowInstanceEndpoints.cs`, `WorkflowDefinitionEndpoints.cs`, `ApprovalEndpoints.cs`, `UserGroupEndpoints.cs`, `MobileEndpoints.cs` fully read. |
| `src/WorkflowManager.Client.Contracts/**` | `Skimmed` | `WorkflowManagerClient.cs` fully read; DTO/event files not re-read line-by-line. |
| `src/WorkflowManager.UI.Web/**` | `Skimmed` | `Program.cs`, `CircuitTokenHandoff.cs`, `BearerTokenHandler.cs`, `WorkflowHubConnection.cs`, `Definitions.razor`, `App.razor`, `Routes.razor` fully read; `wwwroot/lib/**` excluded as vendored assets. |
| `tests/**` | `Not inspected` | Executed unit/arch/contract/UI suites; test source files not line-reviewed in rev4. |
| `docs/archive/**` | `Excluded by scope` | Prior audit revisions (`rev1`, `rev2`, `rev3`). |
| `.env` | `Excluded by scope` | Git-ignored secret file (hashed only, contents never read). |

### Executive Summary

This rev4 audit evaluates `WorkflowManagerService` at `HEAD` `e1cffa36e596a8582247b8b0a7aedbfce1dc3c16` (`develop`), following the merge of all rev3 remediation stories (`T-001`–`T-030`). Offline Release build (`0` warnings, `0` errors), formatting check (exit `0`), and all five non-database test suites (`271` total tests: `9` ArchTests, `96` Core, `129` Application, `15` Client.Contracts, `22` UI.Web) passed. Database-backed integration suites (`Infrastructure.Tests`, `Service.Api.Tests`) and container builds were `NOT RUN` due to the live PostgreSQL stack on port `5432` and offline constraints; `codecheck` was `INCOMPLETE` (cancelled after ~2 minutes with no output). Static inspection confirms 10 actionable findings (1 High, 6 Medium, 3 Low) and 1 unverified hypothesis, led by `ApprovalExpiryJobHandler` bypassing `EngineDriveCoordinator` on post-commit Elsa cancellation (`F-001`), silent overwrite/loss of open `PendingDrive` records (`F-002`, `F-003`), two gaps in Serilog redaction (`F-004`, `F-005`), and unindexed/misordered `engine.sync` polling (`F-006`). No Critical vulnerabilities or secrets were observed within the inspected scope.

---

## Phase 1: Comprehensive Assessment

### 1. System Overview

`WorkflowManagerService` is a standalone workflow, approval-gate, ACL/RBAC, background-job, and auditing platform designed for consumption by upper domain systems (REST + SignalR + typed `WorkflowManagerClient`) and paired with an external AI Manager service over HTTP (`IAiManagerClient`). It runs Elsa Workflows 3.5.3 as an embedded execution engine, Hangfire (`Hangfire.PostgreSql`) for recurring and tenant-owned background jobs, PostgreSQL 16 (schema `workflow_mgr`) via EF Core 10, an ASP.NET Core Minimal API + SignalR host (`Service.Api`), and a Blazor Interactive Server + MudBlazor operator portal (`UI.Web`).

### 2. Architecture and Topology

The solution enforces Clean Architecture via `WorkflowManager.ArchTests` (9/9 passing): `Core` carries zero NuGet dependencies, `Application` depends only on DI and logging abstractions, `Client.Contracts` is standalone and transport-neutral, and `UI.Web` communicates exclusively through `Client.Contracts` over HTTP/SignalR.

#### System Context & Containers

```mermaid
flowchart LR
  User["Operator / Mobile Client"] --> UI["UI.Web (Blazor + MudBlazor)"]
  User --> API["Service.Api (Minimal API + SignalR)"]
  UI -->|"HTTP + Bearer / SignalR"| API
  API --> App["Application Pipeline (Audit -> CorrId -> Validate -> Authz -> UoW)"]
  App --> Core["Core Domain & Ports"]
  App --> Infra["Infrastructure"]
  Infra --> PG["PostgreSQL 16 (workflow_mgr + Elsa + Hangfire)"]
  Infra --> Elsa["Elsa Workflows 3.5.3"]
  Infra --> HF["Hangfire 1.8.25 / PostgreSql 1.21.1"]
  Infra --> AI["AI Manager (HTTP, external)"]
```

#### Critical Inspected Module: Post-Commit Engine Drive & Reconciliation (`EngineDriveCoordinator` / `EngineSyncJobHandler`)

```mermaid
flowchart TD
  Handler["Approve / Reject / Cancel / Advance / Resume"] --> Coord["EngineDriveCoordinator.DriveAsync"]
  Expiry["ApprovalExpiryJobHandler.ExpireAsync"] -.->|"bypasses coordinator (F-001)"| ElsaCancel["engine.CancelAsync"]
  Coord --> GetState["engine.GetStateAsync"]
  GetState --> Record["instance.RecordPendingDrive (overwrites if open: F-002)"]
  Record --> Commit1["SaveInstanceAsync + FlushAsync + CommitAsync"]
  Commit1 --> Drive["engine.Advance / Resume / Cancel"]
  Drive -->|"ok"| Clear["ClearPendingDrive + ApplyAsync + CommitAsync"]
  Drive -->|"fail/false"| Open["Leave PendingDrive open"]
  Open --> SyncJob["EngineSyncJobHandler (every 30s, CreatedAtUtc order: F-006)"]
  SyncJob -->|"age >= 120s"| Repair["EngineDriveCoordinator.RepairAsync"]
```

### 3. Technology Stack and Dependencies

All package versions are centrally managed in `Directory.Packages.props` with `CentralPackageTransitivePinningEnabled=true`, targeting `net10.0` (SDK `10.0.301`):
- **Engine:** Elsa `3.5.3` (`Core`, `Runtime`, `Management`, `EntityFrameworkCore.PostgreSql`), `DistributedLock.Postgres` `1.3.2`.
- **Jobs:** `Hangfire.PostgreSql` `1.21.1`, `Hangfire.AspNetCore` `1.8.25`, `Hangfire.Core` `1.8.25`.
- **Persistence:** EF Core `10.0.16`, `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4`.
- **API / UI:** ASP.NET Core `10.0.16` (JwtBearer, OpenIdConnect, SignalR.Client, OpenApi), `MudBlazor` `9.16.0`.
- **Observability:** `Serilog.AspNetCore` `10.0.0`, `Serilog.Sinks.PostgreSQL` `2.3.0`, OpenTelemetry `1.21.0`/`1.22.0`.
- **Transitive security pins present:** `Snappier` `1.3.3`, `Microsoft.Bcl.Cryptography` `10.0.16`, `Microsoft.Extensions.Validation` `10.0.16`, `System.Text.Json` `10.0.16`, `AngleSharp` `1.5.0`.
- **Advisory / maintenance check:** `Not assessed` (offline audit; no external advisory feed queried).

### 4. Code Quality and Structural Integrity

Overall structure is notably clean, well-commented on *why*, and consistent with Clean Architecture. Only minor hygiene drift was found (`F-010`): a dead `tenantId` parameter in `WorkflowManagerClient.ListDefinitionsAsync`, a stale Elsa comment in `InfrastructureServiceCollectionExtensions`, duplicated DTO mapping in `WorkflowDefinitionEndpoints`, and direct `DateTimeOffset.UtcNow` usage in `MobileEndpoints`.

### 5. Correctness and Reliability

The post-commit engine-drive pattern introduced in rev3 (`EngineDriveCoordinator` + `EngineSyncJobHandler`) is sound in design, and all five interactive handlers (`ApproveTask`, `RejectTask`, `CancelWorkflow`, `AdvanceWorkflowStep`, `ResumeWorkflow`) route through it. However:
- `ApprovalExpiryJobHandler` still calls `engine.CancelAsync` directly after `unitOfWork.CommitAsync` without `EngineDriveCoordinator` (`F-001`).
- `WorkflowInstance.RecordPendingDrive` overwrites any existing open `PendingDrive` (`F-002`).
- `PendingDriveJson.FromColumn` swallows `JsonException` and returns `null`, making corrupted pending drives invisible to `engine.sync` (`F-003`).
- `LogRetentionJobHandler.ReadRetentionDays` has no upper bound before calling `AddDays(-days)` (`F-008`).

### 6. Security and Data Integrity

Authentication, tenant isolation (`ActorClaims.TenantOf` rejects `__platform__`), `TenantOwnershipGuard`, `WorkflowHub` authorization, `PlatformOperatorPolicy`, `ExceptionHandlingMiddleware` error-message suppression, `OidcIdentityMapper`, `AuditBehavior`, and `HangfireBackgroundJobScheduler` tenant ownership are all consistently implemented. Two concrete defects were found in `LogRedaction.cs`:
- `SensitivePropertyEnricher.Mask` omits key-based redaction for `DictionaryValue` entries (`F-004`).
- `SensitiveDataRedactionPolicy` omits `_depth` tracking for dictionaries and sequences, risking `StackOverflowException` on cyclic structures (`F-005`).

### 7. Performance and Scalability

Two statically identified risks were found (no runtime benchmarks were measured):
- `WorkflowRepository.ListWithPendingDriveAsync` orders by `instance.CreatedAtUtc` instead of `RequestedAtUtc` and has no partial index on `PendingDrive IS NOT NULL` (`F-006`).
- `PostgresDiagnosticLogStore.RemoveOlderThanAsync` issues a single unbounded `DELETE` statement (`F-007`).

### 8. Test Suite Reliability

All five offline suites passed cleanly (`271/271`, `0` skipped): `ArchTests` (9/9), `Core.Tests` (96/96), `Application.Tests` (129/129), `Client.Contracts.Tests` (15/15), `UI.Web.Tests` (22/22). Integration suites (`Infrastructure.Tests`, `Service.Api.Tests`) were `NOT RUN` to protect the live local PostgreSQL stack on port `5432`. No test flakiness was observed.

### 9. Operations and Delivery

CI (`.github/workflows/ci.yml`) pins actions by SHA, pins `postgres:16-alpine` by digest, and gates format, build, test, compose config, and image builds. Dockerfiles pin base images by digest, remove `appsettings.Development.json`, and run as `USER 1000`. Three small ops gaps were found (`F-009`): `ForwardedHeaders:KnownProxies` (`Service.Api`) vs `Forwarded:KnownProxies` (`UI.Web` / `docker-compose.yml`), unconditional `app.UseHttpsRedirection()` in `UI.Web/Program.cs`, and missing `HEALTHCHECK` in `UI.Web/Dockerfile`.

### 10. Documentation and Specification Alignment

`InfrastructureServiceCollectionExtensions.cs:76-80` still states Elsa is "not wired yet" despite being wired in `Service.Api`. `PendingDriveJson.cs:31-33` incorrectly claims returning `null` on `JsonException` causes `engine.sync` to drive the engine again (it actually hides the row). Both are tracked under `F-010` and `F-003`.

---

## Confirmed Findings

### [F-001] `ApprovalExpiryJobHandler` bypasses `EngineDriveCoordinator`, risking orphaned Elsa workflows on cancel failure
- Category: Correctness and Reliability
- Severity: High
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs:130-139`
- Observed fact: `ExpireAsync` commits the gate expiration and `instance.Fail(...)` at line 137, then invokes `await engine.CancelAsync(instance, reason, cancellationToken)` directly at line 139 without recording a `PendingEngineDrive.Stop(...)` or handling failure. By contrast, `ApproveTask.cs:107`, `RejectTask.cs:116`, `CancelWorkflow.cs:118`, `AdvanceWorkflowStep.cs:185,234`, and `ResumeWorkflow.cs:88` all route through `EngineDriveCoordinator.DriveAsync`.
- Impact: If `engine.CancelAsync` returns `false` or throws after the commit, the Elsa workflow stays alive permanently because `engine.sync` has no open `PendingDrive` record to retry. A thrown exception also propagates into `ExecuteAsync`'s `AggregateException` even though the DB mutation already committed.
- Root cause: `ApprovalExpiryJobHandler` was not migrated to `EngineDriveCoordinator` when post-commit engine drives were introduced in `T-028`.
- How verified: Full read of `ApprovalExpiryJobHandler.cs`, `EngineDriveCoordinator.cs`, `ApproveTask.cs`, `RejectTask.cs`, `CancelWorkflow.cs`, `AdvanceWorkflowStep.cs`, and `ResumeWorkflow.cs`.
- Runtime validation: Static only

### [F-002] `WorkflowInstance.RecordPendingDrive` silently overwrites an already-open `PendingDrive`
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Core/Workflows/WorkflowInstance.cs:103-108`; `src/WorkflowManager.Application/Workflows/EngineDriveCoordinator.cs:53-68`
- Observed fact: `RecordPendingDrive(PendingEngineDrive drive)` unconditionally executes `PendingDrive = drive;`. `EngineDriveCoordinator.DriveAsync` calls `RecordPendingDrive` without checking whether `instance.PendingDrive` is already non-null.
- Impact: When an earlier engine drive failed and remains open (awaiting `engine.sync`), a subsequent request (`Advance`, `Resume`, or `Cancel`) silently discards the earlier drive record and its `EngineUpdatedAtUtc` baseline, potentially leaving the engine out of sync with the platform's step/signal history.
- Root cause: `WorkflowInstance` models `PendingDrive` as a single nullable property with no guard against overwriting an active drive.
- How verified: Full read of `WorkflowInstance.cs`, `PendingEngineDrive.cs`, and `EngineDriveCoordinator.cs`.
- Runtime validation: Static only

### [F-003] `PendingDriveJson.FromColumn` silently swallows `JsonException` and returns `null`
- Category: Correctness and Reliability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Mappings/PendingDriveJson.cs:35-50`; `src/WorkflowManager.Application/Jobs/EngineSyncJobHandler.cs:76-81`
- Observed fact: `FromColumn` catches `JsonException` and returns `null` without logging. Its doc comment states "the job drives the engine again", but `EngineSyncJobHandler` skips any instance where `instance.PendingDrive is null` (lines 78-81).
- Impact: A malformed or schema-drifted `PendingDrive` JSON column silently drops the pending drive from reconciliation forever with zero diagnostic visibility.
- Root cause: Broad silent `catch (JsonException) { return null; }` masking deserialization failure.
- How verified: Full read of `PendingDriveJson.cs` and `EngineSyncJobHandler.cs`.
- Runtime validation: Static only

### [F-004] `SensitivePropertyEnricher.Mask` omits key-based redaction for `DictionaryValue` entries
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs:255-270`
- Observed fact: In `SensitivePropertyEnricher.Mask`, `StructureValue` checks `LogRedaction.IsSensitive(property.Name)` (lines 258-263), whereas `DictionaryValue` (lines 265-270) copies `element.Key` unchanged and calls `Mask(element.Value)` without checking `LogRedaction.IsSensitive(element.Key.Value?.ToString() ?? string.Empty)`.
- Impact: Any `DictionaryValue` that reaches `SensitivePropertyEnricher` directly (for example when `SensitiveDataRedactionPolicy` hits `MaxDepth` or is bypassed) emits values for sensitive keys such as `password`, `token`, `secret`, or `apikey` unmasked into console and PostgreSQL logs.
- Root cause: Missing key check in the `DictionaryValue` arm of the pattern-matching switch.
- How verified: Full read of `LogRedaction.cs`.
- Runtime validation: Static only

### [F-005] `SensitiveDataRedactionPolicy` does not track recursion depth for dictionaries or sequences
- Category: Security and Data Integrity
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs:100-170,189-220`
- Observed fact: `_depth >= MaxDepth` is checked at line 100, but `_depth++` and `_depth--` appear only inside `RedactObject` (lines 189, 219). Neither `RedactDictionary` (lines 136-156) nor `RedactSequence` (lines 158-170) increments or decrements `_depth`.
- Impact: Logging a cyclic or deeply nested dictionary/list bypasses `MaxDepth = 8` and can trigger an unrecoverable `StackOverflowException` in the host process.
- Root cause: Depth accounting omitted from two of the three recursive destructuring helpers.
- How verified: Full read of `LogRedaction.cs`.
- Runtime validation: Static only

### [F-006] `ListWithPendingDriveAsync` orders by `CreatedAtUtc` and lacks an index on `PendingDrive`
- Category: Performance and Scalability
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs:150-165`; `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs:46-53`
- Observed fact: `ListWithPendingDriveAsync` comments "The oldest drive comes first", but queries `Where(instance => instance.PendingDrive != null).OrderBy(instance => instance.CreatedAtUtc).Take(batchSize)`. `WorkflowInstanceEntityConfiguration` defines no index covering `PendingDrive` (not even a partial index `WHERE "PendingDrive" IS NOT NULL`).
- Impact: Every 30-second `engine.sync` run performs a sequential scan on `workflow_instances` as table size grows. If the oldest `batchSize` (100) instances hold in-flight or perpetually failing drives, newer stuck drives beyond row 100 can be starved.
- Root cause: `RequestedAtUtc` lives inside an unindexed `jsonb` column, so the query fell back to ordering by `CreatedAtUtc` without an index.
- How verified: Full read of `WorkflowRepository.cs` and `WorkflowConfigurations.cs`.
- Runtime validation: Static only

### [F-007] `PostgresDiagnosticLogStore.RemoveOlderThanAsync` executes a single unbounded `DELETE`
- Category: Performance and Scalability
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Infrastructure/Observability/PostgresDiagnosticLogStore.cs:17-36`
- Observed fact: `RemoveOlderThanAsync` executes `DELETE FROM workflow_mgr.logs WHERE "timestamp" < @cutoff;` in a single statement with no batch limit.
- Impact: If the retention job lags behind or log volume spikes, deleting all expired rows in one transaction causes long-lived row locks, WAL spikes, and table bloat.
- Root cause: Unbatched cleanup query.
- How verified: Full read of `PostgresDiagnosticLogStore.cs`.
- Runtime validation: Static only

### [F-008] `LogRetentionJobHandler.ReadRetentionDays` lacks an upper bound
- Category: Correctness and Reliability
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Application/Jobs/LogRetentionJobHandler.cs:34-36,54-63`
- Observed fact: `ReadRetentionDays` applies `Math.Max(days, MinimumRetentionDays)` with no maximum bound before `clock.UtcNow.AddDays(-days)`.
- Impact: A misconfigured `Observability:LogRetentionDays` or job payload value larger than the representable `DateTimeOffset` range causes `AddDays(-days)` to throw `ArgumentOutOfRangeException` on every scheduled run.
- Root cause: Missing upper-bound clamp when parsing `retentionDays`.
- How verified: Full read of `LogRetentionJobHandler.cs`.
- Runtime validation: Static only

### [F-009] Reverse-proxy configuration drift, unconditional HTTPS redirection in `UI.Web`, and missing `UI.Web` container `HEALTHCHECK`
- Category: Operations and Delivery
- Severity: Medium
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs:133`; `src/WorkflowManager.UI.Web/Program.cs:97,120`; `docker-compose.yml:26-84`; `src/WorkflowManager.UI.Web/Dockerfile:1-33`
- Observed fact: `Service.Api` reads `ForwardedHeaders:KnownProxies` (not passed in `docker-compose.yml`), whereas `UI.Web` reads `Forwarded:KnownProxies` (passed at `docker-compose.yml:77`). `UI.Web/Program.cs:120` calls `app.UseHttpsRedirection()` unconditionally (unlike `Service.Api/Hosting/ApiApplicationBuilderExtensions.cs:31-35`, which guards it with `if (!app.Environment.IsDevelopment())`). `UI.Web/Dockerfile` defines no `HEALTHCHECK`, unlike `Service.Api/Dockerfile:39-40`.
- Impact: Deploying `Service.Api` behind a TLS-terminating reverse proxy via `docker-compose.yml` ignores `FORWARDED_KNOWN_PROXY` because the key is neither passed nor named consistently. `UI.Web` emits HTTPS-redirect warnings or redirects in HTTP-only Production stacks and lacks container health supervision.
- Root cause: Independent configuration of the two hosts and compose file without a shared convention.
- How verified: Full read of `ApiServiceCollectionExtensions.cs`, `ApiApplicationBuilderExtensions.cs`, `UI.Web/Program.cs`, `docker-compose.yml`, and both Dockerfiles.
- Runtime validation: Static only

### [F-010] Minor code, API, and comment hygiene drift
- Category: Code Quality and Structural Integrity
- Severity: Low
- Confidence: High
- Status: Confirmed
- Evidence: `src/WorkflowManager.Client.Contracts/WorkflowManagerClient.cs:58-66`; `src/WorkflowManager.Infrastructure/InfrastructureServiceCollectionExtensions.cs:76-80`; `src/WorkflowManager.Service.Api/Endpoints/WorkflowDefinitionEndpoints.cs:19-31,102-113`; `src/WorkflowManager.Service.Api/Endpoints/MobileEndpoints.cs:43`
- Observed fact:
  1. `WorkflowManagerClient.ListDefinitionsAsync(string tenantId, ...)` requires and sends `?tenantId=...` even though `WorkflowDefinitionEndpoints.MapGet` ignores the query parameter and reads `actor.TenantOf()`.
  2. `InfrastructureServiceCollectionExtensions.cs:76-80` carries a stale comment saying Elsa is "not wired yet".
  3. `WorkflowDefinitionEndpoints.cs` defines `ToDto(...)` (lines 19-31) but duplicates the same mapping inline inside `MapGet` (lines 102-113).
  4. `MobileEndpoints.cs:43` calls `DateTimeOffset.UtcNow` directly instead of injected `IClock`.
- Impact: Minor maintainability friction, misleading documentation, and non-deterministic clock read in the mobile approvals endpoint.
- Root cause: Incremental edits across stories without cleanup.
- How verified: Full read of all four files.
- Runtime validation: Static only

---

## Unverified Hypotheses

### [F-011] `AclRepository.ResolveParentResourceAsync` queries parent IDs without filtering by `TenantId`
- Category: Security and Data Integrity
- Severity: Low
- Confidence: Low → Confirmed
- Status: **Verified and closed by `T-006`** (the walk is scoped to the tenant of the caller; the regression test `The_scope_chain_of_a_caller_never_walks_into_the_resources_of_another_tenant` fails without the scoping)
- Evidence: `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs:139-192` (the walk, now scoped), `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (the regression test), `docs/03_tasks.md` (`T-006`)
- Observed fact: `ResolveParentResourceAsync` looked up `ApprovalTasks` and `WorkflowInstances` by `id` only, without filtering `TenantId`. The `LoadAsync` call (line 195) does filter `acl.TenantId == tenantId`, so no list of another tenant was ever *returned* — but the id of the foreign instance or definition was part of the chain, and a list of the tenant of the caller that names such a resource (a stale write, a restored backup or a hand-made id) **was** consulted.
- Impact: Confirmed, Low. The chain of a tenant could name the parents of a resource of another tenant; the lists of another tenant were never read, and the handlers that use the chain guard the tenant of the resource they load.
- Root cause: `tenantId` was passed to `ResolveResourceChainAsync` but not forwarded to `ResolveParentResourceAsync`.
- How verified: A PostgreSQL integration test against the disposable instance of `T-001`: the chain of the tenant of the caller holds its own tenant list and nothing else, and the chain of the tenant that owns the gate still walks gate → instance → definition → tenant. With the scoping reverted the same test fails (three lists instead of one).
- Runtime validation: Executed against the disposable PostgreSQL of `T-001` (host port `5444`).

---

## Secret Review Scope and Limitations

- **Scope inspected:** Root manifests (`global.json`, `Directory.Build.props`, `Directory.Packages.props`, `WorkflowManager.slnx`), `.github/workflows/ci.yml`, `docker-compose.yml`, `docker-compose.override.yml`, both Dockerfiles, and all `src/` files listed as `Fully read` or `Skimmed` in the Coverage Ledger.
- **Observed findings:** No production secrets were observed in inspected tracked files. `docker-compose.override.yml:11` contains a local-development fallback signing key placeholder (not reproduced; `ApiServiceCollectionExtensions.cs:84-88` refuses symmetric signing keys outside `Development`).
- **Limitations:** Git-ignored `.env` was excluded (hashed only, contents never read). Git history, compiled `bin/`/`obj/` outputs, `docs/archive/**`, `wwwroot/lib/**`, `tests/**`, and unread `src/` files were not scanned for secrets. Complete absence of secrets cannot be claimed.
