# WorkflowManagerService — Phase 3 Atomic Implementation Backlog

> **Status:** Complete and validated against `docs/01_assessment.md` and `docs/02_recommendations.md`.
> **Scope:** Converts all Planned recommendations (`R-001`–`R-019`) from `docs/02_recommendations.md` into sequenced, PR-ready atomic tasks, plus Baseline Enablement (`T-001`), Characterization (`T-004`, `T-016`), and Hypothesis Verification (`T-022`, `T-035`). Deferred recommendation `R-020` is excluded.
> **Baseline Preservation Rule:** Every task must preserve the passing offline baseline (`dotnet build WorkflowManager.slnx --no-restore` with 0 warnings/errors and all 5 unit/component/architecture test suites passing: `126/126`). PostgreSQL-backed suites (`Infrastructure.Tests`, `Service.Api.Tests`) were `NOT RUN` during audit and must be enabled and verified via `T-001`.

---

## Implementation Status

**Branches:** `feature/WM-60` (issue `WM-60`, milestone 1), `feature/WM-61` (issue `WM-61`,
milestone 2), `feature/WM-63` (issue `WM-63`, milestone 3), `feature/WM-62` (issue `WM-62`,
milestone 4) and `feature/WM-64` (issue `WM-64`, the last of the backlog) — every one of them
forked from `develop` and merged back into it behind the gate of the suite and of `codecheck`.

### Milestone 1 — complete (T-001 … T-015)

| Task | State | Evidence |
|---|---|---|
| `T-001` | done | A disposable `postgres:16-alpine` on port 5433 ran the two PostgreSQL-backed suites: `Infrastructure.Tests` 52/52 and `Service.Api.Tests` 59/59 at the time of the task. The suites use their own databases (`workflow_manager_infrastructure_test`, `workflow_manager_api_test`); the database of the running stack (`workflow_manager`) is never touched. |
| `T-002` | done | Every NetArchTest rule now asks for its result and asserts it; the guard was proved to fail on a deliberately wrong rule. `Microsoft.AspNetCore` is forbidden in `Core` and `Application`. |
| `T-003` | done | `FakeAiManagerClient.Reset()` runs with `ResetPlatformTables()`; the smoke test publishes a definition of the other tenant and proves it is not in the answer. |
| `T-004` | done | `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` — 8 characterization tests. |
| `T-005` | done | `SaveAccessControlListHandler` loads the list by scope and refuses an id of another tenant, scope or resource. |
| `T-006` | done | The tenant-scoped ports carry the tenant; the repositories filter in SQL. |
| `T-007` | done | `TenantOwnershipGuard` is called by every handler that loads an aggregate. |
| `T-008` | done | `ApprovalAssigneePolicy` answers for approving, rejecting and delegating alike (assignee or effective group member). |
| `T-009` | done | A deployment that carries the symmetric key, or names no identity provider, refuses to start. |
| `T-010` | done | The development token is read in development only, and the token of the user comes first. |
| `T-011` | done | The access token is carried from the request into the circuit; the portal signs in and out through the identity provider. |
| `T-012` | done | The hub asks `Workflow.Instance.Read` before it joins the group of the tenant; `?access_token=` is read for the path of the hub. |
| `T-013` | done | The evaluator groups the platform chain by scope and the domain chain by resource; an empty tenant is refused; the registry validates the permission keys. |
| `T-014` | done | The chain is resolved through the resource (gate → instance → definition → tenant); the table of the tenant is no longer scanned per request. |
| `T-015` | done | The definition of the engine carries the tenant with its key; the lock of the engine is held in PostgreSQL (`DistributedLock.Postgres` 1.3.2). |

### Milestone 2 — complete (T-016 … T-026)

**Branch:** `feature/WM-61` (YouTrack issue `WM-61`).

| Task | State | Evidence |
|---|---|---|
| `T-016` | done | The write of a request is one transaction: `UnitOfWork` opens it itself (`IDbContextTransaction`), commits it, and rolls it back when the request did not go through. The unit of work is disposed by the scope, so a request that failed leaves no row behind — `Infrastructure.Tests/RepositoryIntegrationTests.cs` proves it. |
| `T-017` | done | `RequestCompensation` undoes the work that was done outside the transaction, and it undoes it in the reverse order (the last compensation first). `Clear()` forgets the compensations of a request that committed, so a scope that serves more than one request does not run them twice. |
| `T-018` | done | The row of the gate and the row of the workflow carry a token (`RowVersion`, an `int` with `IsConcurrencyToken()`); a write that lost the race against another request changes no row and is refused with a conflict. The write of a request that drives the engine happens **before** the engine is driven (`FlushAsync`), so a request that lost the race never drives a workflow another request has already moved on. Migration `20261218143807_AddApprovalTaskRowVersion`. |
| `T-019` | done | The outbox claims its messages with `FOR UPDATE SKIP LOCKED`, so two dispatchers never carry the same message out; a message whose publisher fails stays pending, its attempts are counted, its reason is kept in 2048 characters, and a message that failed five times is given up on as `Failed` instead of blocking the messages behind it. One round carries out at most 500 messages. |
| `T-020` | done | The rounds of the scheduler end one item at a time: the expiry of a gate and the check of the service level commit every item on its own, so one gate that cannot be expired does not stop the gates behind it, and the round reports the failures at its end (`AggregateException`). The batches are bounded (500). |
| `T-021` | done | The sync of the identity writes the roles of the request, prunes the groups the user was taken out of and the roles that were taken away, and reads the groups of the tenant **once** (`ListGroupsAsync` is called once per sync). The membership of a group of another tenant is not pruned. The sync is audited, and the record says how much was written and not what. A record of the trail carries the id it was written with when it is read back (`AuditEvent.Restore`). A refusal is still a refusal when the trail cannot be written: the failure of the record travels with it. |
| `T-022` | done — the finding is **confirmed** | `.Destructure.ByTransforming<object>(...)` never sees a `Dictionary<string, object>`: Serilog builds the value of a dictionary on its own. The password of the payload reached the log in plain text. The proof is in `Infrastructure.Tests/LogRedactionTests.cs` — the test fails against the transformation of the platform alone. |
| `T-023` | done | A policy of Serilog (`SensitiveDataRedactionPolicy`) and an enricher (`SensitivePropertyEnricher`) mask the sensitive values of a payload — a record, a dictionary, a nested value — and the values that are logged on their own. The middleware maps the exceptions the platform raises on purpose: a resource that is not there is a `404`, a state that forbids the request is a `409`, and an `InvalidOperationException` nobody expected is a `500` whose message says nothing about the internals. A failure after the answer has begun is not answered twice: the request is not written again and the failure is left to the host. Tests: `Infrastructure.Tests/LogRedactionTests.cs` (7), `Service.Api.Tests/ExceptionHandlingTests.cs` (9) — the last one fails without the guard. |
| `T-024` | done | The address, the time the platform may wait and the key the AI Manager is called with come from the configuration of the deployment (`AiManager__*`, `.env.example`, `docker-compose.yml`). An answer that is not an evaluation is reported as a failure of the request, and the platform does not carry what the other service answered. |
| `T-025` | done | The live channel joins the groups of the caller again when it comes back, is kept only once it is up, hands out the list of the events as a snapshot and skips an event it cannot read. It is started by the layout, so a page that was opened directly hears the events as well. The editor of the access control keeps the inheritance of the list it read and says when the platform refuses to read it; an entry that was added and not saved is taken away on its own. The client reads an answer that is not the shape of the error, and the pages say when the platform could not be reached. Tests: `Client.Contracts.Tests` (14), `UI.Web.Tests` (13) — the two new ones fail without the fix. |
| `T-026` | done | The correlation id of a request is refused when it is empty, too long or holds a control character: it ends up in a log line and in a column of a row. The headers of the proxy are read before the redirect to HTTPS, and only for the proxies the deployment names (`Forwarded:KnownProxies`). |

### Milestone 3 — complete (T-027 … T-029)

**Branch:** `feature/WM-63` (YouTrack issue `WM-63`) and `feature/WM-64` (issue `WM-64`, for `T-029`).

| Task | State | Evidence |
|---|---|---|
| `T-027` | done | The domain state machine holds its invariants: `Start` needs a draft, `Resume` needs a suspended or waiting workflow, `AdvanceTo`/`RecordCheckpoint` need a running one, `RequestApproval` refuses a gate that is not pending, `ApplyEngineOutcome` ignores a reason of whitespace, `Cancel` records when the workflow ended, an instance of a definition that is not active is refused and a definition with a service level that is not positive is refused. The decision and the expiry of a gate take the tenant and the correlation, so `ApprovalDecidedEvent` carries them; a gate that waited for its deadline cannot be handed on, and a gate cannot be expired before its deadline or without one. `Core.Tests` 76/76 (59 before the task, 17 new tests). |
| `T-028` | done | `ScheduleJobRequest.Validate()` permits an immediate one-off enqueue and refuses a negative delay and an empty tenant; the handler asks for a recurring job only when the cron expression is not whitespace. `HangfireBackgroundJobScheduler.CancelAsync` removes a recurring job by its id when the id is not the id of a job. `WorkflowJob.Execute` takes the token of the worker and forwards it, and the overload with two arguments stays for the jobs that were queued before the change. `Infrastructure.Tests` 64/64 (56 before the task, 8 new tests); `JobsApiTests` proves the immediate enqueue and the refusal of a negative delay through the API. |
| `T-029` | done | The stray files are gone (`Program.cs` at the root, the empty `WorkflowJobEntryPoint.cs`, `UnitTest1.cs`, the dead `NavMenu.razor` and its style); the packages the API does not use are gone (`OpenIdConnect`, `OpenApi`). The health check asks the database `SELECT 1` and not only whether the connection opens. The scheduler maps the state of a job that is being worked on, and the storage is registered once. The step of the workflow is the platform's own: the context of the caller cannot take its place. The repositories of the identity and of the access control look in the change tracker before they ask the database, so a row that was added in the same unit of work is not added twice. The dispatcher of the outbox asks the clock of the platform, and the tools of the database ask for the connection string of the deployment instead of guessing one. The engine host does not dispose the contexts of its scope, and the activator of the platform is given back when a test that set it is done. **The API suite skips cleanly when PostgreSQL is not reachable**: 77 of its 101 tests are skipped and none fails (measured with the container stopped). |

> **Note — the flakiness of the API suite is gone.** The suite shared one PostgreSQL database
> with the hosts of its test classes, and the recurring jobs of those hosts ran against the same
> database in the middle of a test, emptying the rows another test had just granted. The jobs of
> the host are disabled in `ApiFactory` and the outbox is dispatched by the test itself
> (`ApiFactory.DispatchOutboxAsync()`), and the grant of a permission is written in one statement
> (`ApiTestData`). Five runs of the suite in a row were green (68/68 at the time; 101/101 now).

### Milestone 4 — complete (T-030 … T-035)

**Branch:** `feature/WM-62` (YouTrack issue `WM-62`) and `feature/WM-64` (issue `WM-64`, for `T-031`).

| Task | State | Evidence |
|---|---|---|
| `T-030` | done | The page of a list lives in one place (`Core/Abstractions/PageRequest.cs`): a page number below one is the first page, a page size outside the bounds is brought inside them, and the offset is computed in 64 bits. The definitions, the gates (in one query, with the groups of the user), the groups, the instances, the checkpoints, the trail and the invocations of the AI Manager are read a page at a time from the store. The endpoints take the page as a query parameter, and a parameter that the query does not carry (`scope`, `correlationId`) is answered with a structured `ApiError`. Tests: `Core.Tests/PageRequestTests.cs`, `Application.Tests/PaginationTests.cs`, `Infrastructure.Tests/RepositoryIntegrationTests.cs` (the gates are read with **one** command), `Service.Api.Tests/PaginationApiTests.cs`. |
| `T-031` | done | Two indexes were added to the model and applied by the migration `20261218155815_AddCompositeQueryIndexes`: `IX_outbox_messages_TenantId_MessageType_OccurredAtUtc` (the records of the AI Manager are read by the tenant, by the kind of the message and by the moment they happened) and `IX_approval_tasks_Status_ExpiresAtUtc` (the gates that waited for their deadline are read by their state and by the deadline they carry). Both are in the schema `workflow_mgr` of the migrated database. |
| `T-032` | done | `DatabaseMigrator.MigrateAllAsync` takes a PostgreSQL advisory lock (`pg_advisory_lock`) on a connection of its own and gives it back in a `finally`; the replica that does not have it waits. The recurring jobs of the platform are scheduled by `PlatformJobsRegistrationHostedService` (a `BackgroundService` that tries again with a growing pause until every job is scheduled). Tests: `Infrastructure.Tests/DatabaseMigratorTests.cs`, `Service.Api.Tests/PlatformJobsTests.cs`. |
| `T-033` | done | The health check of the image asks the service over HTTP whether it is ready (`dotnet WorkflowManager.Service.Api.dll --healthcheck` → `GET /health/ready`); the base images are pinned to `10.0.301`/`10.0.3`; `.env` and `.env.*` are left out of the build context (`.env.example` is kept); the development credentials of the local stack moved to `docker-compose.override.yml`; the actions of the workflow are pinned to their commits, the workflow builds the images and applies the schema of the platform. Tests: `Service.Api.Tests/HealthProbeTests.cs`, `Service.Api.Tests/ReadinessTests.cs`; the image was built and the container reported `healthy`. |
| `T-034` | done | The traces and the metrics carry `service.name`; an OTLP endpoint that already ends with `/v1/traces` (or `/v1/metrics`) is not given the path twice; the logs are flushed when the host shuts down (`Log.CloseAndFlush()`); the documents of the mobile surface and of the specification match the transport and the routes that are implemented. Tests: `Infrastructure.Tests/ObservabilityTests.cs` (6), `Service.Api.Tests/ApiSmokeTests.cs` (the handshake of the hub is a POST). |
| `T-035` | done — defect confirmed and fixed | The finding `[F-044]` is **confirmed**: with `X-Forwarded-Proto: https` and `X-Forwarded-Host: portal.example.com`, the challenge of the identity provider carried `redirect_uri=http://localhost/signin-oidc` (the scheme of the container and its address), and the portal answered the client with a redirect to https although the client was already on https. The portal now believes the proxy (`UseForwardedHeaders()`, the proxies of the deployment named in `Forwarded:KnownProxies`), and the challenge carries `redirect_uri=https://portal.example.com/signin-oidc`. Tests: `UI.Web.Tests/ProxyForwardingTests.cs` (2) — both fail without the fix. |

> **Note — the workflow of the CI is on GitHub and green.** The token of this host was given the
> `workflow` scope, the branch `feature/WM-62-ci-workflow` was pushed and merged (PR #123), and the
> runs on `develop` and `master` pass. Three defects that only a fresh database shows were fixed on
> the way: the test of the scheduling of the host waited for the cron of the default and not for the
> cron the test host schedules (`WM-65`), the clicks of the console could hit the handler of a
> render tree that is gone (`WM-66`), and the engine lock tests connected to a database that they
> did not create (`WM-67`).


### Decisions taken (2026-12-18)

| Question | Decision |
|---|---|
| Isolated PostgreSQL for the baseline | A disposable `postgres:16-alpine` container on port 5433, separate from the database of the running stack. |
| `DistributedLock.Postgres` | Approved and added (1.3.2); it replaces `DistributedLock.Filesystem`. |
| Who may delegate a gate | The assignee or a member of the assigned group. No administrative override. |
| `R-020` (`StepExecution`, `CancelJob`, User/Group CRUD) | Deferred until the hardening is complete. |
| The page of a list (`T-030`) | A page number below 1 is the first page and a page size outside the bounds is brought inside them — the platform clamps the page instead of refusing the request, and the answer says which page it was. The maximum page size is 200 (`PageRequest.MaxPageSize`), and the contract of the page says the same. |
| The migrations of several replicas (`T-032`) | The lock is a PostgreSQL advisory lock on a connection of its own, and it covers the migrations of the platform **and** of the engine (`MigrateAllAsync`). |
| The local stack and the deployment (`T-033`) | The deployment is `docker-compose.yml` alone; the local stack of a developer is `docker-compose.yml` together with `docker-compose.override.yml`, which compose reads on its own. The symmetric key and the development token live in the overlay only. |

---

## Task Index

| ID | Type | Milestone | Findings / Recommendations | Prerequisites | Protects | Size |
|---|---|---|---|---|---|---|
| `T-001` | Baseline Enablement | M1 | N/A (baseline `NOT RUN` suites) | None | N/A | S |
| `T-002` | Implementation | M1 | `F-021`, `R-014` | None | N/A | S |
| `T-003` | Implementation | M1 | `F-022, F-036`, `R-014` | `T-001` | N/A | S |
| `T-004` | Characterization | M1 | `F-001, F-002, F-010, F-024`, `R-001` | None | `T-005, T-006, T-007` | S |
| `T-005` | Implementation | M1 | `F-001, F-010`, `R-001` | `T-004` | N/A | S |
| `T-006` | Implementation | M1 | `F-002, F-024`, `R-001` | `T-004` | N/A | M |
| `T-007` | Implementation | M1 | `F-002`, `R-001` | `T-006` | N/A | M |
| `T-008` | Implementation | M1 | `F-003`, `R-002` | `T-007` | N/A | S |
| `T-009` | Implementation | M1 | `F-004, F-008`, `R-003` | None | N/A | M |
| `T-010` | Implementation | M1 | `F-005`, `R-004` | None | N/A | S |
| `T-011` | Implementation | M1 | `F-006`, `R-004` | `T-010` | N/A | M |
| `T-012` | Implementation | M1 | `F-007`, `R-005` | `T-009` | N/A | M |
| `T-013` | Implementation | M1 | `F-009, F-038`, `R-006` | `T-003` | N/A | M |
| `T-014` | Implementation | M1 | `F-009`, `R-006` | `T-013` | N/A | M |
| `T-015` | Implementation | M1 | `F-011, F-012`, `R-007` | `T-001` | N/A | M |
| `T-016` | Characterization | M2 | `F-013, F-025, F-027`, `R-008` | `T-001` | `T-017, T-018` | S |
| `T-017` | Implementation | M2 | `F-013, F-027`, `R-008` | `T-016` | N/A | M |
| `T-018` | Implementation | M2 | `F-025, F-027`, `R-008` | `T-016` | N/A | M |
| `T-019` | Implementation | M2 | `F-014`, `R-009` | `T-001` | N/A | M |
| `T-020` | Implementation | M2 | `F-015`, `R-009` | `T-017` | N/A | S |
| `T-021` | Implementation | M2 | `F-016, F-026`, `R-010` | `T-006` | N/A | M |
| `T-022` | Verification | M2 | `F-043`, N/A — evidence gathering only | None | N/A | S |
| `T-023` | Implementation | M2 | `F-017, F-030`, `R-011` | `T-022` | N/A | M |
| `T-024` | Implementation | M2 | `F-018`, `R-012` | None | N/A | M |
| `T-025` | Implementation | M2 | `F-019, F-020, F-035`, `R-013` | `T-011` | N/A | M |
| `T-026` | Implementation | M2 | `F-031`, `R-003` | `T-009` | N/A | M |
| `T-027` | Implementation | M3 | `F-023`, `R-015` | `T-008` | N/A | M |
| `T-028` | Implementation | M3 | `F-028`, `R-016` | `T-001` | N/A | S |
| `T-029` | Implementation | M3 | `F-036, F-039, F-040, F-042`, `R-014, R-019` | `T-003, T-023` | N/A | M |
| `T-030` | Implementation | M4 | `F-029`, `R-017` | `T-006` | N/A | M |
| `T-031` | Implementation | M4 | `F-029`, `R-017` | `T-018` | N/A | S |
| `T-032` | Implementation | M4 | `F-032`, `R-018` | `T-001` | N/A | M |
| `T-033` | Implementation | M4 | `F-033, F-041`, `R-018` | `T-009, T-010` | N/A | M |
| `T-034` | Implementation | M4 | `F-034, F-037`, `R-018, R-019` | `T-012` | N/A | S |
| `T-035` | Verification | M4 | `F-044`, N/A — evidence gathering only | `T-011` | N/A | S |

---

## Milestone 1: Baseline, Safety Net & Urgent Fixes

### [T-001] Establish isolated PostgreSQL test baseline for Infrastructure and Service.Api suites
- Task Type: Baseline Enablement
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: N/A — baseline enablement for `NOT RUN` suites (`WorkflowManager.Infrastructure.Tests`, `WorkflowManager.Service.Api.Tests`) documented in `docs/01_assessment.md` Phase 0
- Protects: N/A
- Objective: Verify that `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` execute against a dedicated disposable PostgreSQL 16 instance and record observed baseline pass/fail counts.
- Files Affected:
  - None — execution-only baseline verification against disposable PostgreSQL container.
- Implementation Steps:
  1. Start an isolated PostgreSQL 16 container (e.g., dedicated port/volume) with `ConnectionStrings__WorkflowManager` pointing strictly to that disposable instance.
  2. Run `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` and record test counts and any pre-existing failure identities (noting `[F-022]` order sensitivity in `AiEvaluationStepTests`).
- Tests Added/Updated:
  - None — baseline execution only.
- Acceptance Criteria:
  - [ ] Both PostgreSQL-backed test assemblies execute against an isolated disposable database and baseline counts/failure identities are recorded.
  - [ ] Offline build and unit test gates remain passing (`126/126`).
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --no-build && dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --no-build`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `NOT RUN` during audit (local DB isolation could not be established); must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance configured via `ConnectionStrings__WorkflowManager`.
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Observed (`.github/workflows/ci.yml:41`)
    - Audit execution: Not executed
    - Verification status: `NOT RUN` during audit; 5 offline suites passed `126/126`.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Zero repository file changes; creates disposable test databases on the targeted Postgres instance.
  - Rollback: Stop and remove the disposable PostgreSQL container/volume.
- Size: S
- Estimate Assumptions: 0 LOC, ~0.5h setup and execution.

### [T-002] Fix silent no-op NetArchTest assertions and add `Microsoft.AspNetCore` boundary check
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-021`, `R-014`
- Protects: N/A
- Objective: Make every NetArchTest fluent rule in `ArchitectureTests.cs` execute `.GetResult()` and assert `.IsSuccessful`, and forbid `Microsoft.AspNetCore` references in `Core` and `Application`.
- Files Affected:
  - `tests/WorkflowManager.ArchTests/ArchitectureTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add a helper `AssertRule(ConditionList rule)` that calls `var result = rule.GetResult(); Assert.True(result.IsSuccessful, ...)` listing `result.FailingTypeNames`.
  2. Wrap all `Types.InAssembly(...).Should()...` calls at lines 36–46, 57–65, and 76 with `AssertRule(...)`.
  3. Add `"Microsoft.AspNetCore"` to `AssertNoAssemblyReference` calls for `Core` (line 49) and `Application` (line 68).
- Tests Added/Updated:
  - `tests/WorkflowManager.ArchTests/ArchitectureTests.cs` (updated existing 6 rules to enforce NetArchTest assertions).
- Acceptance Criteria:
  - [ ] All NetArchTest rules invoke `.GetResult()` and assert `.IsSuccessful`.
  - [ ] `Core` and `Application` fail `ArchTests` if `Microsoft.AspNetCore` is referenced.
  - [ ] `dotnet build` (`0` warnings) and `WorkflowManager.ArchTests` (`9/9`) pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj`
    - Provenance: Observed (`AGENTS.md`)
    - Audit execution: Executed (baseline `9/9` passed before change)
    - Verification status: Must be re-executed after implementation to confirm active assertions pass.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (baseline `PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Test project only; enforces existing documented architecture rules.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~35 changed LOC, ~0.5h.

### [T-003] Reset mutable `FakeAiManagerClient` and fix weak `ApiSmokeTests` and `PermissionEvaluatorTests` assertions
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-022, F-036`, `R-014`
- Protects: N/A
- Objective: Eliminate order-dependent failures in `AiEvaluationStepTests`, seed multi-tenant data in `ApiSmokeTests` tenant isolation check, and fix `PermissionEvaluatorTests.Parent_scope_is_ignored_when_the_child_does_not_inherit` so it fails if inheritance is not stopped.
- Files Affected:
  - `tests/WorkflowManager.Service.Api.Tests/FakeAiManagerClient.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/AiEvaluationStepTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/ApiSmokeTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/PermissionEvaluatorTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `Reset()` on `FakeAiManagerClient` restoring default succeeding `Answer` and clearing `Requests`; invoke it in `AiEvaluationStepTests.InitializeAsync`.
  2. In `ApiSmokeTests.The_tenant_of_the_token_wins_over_the_one_in_the_request`, seed a definition for `tenant-other` before querying and assert that `tenant-other`'s definition is not returned.
  3. In `PermissionEvaluatorTests.Parent_scope_is_ignored_when_the_child_does_not_inherit`, set `Deny` on parent and `Allow` on leaf with `InheritanceMode.Explicit` and assert `decision.IsAllowed == true`.
- Tests Added/Updated:
  - Updated `AiEvaluationStepTests.cs`, `ApiSmokeTests.cs`, `PermissionEvaluatorTests.cs`.
- Acceptance Criteria:
  - [ ] `AiEvaluationStepTests` passes regardless of test execution order.
  - [ ] `ApiSmokeTests` proves `tenant-other` rows are excluded from caller's query.
  - [ ] `PermissionEvaluatorTests` proves `Explicit` leaf `Allow` is not overridden by parent `Deny`.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --filter "FullyQualifiedName~AiEvaluationStepTests|FullyQualifiedName~ApiSmokeTests"`
    - Provenance: Derived
    - Audit execution: `Core.Tests` executed (`53/53` baseline); `Service.Api.Tests` `NOT RUN`
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL instance for `Service.Api.Tests`.
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx`
    - Provenance: Observed (`.github/workflows/ci.yml:41`)
    - Audit execution: 5 offline suites passed (`126/126`); 2 Postgres suites `NOT RUN`
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL instance.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Test projects only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~55 changed LOC, ~1h.

### [T-004] Add cross-tenant IDOR characterization tests for ACLs, handlers, and repositories
- Task Type: Characterization
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-001, F-002, F-010, F-024`, `R-001`
- Protects: `T-005, T-006, T-007`
- Objective: Establish automated tests characterizing same-tenant success paths and cross-tenant isolation expectations for `SaveAccessControlListHandler`, workflow/approval/user handlers, `GroupMembershipResolver.Expand`, and resource-scoped ACL targets.
- Files Affected:
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Core.Tests/GroupMembershipResolverTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `TenantIsolationTests.cs` covering same-tenant baseline flows and explicit cross-tenant denial cases (e.g., Tenant A actor passing Tenant B's `AclId`, `InstanceId`, `DefinitionId`, `ApprovalTaskId`, `UserId`, or shared `CorrelationId`) plus resource-scoped Deny tests on `StartWorkflow`, `RequestApproval`, and `RecordCheckpoint`.
  2. Add multi-tenant group hierarchy test cases in `GroupMembershipResolverTests.cs`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Proposed)
  - `tests/WorkflowManager.Core.Tests/GroupMembershipResolverTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Characterization tests compile cleanly and document current cross-tenant behavior / target denial contract for `T-005`–`T-007`.
  - [ ] Existing passing suites remain green (`126/126` + new characterization tests).
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`53/53`, `46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Test projects only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~120 LOC (test code), ~1.5h.

### [T-005] Bind `SaveAccessControlListHandler` `request.Id` to authorized tenant/scope and fix `IAuthorizableRequest` targets
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-001, F-010`, `R-001`
- Protects: N/A
- Objective: Prevent cross-tenant/cross-scope ACL overwrite via `request.Id` in `SaveAccessControlListHandler`, and align `IAuthorizableRequest` `ResourceType`/`ResourceId`/`Scope` on `StartWorkflowRequest`, `RequestApprovalRequest`, and `RecordCheckpointRequest`.
- Files Affected:
  - `src/WorkflowManager.Application/Security/SaveAccessControlList.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/StartWorkflow.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/RequestApproval.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/RecordCheckpoint.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Modify; Proposed in `T-004`)
- Implementation Steps:
  1. In `SaveAccessControlListHandler`, when `request.Id` loads an existing `acl`, verify `acl.TenantId == request.TenantId && acl.Scope == request.Scope && acl.ResourceType == request.ResourceType && acl.ResourceId == request.ResourceId`; throw `AuthorizationDeniedException` on any mismatch.
  2. Update `StartWorkflowRequest` to authorize against `ResourceType = "WorkflowDefinition"`, `ResourceId = DefinitionId.ToString()`, `Scope = ResourceScope.WorkflowDefinition`.
  3. Update `RequestApprovalRequest` and `RecordCheckpointRequest` to authorize against `ResourceType = "WorkflowInstance"`, `ResourceId = InstanceId.ToString()`, `Scope = ResourceScope.WorkflowInstance`.
  4. Enable/assert the corresponding cross-tenant ACL and resource-Deny tests in `TenantIsolationTests.cs`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Proposed)
- Acceptance Criteria:
  - [ ] Passing another tenant's or parent scope's `AclId` in `SaveAccessControlListRequest` throws `AuthorizationDeniedException` and leaves the target ACL unchanged.
  - [ ] Resource-level Deny ACLs on a `WorkflowDefinition` or `WorkflowInstance` block `StartWorkflow`, `RequestApproval`, and `RecordCheckpoint`.
  - [ ] Build (`0` warnings) and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`PASS` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: Application authorization targets for 4 requests; no HTTP wire contract changes.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~65 changed LOC, ~1h.

### [T-006] Add `tenantId` scoping to Core repository ports, Infrastructure queries, and `GroupMembershipResolver.Expand`
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-002, F-024`, `R-001`
- Protects: N/A
- Objective: Require `tenantId` on tenant-scoped repository query ports (`IApprovalRepository`, `IWorkflowRepository`, `IUserGroupRepository`), enforce SQL tenant filters/joins in Infrastructure, and scope `GroupMembershipResolver.Expand` by `tenantId`.
- Files Affected:
  - `src/WorkflowManager.Core/Security/GroupMembershipResolver.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Security/Group.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Abstractions/IApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Abstractions/IWorkflowRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/GroupMembershipResolverTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `string tenantId` parameter to `GroupMembershipResolver.Expand` (filtering `groups` by `TenantId` before indexing/traversing) and correct `Group.cs:4-5` XML doc.
  2. Fix `UserGroupRepository.ListMembershipsAsync(tenantId)` and `GetEffectiveGroupMembershipsAsync` to join `context.Groups` and filter `group.TenantId == tenantId`.
  3. Add `string tenantId` to `IApprovalRepository.ListPendingForUserAsync`, `ListPendingForGroupAsync`, and `IWorkflowRepository.ListInstancesByCorrelationAsync` (filtering via `WorkflowInstances.TenantId == tenantId`).
  4. Update `Fakes.cs` and add cross-tenant repository tests in `RepositoryIntegrationTests.cs` and `GroupMembershipResolverTests.cs`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Core.Tests/GroupMembershipResolverTests.cs` (observed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] `ListMembershipsAsync`, `GetEffectiveGroupMembershipsAsync`, `ListPendingFor*`, and `ListInstancesByCorrelationAsync` return zero rows from other tenants even on colliding IDs.
  - [ ] `GroupMembershipResolver.Expand` never traverses parent groups belonging to another tenant.
  - [ ] Build (`0` warnings) and Core/Application/Infrastructure tests pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`53/53`, `46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: Internal Core port signatures, Infrastructure repositories, and Application callers/fakes.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~135 changed LOC, ~2h.

### [T-007] Enforce loaded aggregate `TenantId` ownership checks across all Application handlers
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-002`, `R-001`
- Protects: N/A
- Objective: Verify that every loaded `WorkflowDefinition`, `WorkflowInstance`, `ApprovalTask`, and `User` belongs to `request.TenantId` across all Application command and query handlers, and pass `request.TenantId` to the tenant-scoped repository queries from `T-006`.
- Files Affected:
  - `src/WorkflowManager.Application/Security/TenantOwnershipGuard.cs` (Create; Proposed)
  - `src/WorkflowManager.Application/Workflows/StartWorkflow.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/CancelWorkflow.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/RecordCheckpoint.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/GetWorkflowStatus.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/GetWorkflowHistory.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/GetWorkflowSnapshot.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/Queries.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/RequestApproval.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/ApproveTask.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/RejectTask.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/DelegateApproval.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/Queries.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Security/Queries.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Modify; Proposed in `T-004`)
- Implementation Steps:
  1. Create `Proposed: TenantOwnershipGuard.EnsureSameTenant(string entityTenantId, string requestTenantId)` throwing `AuthorizationDeniedException` on mismatch.
  2. Call `TenantOwnershipGuard.EnsureSameTenant` after loading definitions, instances, approval tasks (via parent instance or task `TenantId`), and users in all 15 listed handlers.
  3. Pass `request.TenantId` in `ListWorkflowInstancesHandler` and `ListPendingApprovalsHandler`.
  4. Verify all cross-tenant IDOR assertions in `TenantIsolationTests.cs` pass.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Proposed)
- Acceptance Criteria:
  - [ ] Every cross-tenant IDOR attempt across workflow, approval, and user handlers throws `AuthorizationDeniedException`.
  - [ ] Build (`0` warnings) and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`PASS` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-006`
- Blast Radius & Rollback:
  - Impact: Application handlers only; rejects cross-tenant ID access that previously succeeded erroneously.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-008] Extract shared `ApprovalAssigneePolicy` and enforce it in `RejectTaskHandler` and `DelegateApprovalHandler`
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-003`, `R-002`
- Protects: N/A
- Objective: Enforce identical assignee-or-effective-group-member authorization across `ApproveTaskHandler`, `RejectTaskHandler`, and `DelegateApprovalHandler`.
- Files Affected:
  - `src/WorkflowManager.Application/Approvals/ApprovalAssigneePolicy.cs` (Create; Proposed)
  - `src/WorkflowManager.Application/Approvals/ApproveTask.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/RejectTask.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/DelegateApproval.cs` (Modify; observed)
  - `src/WorkflowManager.Application/ApplicationServiceCollectionExtensions.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ApprovalUseCaseTests.cs` (Modify; observed)
- Implementation Steps:
  1. Extract `EnsureMayDecideAsync(ApprovalTask task, string tenantId, CancellationToken)` from `ApproveTaskHandler` into scoped `Proposed: ApprovalAssigneePolicy` and register it in `ApplicationServiceCollectionExtensions`.
  2. Inject and invoke `ApprovalAssigneePolicy.EnsureMayDecideAsync` in `ApproveTaskHandler`, `RejectTaskHandler`, and `DelegateApprovalHandler`.
  3. Update `ApprovalUseCaseTests.cs` to assert non-assignees are denied on `RejectTask` and `DelegateApproval` (and assignees / group members succeed).
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/ApprovalUseCaseTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Non-assigned users are denied with `AuthorizationDeniedException` when calling `ApproveTask`, `RejectTask`, or `DelegateApproval`.
  - [ ] Assigned users and members of assigned (or child) groups succeed on all three operations.
  - [ ] Build (`0` warnings) and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --filter "FullyQualifiedName~ApprovalUseCaseTests"`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` full suite baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-007`
- Blast Radius & Rollback:
  - Impact: `RejectTask` and `DelegateApproval` now require assignee or group-member ownership.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~90 changed LOC, ~1.5h.

### [T-009] Guard `Service.Api` symmetric JWT signing key to Development and harden Hangfire Dashboard policy
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-004, F-008`, `R-003`
- Protects: N/A
- Objective: Forbid `Authentication:SigningKey` outside Development, fail fast when auth is unconfigured, restrict `/hangfire` to platform-operator claims, and fix OIDC `"roles"` and space-delimited `"scope"` parsing.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Program.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/SchedulerDashboardTests.cs` (Modify; observed)
- Implementation Steps:
  1. Pass `IHostEnvironment` to `AddWorkflowManagerApi`: throw `InvalidOperationException` on startup if `SigningKey` is set when `!environment.IsDevelopment()`, or if neither `Authority` nor (dev-only) `SigningKey` is configured. Enforce `ValidateIssuer = true` and `ValidateAudience = true` in non-Development.
  2. Introduce a `PlatformOperatorPolicy` (e.g., requiring `scope` token `workflow.platform.admin` or explicit platform-operator role) for `/hangfire` instead of tenant `Administrator`, and fix claim parsing to inspect both `"role"` and `"roles"` and split space-delimited `"scope"` claims.
  3. Ensure `ApiFactory` sets `UseEnvironment("Development")` and add tests in `SchedulerDashboardTests.cs` for platform-operator allow, tenant-admin deny, `"roles"`, and multi-scope `"scope"` claims.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/SchedulerDashboardTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Non-Development host refuses startup if `SigningKey` is set or if `Authority` is missing.
  - [ ] Tenant `Administrator` without platform-operator privilege receives 403 on `/hangfire`; OIDC `"roles"` and space-delimited `"scope"` claims are parsed correctly.
  - [ ] Build (`0` warnings) and `Service.Api.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --filter "FullyQualifiedName~SchedulerDashboardTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Production API startup requires `Authentication:Authority` and `Audience`; `/hangfire` requires platform-operator claim.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~110 changed LOC, ~1.5h.

### [T-010] Restrict `UI.Web` `DevelopmentToken` to Development environment with lower precedence than user credentials
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-005`, `R-004`
- Protects: N/A
- Objective: Prevent `Authentication:DevelopmentToken` from ever being used outside `IHostEnvironment.IsDevelopment()` and ensure authenticated user credentials always take precedence over `DevelopmentToken`.
- Files Affected:
  - `src/WorkflowManager.UI.Web/Services/BearerTokenHandler.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/LoginDisplay.razor` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/BearerTokenHandlerTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Inject `IHostEnvironment` into `BearerTokenHandler` and `LoginDisplay.razor`.
  2. In `BearerTokenHandler.ReadToken()`, resolve the authenticated user's token first; only fall back to `Authentication:DevelopmentToken` when `environment.IsDevelopment()`.
  3. In `LoginDisplay.razor`, ignore `DevelopmentToken` when `!Environment.IsDevelopment()`.
  4. Add unit tests in `BearerTokenHandlerTests.cs` verifying Production ignores `DevelopmentToken` and user token takes precedence in Development.
- Tests Added/Updated:
  - `tests/WorkflowManager.UI.Web.Tests/BearerTokenHandlerTests.cs` (Create; Proposed)
- Acceptance Criteria:
  - [ ] Setting `Authentication:DevelopmentToken` in `Production` sends no bearer token and displays no fake subject.
  - [ ] Build (`0` warnings) and `UI.Web.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`5/5` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: `UI.Web` token resolution in non-Development environments.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~70 changed LOC, ~1h.

### [T-011] Wire OIDC challenge/sign-out flow and circuit-safe token forwarding in `UI.Web`
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-006`, `R-004`
- Protects: N/A
- Objective: Enable working OIDC login/logout in `UI.Web` and capture `access_token` via `GetTokenAsync` into a circuit-scoped provider instead of reading `ClaimsPrincipal` via `IHttpContextAccessor`.
- Files Affected:
  - `src/WorkflowManager.UI.Web/Program.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Services/CircuitTokenProvider.cs` (Create; Proposed)
  - `src/WorkflowManager.UI.Web/Services/BearerTokenHandler.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Services/WorkflowHubConnection.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Routes.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/LoginDisplay.razor` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/BearerTokenHandlerTests.cs` (Modify; Proposed in `T-010`)
- Implementation Steps:
  1. In `UI.Web/Program.cs`, when OIDC is configured, set `DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme` and map `/auth/login` (`Results.Challenge`) and `/auth/logout` (`Results.SignOut`).
  2. Add scoped `Proposed: CircuitTokenProvider` populated from `HttpContext.GetTokenAsync("access_token")` on initial SSR/circuit bootstrap (e.g., in `App.razor` / `PersistentComponentState` or cookie token store), and read from it in `BearerTokenHandler` and `WorkflowHubConnection`.
  3. Switch `Routes.razor` to `AuthorizeRouteView` and add Sign In / Sign Out links in `LoginDisplay.razor`.
  4. Add unit tests verifying `BearerTokenHandler` reads tokens from `CircuitTokenProvider` without relying on `ClaimsPrincipal` claims.
- Tests Added/Updated:
  - `tests/WorkflowManager.UI.Web.Tests/BearerTokenHandlerTests.cs` (Proposed)
- Acceptance Criteria:
  - [ ] OIDC-authenticated Blazor circuits forward `access_token` from `AuthenticationProperties` to both REST and SignalR calls.
  - [ ] `LoginDisplay.razor` exposes Sign In / Sign Out actions; `Routes.razor` uses `AuthorizeRouteView`.
  - [ ] Build (`0` warnings) and `UI.Web.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`5/5` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-010`
- Blast Radius & Rollback:
  - Impact: `UI.Web` authentication and token forwarding only.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-012] Enforce ACL authorization on `WorkflowHub` subscriptions and add WebSocket `?access_token=` JWT extraction
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-007`, `R-005`
- Protects: N/A
- Objective: Require `Workflow.Instance.Read` ACL authorization before joining `tenant:{tenantId}` in `WorkflowHub.SubscribeAsync`, route user-assigned approval notifications to `user:{userId}`, and extract `?access_token=` on `/hubs/workflow` for WebSocket clients.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hubs/WorkflowHub.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Publishing/HubOutboxPublisher.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hosting/ApiApplicationBuilderExtensions.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/HubSubscriptionTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `JwtBearerEvents.OnMessageReceived` in `AddJwtBearer` reading `Request.Query["access_token"]` only for paths starting with `WorkflowHubContract.Path`.
  2. Inject `IAclEvaluator` into `WorkflowHub`; in `SubscribeAsync`, join `tenant:{tenantId}` only when `Workflow.Instance.Read` is allowed at `ResourceScope.Tenant`, while still allowing `user:{userId}` for the caller's own notifications.
  3. Apply `.RequireRateLimiting("api")` to `MapHub<WorkflowHub>(...)`, and in `HubOutboxPublisher`, send user-assigned `ApprovalRequestedEvent` to `user:{assigneeUserId}` when an assignee user is present.
  4. Add tests in `HubSubscriptionTests.cs` for `?access_token=` auth and ACL-denied user exclusion from tenant broadcasts.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/HubSubscriptionTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Users denied `Workflow.Instance.Read` do not receive tenant-wide workflow events on `WorkflowHub`.
  - [ ] SignalR connections authenticating via `?access_token=` on `/hubs/workflow` succeed.
  - [ ] Build (`0` warnings) and `HubSubscriptionTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --filter "FullyQualifiedName~HubSubscriptionTests|FullyQualifiedName~RealTimeSurfaceTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-009`
- Blast Radius & Rollback:
  - Impact: SignalR hub authorization and JWT extraction; clients needing tenant-wide events must hold `Workflow.Instance.Read`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~115 changed LOC, ~2h.

### [T-013] Fix `PermissionEvaluator` inheritance/tenant rules, `AccessControlList` updates, and `PermissionRegistry` validation
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-009, F-038`, `R-006`
- Protects: N/A
- Objective: Fail closed on empty `TenantId`, fix multi-level `domainChain` `Explicit` inheritance and foreign-tenant walk termination in `PermissionEvaluator`, validate `PermissionKey` against `PermissionRegistry`, and support updating `Inheritance`/`ParentAclId`.
- Files Affected:
  - `src/WorkflowManager.Core/Security/PermissionEvaluator.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Security/AccessControlList.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Security/SaveAccessControlList.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/PermissionEvaluatorTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/AuthorizationTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `PermissionEvaluator.Evaluate`, reject null `request.PermissionKey` (`ArgumentNullException.ThrowIfNull`) and return `PermissionDecision.Deny` immediately if `string.IsNullOrWhiteSpace(request.TenantId)`.
  2. In `ApplyInheritance`, group levels by `(acl.Scope, acl.ResourceType, acl.ResourceId)` and track `bool anyMatchingTenantAtLevel`: only stop the walk (`break`) when `anyMatchingTenantAtLevel && !inherits`.
  3. In `AccessControlList`, guard `ReplaceEntries` against null elements and self-reference, and add `UpdateInheritance(InheritanceMode, Guid?)`.
  4. In `SaveAccessControlListHandler`, inject `PermissionRegistry`, validate all entry `PermissionKey` values are registered, and call `acl.UpdateInheritance(request.Inheritance, request.ParentAclId)`.
  5. Add unit tests for empty `TenantId`, multi-level `domainChain` with `Explicit`, foreign-tenant child ACL before same-tenant parent, and unknown permission key rejection.
- Tests Added/Updated:
  - `tests/WorkflowManager.Core.Tests/PermissionEvaluatorTests.cs` (observed)
  - `tests/WorkflowManager.Application.Tests/AuthorizationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Empty/whitespace `TenantId` always denies; multi-level `domainChain` respects `InheritanceMode.Explicit`; foreign-tenant child ACL does not halt same-tenant parent evaluation.
  - [ ] `SaveAccessControlListHandler` updates inheritance mode and rejects unregistered permission keys.
  - [ ] Build (`0` warnings), `Core.Tests`, and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`53/53`, `46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-003`
- Blast Radius & Rollback:
  - Impact: Core ACL evaluation and ACL save validation.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~135 changed LOC, ~2h.

### [T-014] Replace tenant-wide ACL scan in `AclRepository.GetScopeChainAsync` with bounded SQL parent-scope chain traversal
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-009`, `R-006`
- Protects: N/A
- Objective: Eliminate per-request full-tenant ACL table scans and resolve intermediate parent scopes (`ApprovalTask` -> `WorkflowInstance` -> `WorkflowDefinition` -> `Tenant` plus `ParentAclId` links) directly in SQL.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Replace `Where(acl => acl.TenantId == tenantId).ToListAsync()` with a targeted query that loads only the resource's ACL(s) for `(tenantId, resourceType, resourceId)`, resolves intermediate parent IDs (for `ApprovalTask` -> parent `WorkflowInstance` -> `WorkflowDefinition`, and any explicit `ParentAclId` chain with a visited-set/depth cap of 16), and includes the `Tenant` ACL.
  2. Return the ordered chain most-specific-first (`ApprovalTask`/`Step` -> `WorkflowInstance` -> `WorkflowDefinition` -> `Tenant`).
  3. Add integration tests in `RepositoryIntegrationTests.cs` verifying 4-level scope chain resolution and that unrelated tenant ACLs are not returned.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] `GetScopeChainAsync` resolves intermediate `WorkflowDefinition` and `WorkflowInstance` ACLs between `ApprovalTask` and `Tenant`.
  - [ ] SQL query filters by target resource/parent/tenant keys rather than loading all tenant ACLs.
  - [ ] Build (`0` warnings) and `RepositoryIntegrationTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-013`
- Blast Radius & Rollback:
  - Impact: All ACL resolution queries in `Infrastructure`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~130 changed LOC, ~2h.

### [T-015] Tenant-scope Elsa workflow definition identity and replace local filesystem lock with PostgreSQL distributed locks
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `F-011, F-012`, `R-007`
- Protects: N/A
- Objective: Scope Elsa workflow definition lookups and server-owned `Identity` fields by `TenantId` + `Key` + `Version`, and replace `FileDistributedSynchronizationProvider` with a PostgreSQL-backed distributed lock provider.
- Files Affected:
  - `Directory.Packages.props` (Modify; observed — add `DistributedLock.Postgres` pin, remove `DistributedLock.Filesystem` if unused)
  - `src/WorkflowManager.Infrastructure/WorkflowManager.Infrastructure.csproj` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Elsa/EngineServiceCollectionExtensions.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/EngineWorkflowTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/EngineLockTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync`, compute deterministic tenant-scoped Elsa `DefinitionId = $"{definition.TenantId}:{definition.Key}"`, `Identity.Id = $"{definition.TenantId}:{definition.Key}:v{definition.Version}"`, and `Identity.TenantId = definition.TenantId`; query Elsa by this scoped `DefinitionId` and `Version`.
  2. Replace `FileDistributedSynchronizationProvider` in `EngineServiceCollectionExtensions` with `PostgresDistributedSynchronizationProvider(connectionString)` (`DistributedLock.Postgres`).
  3. Add multi-tenant Elsa test in `EngineWorkflowTests.cs` (two tenants sharing `Key` and `Version` with distinct payloads, plus v2 without `Identity.Id`) and update `EngineLockTests.cs`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/EngineWorkflowTests.cs` (observed)
  - `tests/WorkflowManager.Infrastructure.Tests/EngineLockTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Two tenants publishing the same `(Key, Version)` execute their own distinct Elsa definitions; v2 without `Identity.Id` publishes cleanly.
  - [ ] Elsa `DistributedLockProvider` uses PostgreSQL rather than node-local `/tmp/elsa-locks`.
  - [ ] Build (`0` warnings) and `EngineWorkflowTests`/`EngineLockTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~EngineWorkflowTests|FullyQualifiedName~EngineLockTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after package restore and implementation.
    - Safety prerequisites: Network access for NuGet restore of `DistributedLock.Postgres` (requires approval) + disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx`
    - Provenance: Observed (`.github/workflows/ci.yml:41`)
    - Audit execution: Not executed (`NOT RUN` for Postgres suites)
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Elsa definition keying and distributed locking across API replicas; adds `DistributedLock.Postgres` NuGet dependency.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~120 changed LOC (excluding NuGet restore), ~2h.

---

## Milestone 2: Remaining Defects & Security Hardening

### [T-016] Add transaction rollback, compensation reuse, and concurrency characterization tests
- Task Type: Characterization
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-013, F-025, F-027`, `R-008`
- Protects: `T-017, T-018`
- Objective: Add targeted unit and integration tests characterizing `UnitOfWork.FlushAsync` rollback on post-flush failure, `RequestCompensation` reuse across sequential requests in one DI scope, and concurrent `ApprovalTask` / `ListOverdueAsync` updates.
- Files Affected:
  - `tests/WorkflowManager.Application.Tests/UnitOfWorkCompensationTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `UnitOfWorkCompensationTests.cs` covering: (a) successful request 1 registering compensation followed by failing request 2 in the same scope, and (b) multiple compensations executing in LIFO order.
  2. Add integration tests in `RepositoryIntegrationTests.cs` for `FlushAsync` rollback when `CommitAsync` is not called, and concurrent `ApprovalTask` save conflict detection.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/UnitOfWorkCompensationTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Tests compile cleanly and isolate the exact rollback, compensation-clearing, and concurrency invariants protected for `T-017` and `T-018`.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --filter "FullyQualifiedName~UnitOfWorkCompensationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (Proposed test file)
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Test projects only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~100 LOC (test code), ~1.5h.

### [T-017] Implement explicit `IDbContextTransaction` in `UnitOfWork`, clear `RequestCompensation` on commit (LIFO), and decouple AI call from DB lock
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-013, F-027`, `R-008`
- Protects: N/A
- Objective: Make `UnitOfWork.FlushAsync` run inside a rollbackable `IDbContextTransaction`, clear `RequestCompensation` after commit (executing LIFO on failure), and invoke `aiManager.EvaluateAsync` before opening a DB transaction in `AdvanceWorkflowStepHandler`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UnitOfWork.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Requests/RequestCompensation.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/UnitOfWorkCompensationTests.cs` (Modify; Proposed in `T-016`)
- Implementation Steps:
  1. Implement `IAsyncDisposable` on `UnitOfWork`: `FlushAsync` begins an `IDbContextTransaction` if none is open and calls `SaveAsync`; `CommitAsync` calls `SaveAsync`, commits any open transaction, and disposes it; `DisposeAsync` rolls back any uncommitted transaction.
  2. Add `Clear()` on `RequestCompensation`, call `compensation.Clear()` in `UnitOfWorkBehavior` after `CommitAsync` succeeds, and reverse iteration in `RequestCompensation.RunAsync` (LIFO).
  3. In `AdvanceWorkflowStepHandler`, invoke `aiManager.EvaluateAsync` before `FlushAsync` so no DB transaction/row lock is held during the external HTTP call.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/UnitOfWorkCompensationTests.cs` (Proposed)
- Acceptance Criteria:
  - [ ] Failing after `FlushAsync` rolls back flushed changes cleanly in PostgreSQL.
  - [ ] A failing second request in the same DI scope does not run compensations from an already-committed first request; multi-step compensations execute LIFO.
  - [ ] Build (`0` warnings) and Application/Infrastructure tests pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj && dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: `Application.Tests` executed (`46/46` baseline); `Infrastructure.Tests` `NOT RUN`
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance for `Infrastructure.Tests`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-016`
- Blast Radius & Rollback:
  - Impact: Transaction lifecycle for all request handlers using `UnitOfWork`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~130 changed LOC, ~2h.

### [T-018] Add `RowVersion` concurrency token to `ApprovalTaskEntity`, preserve `RowVersion` across `.AsNoTracking()` reads, and guard Elsa definition materialization
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-025, F-027`, `R-008`
- Protects: N/A
- Objective: Enforce optimistic concurrency on `ApprovalTask` and detached `WorkflowInstance` updates, add pre-engine flush in `ApproveTaskHandler`/`ResumeWorkflowHandler`, and handle concurrent duplicate-insert races in `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync`.
- Files Affected:
  - `src/WorkflowManager.Core/Workflows/WorkflowInstance.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Entities/WorkflowEntities.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Mappings/WorkflowMappings.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Migrations/<timestamp>_AddApprovalTaskRowVersion.cs` (Create; Proposed generated EF migration)
  - `src/WorkflowManager.Application/Approvals/ApproveTask.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs` (Modify; observed)
- Implementation Steps:
  1. Add `uint RowVersion` (`IsRowVersion()`) to `ApprovalTaskEntity` and generate an EF Core migration.
  2. Carry `uint RowVersion` on `WorkflowInstance` (populated in `Restore`), and in `WorkflowRepository.SaveInstanceAsync`, assign `context.Entry(entity).Property(e => e.RowVersion).OriginalValue = instance.RowVersion` when attaching/updating detached instances.
  3. Call `unitOfWork.FlushAsync` before `engine.ResumeAsync` in `ApproveTaskHandler` and `ResumeWorkflowHandler` so concurrency conflicts fail before driving Elsa.
  4. In `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync`, catch unique-constraint conflict on `AddAsync` and re-fetch the existing definition.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Concurrent updates to the same `ApprovalTask` or `.AsNoTracking()`-loaded `WorkflowInstance` throw `WorkflowConcurrencyException`.
  - [ ] Concurrent `StartAsync` calls for a newly published definition do not fail with duplicate-key errors.
  - [ ] Build (`0` warnings) and Infrastructure/API tests pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~RepositoryIntegrationTests|FullyQualifiedName~EngineWorkflowTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx`
    - Provenance: Observed (`.github/workflows/ci.yml:41`)
    - Audit execution: 5 offline suites passed (`126/126`); 2 Postgres suites `NOT RUN`
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
- Prerequisites: `T-016`
- Blast Radius & Rollback:
  - Impact: Schema migration adding `xmin`/row-version concurrency configuration on `approval_tasks`; optimistic concurrency on approvals/instances.
  - Rollback: Revert the task-specific commit and roll back the EF migration if already applied.
- Size: M
- Estimate Assumptions: ~140 handwritten LOC (plus generated EF migration), ~2h.

### [T-019] Harden `OutboxDispatcher` with `FOR UPDATE SKIP LOCKED`, dead-lettering, `LastError` truncation, cancellation rethrow, and bounded `batchSize`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-014`, `R-009`
- Protects: N/A
- Objective: Prevent duplicate outbox delivery across concurrent workers, eliminate head-of-line blocking from poison messages, truncate `LastError` to `<= 2048` chars, rethrow `OperationCanceledException`, and cap `batchSize`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxDispatcher.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Jobs/OutboxDispatchJobHandler.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/OutboxDispatcherTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/OutboxDispatchJobHandlerTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `OutboxDispatcher.DispatchPendingAsync`, open a transaction and select pending rows via `FromSqlRaw` with `FOR UPDATE SKIP LOCKED` (`WHERE status = 'Pending' ORDER BY occurred_at_utc LIMIT {0}`).
  2. In the failure `catch (Exception failure) when (failure is not OperationCanceledException)`, truncate `failure.Message` to 2048 chars and mark `Status = "Failed"` when `Attempts >= MaxAttempts` (default 5).
  3. Cap `batchSize` in `OutboxDispatchJobHandler.ReadBatchSize` to `[1, 500]`.
  4. Add tests for max-attempts dead-lettering, >2048-char `LastError` truncation, `OperationCanceledException` rethrow, and `batchSize` clamping.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/OutboxDispatcherTests.cs` (observed)
  - `tests/WorkflowManager.Infrastructure.Tests/OutboxDispatchJobHandlerTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Concurrent outbox dispatchers claim disjoint rows via `FOR UPDATE SKIP LOCKED`.
  - [ ] Poison messages transition to `Status = "Failed"` after max attempts; `LastError` > 2048 chars never breaks `SaveChangesAsync`.
  - [ ] Build (`0` warnings) and `OutboxDispatcherTests`/`OutboxDispatchJobHandlerTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~OutboxDispatch"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Outbox background delivery reliability; no schema changes required.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~125 changed LOC, ~2h.

### [T-020] Isolate per-item commits and cap `batchSize` in `ApprovalExpiryJobHandler` and `SlaCheckJobHandler`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-015`, `R-009`
- Protects: N/A
- Objective: Prevent single-item errors from rolling back entire expiry/SLA batches after Elsa cancellation, and enforce an upper cap on `batchSize` in both job handlers.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Jobs/SlaCheckJobHandler.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ApprovalExpiryJobTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/SlaCheckJobTests.cs` (Modify; observed)
- Implementation Steps:
  1. Cap `ReadBatchSize` to `[1, 500]` in both `ApprovalExpiryJobHandler` and `SlaCheckJobHandler`.
  2. In `ApprovalExpiryJobHandler`, process each expired task in its own `try/catch` (committing the platform expiration and outbox event before invoking best-effort `engine.CancelAsync`, logging failures and continuing to the next item).
  3. In `SlaCheckJobHandler`, isolate and commit per overdue workflow instance so a concurrency conflict on one instance does not roll back alerts for other instances.
  4. Add unit tests for partial batch failure isolation and `batchSize` clamping.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/ApprovalExpiryJobTests.cs` (observed)
  - `tests/WorkflowManager.Application.Tests/SlaCheckJobTests.cs` (observed)
- Acceptance Criteria:
  - [ ] A failure on item 2 of a batch does not roll back item 1 or cancel Elsa workflows for uncommitted items.
  - [ ] `batchSize` values above 500 are clamped.
  - [ ] Build (`0` warnings) and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --filter "FullyQualifiedName~ApprovalExpiryJobTests|FullyQualifiedName~SlaCheckJobTests"`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` full suite baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-017`
- Blast Radius & Rollback:
  - Impact: Background expiry and SLA job handlers only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~95 changed LOC, ~1.5h.

### [T-021] Complete `SyncUserIdentityHandler` and fix `AuditEvent.Restore` and `AuditBehavior` denial fault-isolation
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-016, F-026`, `R-010`
- Protects: N/A
- Objective: Persist `RoleIds`, prune revoked group/role memberships, eliminate N+1 group queries, and audit `SyncUserIdentityRequest`; restore persisted `AuditEvent.EventId` in `AuditMappings`; isolate audit write failures on `AuthorizationDeniedException`.
- Files Affected:
  - `src/WorkflowManager.Core/Auditing/AuditEvent.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Abstractions/IUserGroupRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Security/SyncUserIdentity.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Behaviors/AuditBehavior.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs` (Modify; observed — doc comment fix)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Mappings/AuditMappings.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/SyncUserIdentityTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Core.Tests/AuditEventTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `ReplaceUserMembershipsAsync` / `ReplaceUserRolesAsync` to `IUserGroupRepository` and implement in `UserGroupRepository` (single query per tenant, pruning removed rows).
  2. Update `SyncUserIdentityHandler` to fetch groups once, persist `RoleIds`, prune stale memberships/roles, and implement `IAuditableRequest` on `SyncUserIdentityRequest`.
  3. Add `AuditEvent.Restore(Guid eventId, ...)` and use it in `AuditMappings.ToDomain`.
  4. Wrap `auditWriter.WriteAsync` inside `catch (AuthorizationDeniedException)` in `AuditBehavior` with a `try/catch` so `AuthorizationDeniedException` is always rethrown.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/SyncUserIdentityTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Core.Tests/AuditEventTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Synced `RoleIds` are persisted and honored by `AclAuthorizationService`; removed groups/roles are pruned; `ListGroupsAsync` is called once per sync.
  - [ ] `AuditReader` returns the exact stored `EventId`; audit write failure during denial still propagates `AuthorizationDeniedException`.
  - [ ] Build (`0` warnings), `Core.Tests`, and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`53/53`, `46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
- Prerequisites: `T-006`
- Blast Radius & Rollback:
  - Impact: User identity sync persistence and audit read/denial behavior.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-022] Verify Serilog `.Destructure.ByTransforming<object>` behavior on concrete dictionaries via end-to-end `ILogger` test
- Task Type: Verification
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-043`, `Recommendation: N/A — evidence gathering only`
- Protects: N/A
- Objective: Determine empirically whether Serilog's `.Destructure.ByTransforming<object>(LogRedaction.Transform)` intercepts `Dictionary<string, object>` when logged through an actual Serilog `ILogger` pipeline.
- Files Affected:
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` (Modify; observed — add in-memory Serilog sink verification test)
- Implementation Steps:
  1. Add a test in `LogRedactionTests.cs` configuring `new LoggerConfiguration().Destructure.ByTransforming<object>(LogRedaction.Transform)` with an in-memory sink, logging a `Dictionary<string, object>` containing `"password"` via `logger.Information("{@Payload}", dict)`.
  2. Record whether the captured `LogEvent` contains redacted or plaintext values to confirm or refute `[F-043]` prior to `T-023`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Empirical result for `[F-043]` is observed via an in-memory Serilog pipeline test and recorded for `T-023`.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~LogRedactionTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Pure unit test (no Postgres required); must be executed after adding test.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Test file only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~35 LOC, ~0.5h.

### [T-023] Replace `LogRedaction` with recursive Serilog `IDestructuringPolicy` + scalar masking and tighten `ExceptionHandlingMiddleware`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-017, F-030`, `R-011`
- Protects: N/A
- Objective: Redact sensitive fields recursively across POCOs, records, string/object dictionaries, and scalar log properties in Serilog, and stop `ExceptionHandlingMiddleware` from leaking raw `InvalidOperationException` messages or writing after `Response.HasStarted`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Middleware/ExceptionHandlingMiddleware.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Workflows/DomainExceptions.cs` (Create; Proposed — explicit `ResourceNotFoundException` / `DomainConflictException` if not already defined)
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/ExceptionHandlingTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Implement `Proposed: SensitiveDataRedactionPolicy` (`IDestructuringPolicy`) and `Proposed: SensitivePropertyEnricher` (`ILogEventEnricher`) in `LogRedaction.cs`, expanding sensitive key matching (`client_secret`, `api_key`, `bearer`, `connectionstring`, `signingkey`, etc.) and wiring them in `ObservabilitySetup.cs`.
  2. In `ExceptionHandlingMiddleware`, guard with `if (context.Response.HasStarted) throw;`, map explicit domain not-found/conflict exceptions to 404/409, and map raw `InvalidOperationException` to a generic 500 `ApiError` without exposing `exception.Message`.
  3. Add end-to-end Serilog pipeline redaction tests (POCOs, `Dictionary<string, string>`, nested dicts, scalar `"{AccessToken}"`) and middleware tests.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` (observed)
  - `tests/WorkflowManager.Service.Api.Tests/ExceptionHandlingTests.cs` (Create; Proposed)
- Acceptance Criteria:
  - [ ] POCOs, `Dictionary<string, string>`, nested objects, and scalar sensitive properties are redacted in actual Serilog `LogEvent` output.
  - [ ] Unexpected `InvalidOperationException` returns 500 with generic message; `Response.HasStarted == true` does not throw a secondary write error.
  - [ ] Build (`0` warnings) and tests pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~LogRedactionTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`PASS` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-022`
- Blast Radius & Rollback:
  - Impact: Serilog destructuring/enrichment and API error mapping for unexpected `InvalidOperationException`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-024] Configure `AiManagerClient` base URL, authentication, timeout, and `JsonException` handling
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-018`, `R-012`
- Protects: N/A
- Objective: Bind `AiManager` endpoint, timeout, and auth credentials from configuration in `Service.Api`, attach auth headers on outbound requests, and handle `JsonException`/`NotSupportedException` cleanly in `AiManagerClient`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Integrations/AiManagerClient.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/InfrastructureServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `.env.example` (Modify; observed)
  - `docker-compose.yml` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/AiManagerClientTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `Proposed: AiManagerOptions` (`BaseAddress`, `TimeoutSeconds = 30`, `ApiKey` / bearer header) bound from `configuration.GetSection("AiManager")` in `ApiServiceCollectionExtensions` and passed to `AddWorkflowManagerInfrastructure`.
  2. Configure `HttpClient.Timeout` and attach `Authorization` / API key header when configured; expose `AI_MANAGER_BASE_URL` in `.env.example` and `docker-compose.yml`.
  3. In `AiManagerClient.EvaluateAsync`, catch `JsonException` and `NotSupportedException` and return a sanitized `AiEvaluationResult` failure message without leaking internal hostnames/stack details.
  4. Add unit tests in `AiManagerClientTests.cs` for non-JSON 200 responses, timeouts, and auth header forwarding.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/AiManagerClientTests.cs` (observed)
- Acceptance Criteria:
  - [ ] `AiManagerClient` reads configured `BaseAddress`, `Timeout`, and auth header; non-JSON/malformed responses return failed `AiEvaluationResult` rather than throwing.
  - [ ] Build (`0` warnings) and `AiManagerClientTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~AiManagerClientTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Pure unit test (stubbed `HttpMessageHandler`); must be executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: AI Manager HTTP client wiring and configuration surface.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~115 changed LOC, ~1.5h.

### [T-025] Harden `UI.Web` `WorkflowHubConnection`, `Admin.razor` ACL editor, `WorkflowManagerClient` error parsing, and Blazor page error boundaries
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-019, F-020, F-035`, `R-013`
- Protects: N/A
- Objective: Make `WorkflowHubConnection` reconnect-safe, thread-safe, and layout-started; preserve/expose `InheritanceMode` and fix unsaved entry `Remove()` in `Admin.razor`; catch `NotSupportedException` in `WorkflowManagerClient.BuildExceptionAsync`; catch non-`ApiException` errors across UI pages.
- Files Affected:
  - `src/WorkflowManager.Client.Contracts/WorkflowManagerClient.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Services/WorkflowHubConnection.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Layout/MainLayout.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Definitions.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Instances.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Approvals.razor` (Modify; observed)
  - `tests/WorkflowManager.Client.Contracts.Tests/WorkflowManagerClientTests.cs` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/AdminPageTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `WorkflowHubConnection`, register `connection.Reconnected += _ => SubscribeAsync(...)`, assign `_connection` only after `StartAsync` succeeds (disposing on failure), guard `Events` with a lock returning an immutable snapshot, wrap `WorkflowEventReader.Read` in `try/catch`, and start the hub from `MainLayout.razor`.
  2. In `Admin.razor`, bind an `InheritanceMode` toggle from `_list?.InheritFromParent` (defaulting to loaded value, not hardcoded `Hierarchical`), remove unsaved entries by object reference (`_entries.Remove(entry)`), and surface `ApiException` on ACL load instead of swallowing it.
  3. In `WorkflowManagerClient.BuildExceptionAsync`, catch `NotSupportedException` alongside `JsonException`.
  4. In `Definitions.razor`, `Instances.razor`, `Approvals.razor`, and `Admin.razor`, catch `HttpRequestException`/`TaskCanceledException`, replace `Guid.Parse` with `Guid.TryParse`, remove the duplicate `_message` `MudAlert` in `Instances.razor`, and trim/check whitespace in `Definitions.razor`.
  5. Add unit/bUnit tests for non-JSON 502 error parsing, `Admin.razor` `Explicit` preservation, and single unsaved entry removal.
- Tests Added/Updated:
  - `tests/WorkflowManager.Client.Contracts.Tests/WorkflowManagerClientTests.cs` (observed)
  - `tests/WorkflowManager.UI.Web.Tests/AdminPageTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Non-JSON HTTP errors produce `ApiException`; `Admin.razor` preserves `Explicit` inheritance and removes only the clicked unsaved row; `WorkflowHubConnection` re-subscribes on reconnect and does not race on `Events`.
  - [ ] Build (`0` warnings), `Client.Contracts.Tests`, and `UI.Web.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj && dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`13/13`, `5/5` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-011`
- Blast Radius & Rollback:
  - Impact: `Client.Contracts` error parsing and `UI.Web` components/hub connection.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-026] Validate `X-Correlation-Id` and configure `UseForwardedHeaders()` in `Service.Api`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-031`, `R-003`
- Protects: N/A
- Objective: Reject/sanitize empty, oversized, or control-character `X-Correlation-Id` headers in `ActorContextMiddleware`, and configure `UseForwardedHeaders()` before HSTS/HTTPS redirection and tenantless IP rate limiting in `Service.Api`.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Middleware/ActorContextMiddleware.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hosting/ApiApplicationBuilderExtensions.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/ApiSmokeTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `ActorContextMiddleware`, validate `X-Correlation-Id`: require non-whitespace, length `<= 128`, and safe characters `[A-Za-z0-9._-:]`; otherwise fall back to `context.TraceIdentifier`.
  2. Configure `ForwardedHeadersOptions` (`XForwardedFor | XForwardedProto`, configurable known proxies/networks) and call `app.UseForwardedHeaders()` before `UseHsts()`/`UseHttpsRedirection()`/`UseRateLimiter()`, gating `UseHttpsRedirection()` via configuration (e.g., `HttpsRedirection:Enabled`, default `false` in HTTP-only containers).
  3. Add tests for empty/oversized/newline `X-Correlation-Id` handling.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/ApiSmokeTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Empty, >128-char, or newline-containing `X-Correlation-Id` headers fall back cleanly to `TraceIdentifier`.
  - [ ] `UseForwardedHeaders()` runs before rate limiting and HTTPS redirection.
  - [ ] Build (`0` warnings) and `ApiSmokeTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --filter "FullyQualifiedName~ApiSmokeTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-009`
- Blast Radius & Rollback:
  - Impact: HTTP middleware pipeline in `Service.Api`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~90 changed LOC, ~1.5h.

---

## Milestone 3: Structural Refactoring

### [T-027] Tighten `WorkflowInstance` and `ApprovalTask` domain state-machine invariants and event metadata
- Task Type: Implementation
- Milestone: Milestone 3: Structural Refactoring
- Linked Findings & Recommendations: `F-023`, `R-015`
- Protects: N/A
- Objective: Enforce strict source-state guards on `Start`, `Resume`, `AdvanceTo`, and `RecordCheckpoint`, fix whitespace `EngineOutcome.Reason`, set `CompletedAtUtc` on `Cancel`, validate active definition and positive SLA, populate `TenantId`/`CorrelationId` on `ApprovalDecidedEvent`, and enforce expiry checks in `Delegate`/`Expire`.
- Files Affected:
  - `src/WorkflowManager.Core/Workflows/WorkflowInstance.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Workflows/WorkflowDefinition.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Workflows/ApprovalTask.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/WorkflowInstanceTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/ApprovalTaskTests.cs` (Modify; observed)
- Implementation Steps:
  1. Require `Status == Draft` in `Start()`, `Status is Suspended or WaitingForApproval` in `Resume()`, and `Status == Running` in `AdvanceTo()`/`RecordCheckpoint()`.
  2. In `ApplyEngineOutcome`, check `string.IsNullOrWhiteSpace(outcome.Reason)` before falling back; set `CompletedAtUtc` in `Cancel()`; check `definition.IsActive` in `WorkflowInstance.Create`, `approvalTask.Status == Pending` in `RequestApproval`, and `serviceLevel > TimeSpan.Zero` in `WorkflowDefinition.Create`.
  3. Pass `tenantId`/`correlationId` to `ApprovalTask` decision/expiry methods so `ApprovalDecidedEvent` carries non-empty metadata; reject expired tasks in `Delegate()` and premature/no-deadline calls in `Expire()`.
  4. Add unit tests covering all new invariants in `WorkflowInstanceTests.cs` and `ApprovalTaskTests.cs`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Core.Tests/WorkflowInstanceTests.cs` (observed)
  - `tests/WorkflowManager.Core.Tests/ApprovalTaskTests.cs` (observed)
- Acceptance Criteria:
  - [ ] All invalid cross-state transitions, whitespace engine reasons, expired delegations, and negative SLAs are handled per domain invariants.
  - [ ] `ApprovalDecidedEvent` carries non-empty `TenantId` and `CorrelationId`.
  - [ ] Build (`0` warnings), `Core.Tests`, and `Application.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`53/53`, `46/46` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-008`
- Blast Radius & Rollback:
  - Impact: Core workflow/approval aggregate invariants and Application callers passing `TenantId`/`CorrelationId`.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~140 changed LOC, ~2h.

### [T-028] Fix `ScheduleJobRequest` validation, recurring job `CancelAsync`, and Hangfire `CancellationToken` propagation
- Task Type: Implementation
- Milestone: Milestone 3: Structural Refactoring
- Linked Findings & Recommendations: `F-028`, `R-016`
- Protects: N/A
- Objective: Allow immediate one-off job scheduling in `ScheduleJobRequest`, fix whitespace `CronExpression` handling, branch `CancelAsync` to `RemoveIfExists` for recurring job IDs, and propagate Hangfire's `CancellationToken` in `WorkflowJob.Execute`.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/ScheduleJob.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/WorkflowJob.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/HangfireIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Update `ScheduleJobRequest.Validate()` to permit immediate enqueue (`Delay == null && string.IsNullOrWhiteSpace(CronExpression)`), reject negative `Delay` and empty `TenantId`, and use `!string.IsNullOrWhiteSpace(request.CronExpression)` in `ScheduleJobHandler`.
  2. In `HangfireBackgroundJobScheduler.CancelAsync`, call `recurringJobManager.RemoveIfExists(jobId)` when `!long.TryParse(jobId, out _)`.
  3. Add `CancellationToken cancellationToken` to `WorkflowJob.Execute` and forward it to `dispatcher.ExecuteAsync`; pass `CancellationToken.None` in `CreateJob` for Hangfire runtime substitution.
  4. Add tests for immediate enqueue, whitespace cron, and recurring job cancellation.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/HangfireIntegrationTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Immediate one-off jobs enqueue cleanly; recurring job IDs are removed by `CancelAsync`; `WorkflowJob.Execute` propagates Hangfire's `CancellationToken`.
  - [ ] Build (`0` warnings) and `HangfireIntegrationTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~HangfireIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`PASS` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Hangfire job serialization signature (`WorkflowJob.Execute` adds `CancellationToken` parameter — existing queued jobs with 2 args should drain before deployment or keep a 2-arg overload forwarding to `CancellationToken.None`).
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~85 changed LOC, ~1.5h.

### [T-029] Clean up dead code, unused packages, repository/healthcheck hygiene, and integration test isolation
- Task Type: Implementation
- Milestone: Milestone 3: Structural Refactoring
- Linked Findings & Recommendations: `F-036, F-039, F-040, F-042`, `R-014, R-019`
- Protects: N/A
- Objective: Remove stray/dead files and unused packages, add `.Local` lookups, `ICommandRequest` UoW marker, `ProcessingState` mapping, `SELECT 1` health probe, and fix `Service.Api.Tests` `[PostgresFact]`/`EngineHost`/static `JobActivator.Current` isolation.
- Files Affected:
  - `Program.cs` (Delete; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/WorkflowJobEntryPoint.cs` (Delete; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/UnitTest1.cs` (Delete; observed)
  - `src/WorkflowManager.UI.Web/Components/Layout/NavMenu.razor` (Delete; observed)
  - `src/WorkflowManager.UI.Web/Components/Layout/NavMenu.razor.css` (Delete; observed)
  - `src/WorkflowManager.Service.Api/WorkflowManager.Service.Api.csproj` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Health/PostgresHealthCheck.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/SchedulerServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Elsa/ElsaWorkflowEngineAdapter.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxDispatcher.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/OutboxWriter.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/DesignTimeDbContextFactory.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Behaviors/UnitOfWorkBehavior.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Home.razor` (Modify; observed)
  - `src/WorkflowManager.Client.Contracts/Events/WorkflowEventReader.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/EngineHost.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/HangfireIntegrationTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/JobScopeTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/CancelWorkflowTests.cs` (Modify; observed)
- Implementation Steps:
  1. Delete stray `Program.cs`, empty `WorkflowJobEntryPoint.cs`, `UnitTest1.cs`, and dead `NavMenu.razor*`; remove unused `OpenIdConnect`/`OpenApi` refs from `Service.Api.csproj` and `Hangfire.MemoryStorage` from `Infrastructure.Tests.csproj`.
  2. Add `SELECT 1` to `PostgresHealthCheck`; map `ProcessingState` and remove discarded `serialized` in `HangfireBackgroundJobScheduler`; remove duplicate `JobStorage` registration; protect `input["stepKey"]` in `ElsaWorkflowEngineAdapter`; add `.Local` checks to non-workflow repositories; inject `IClock` in `OutboxDispatcher`; remove unused `using` in `OutboxWriter`; require env var in `DesignTimeDbContextFactory`; add `ExecutiveAlertRaisedEvent` in `Home.razor` and `ValueKind` checks in `WorkflowEventReader`; skip `CommitAsync` on read-only queries in `UnitOfWorkBehavior`.
  3. Fix `EngineHost` not to dispose scope-owned DbContexts and to call `TestDatabase.EnsureReady()`; restrict `TestDatabase` catch to SQLSTATE `42P04`; restore `JobActivator.Current` in `finally`; invoke `outbox.dispatch` directly in `CancelWorkflowTests`; add `[PostgresFact]` to `Service.Api.Tests`.
- Tests Added/Updated:
  - Updated `EngineHost.cs`, `HangfireIntegrationTests.cs`, `JobScopeTests.cs`, `CancelWorkflowTests.cs`, `WorkflowEventReaderTests.cs`.
- Acceptance Criteria:
  - [ ] Dead files and unused packages removed; `Service.Api.Tests` skips cleanly when Postgres is unreachable; `CancelWorkflowTests` no longer waits on wall-clock Hangfire schedules.
  - [ ] Build (`0` warnings) and all test suites pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj && dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`PASS` baseline)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx`
    - Provenance: Observed (`.github/workflows/ci.yml:41`)
    - Audit execution: 5 offline suites passed (`126/126`); 2 Postgres suites `NOT RUN`
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance for full run.
- Prerequisites: `T-003, T-023`
- Blast Radius & Rollback:
  - Impact: Broad low-risk cleanup across layers and test infrastructure.
  - Rollback: Revert the task-specific commit.
- Size: Exception
- Estimate Assumptions: ~190 changed LOC across many small 2–10 line edits/deletions (~2.5h). Justified as a single cohesive hygiene/cleanup exception rather than fragmenting trivial 5-line deletions into separate PRs.

---

## Milestone 4: Performance & Operational Maturity

### [T-030] Push pagination and bounds validation to PostgreSQL across list queries and default required API query parameters
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-029`, `R-017`
- Protects: N/A
- Objective: Eliminate in-memory pagination and unbounded list queries across definitions, approvals (including N+1 group query), groups, instances, checkpoints, audit, and AI invocations; clamp `pageNumber`/`pageSize`; default required query params in `AclEndpoints` and `WorkflowInstanceEndpoints`.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IWorkflowRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Abstractions/IApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/Queries.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Approvals/Queries.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AuditReader.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AiInvocationReader.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/AclEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/WorkflowInstanceEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/ApprovalEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/AuditEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/AiInvocationEndpoints.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify; observed)
- Implementation Steps:
  1. Push `ListDefinitionsAsync` pagination into EF SQL with `long`-safe offset calculation and clamp `pageNumber >= 1`, `1 <= pageSize <= 200` across `AuditReader`, `AiInvocationReader`, and endpoints.
  2. Replace the N+1 `foreach (groupId)` loop in `ListPendingApprovalsHandler` with a single `ListPendingForUserAndGroupsAsync(tenantId, userId, groupIds, pageNumber, pageSize)` SQL query.
  3. Add optional `int pageNumber = 1, int pageSize = 50` query params to `ApprovalEndpoints`, `WorkflowInstanceEndpoints`, `MobileEndpoints`, and `UserGroupEndpoints`, and add default values for `ResourceScope? scope = null` (`AclEndpoints.cs:60`) and `string? correlationId = null` (`WorkflowInstanceEndpoints.cs:187`) so validation returns structured `ApiError`.
  4. Add unit/integration tests for bounds clamping, large `pageNumber` overflow safety, and missing query param `ApiError` responses.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (observed)
  - `tests/WorkflowManager.Service.Api.Tests/ApiSmokeTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Definitions and pending approvals paginate in SQL without N+1 queries or integer overflow; `pageSize` is capped at 200; omitting `scope` or `correlationId` returns structured 400 `ApiError`.
  - [ ] Build (`0` warnings) and tests pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj && dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: `Application.Tests` executed (`46/46` baseline); `Infrastructure.Tests` `NOT RUN`
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance for `Infrastructure.Tests`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-006`
- Blast Radius & Rollback:
  - Impact: Repository list query signatures and optional query params on REST endpoints (backwards-compatible defaults).
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~145 changed LOC, ~2h.

### [T-031] Add composite PostgreSQL indexes on `outbox_messages` and `approval_tasks`
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-029`, `R-017`
- Protects: N/A
- Objective: Add composite EF Core indexes on `outbox_messages(TenantId, MessageType, OccurredAtUtc)` for `AiInvocationReader` and `approval_tasks(Status, ExpiresAtUtc)` for `ListExpiredAsync`, backed by an EF Core migration.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Configurations/AuditConfigurations.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Migrations/<timestamp>_AddCompositeQueryIndexes.cs` (Create; Proposed generated EF migration)
- Implementation Steps:
  1. Add `.HasIndex(x => new { x.TenantId, x.MessageType, x.OccurredAtUtc })` in `AuditConfigurations.cs`.
  2. Add `.HasIndex(x => new { x.Status, x.ExpiresAtUtc })` in `WorkflowConfigurations.cs`.
  3. Generate EF Core migration via `dotnet ef migrations add AddCompositeQueryIndexes`.
- Tests Added/Updated:
  - Verified by `DatabaseMigrator` and `Infrastructure.Tests` migration bootstrap on disposable PostgreSQL.
- Acceptance Criteria:
  - [ ] Migration applies cleanly on a fresh and existing PostgreSQL database and creates both composite indexes.
  - [ ] Build (`0` warnings) and `Infrastructure.Tests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~AiInvocationReaderTests|FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-018`
- Blast Radius & Rollback:
  - Impact: Additive PostgreSQL indexes only; zero behavioral breaking changes.
  - Rollback: Revert the task-specific commit and drop the two indexes if already migrated.
- Size: S
- Estimate Assumptions: ~20 handwritten LOC (plus generated EF migration), ~0.5h.

### [T-032] Add PostgreSQL advisory lock to `DatabaseMigrator` and retryable `BackgroundService` for recurring job registration
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-032`, `R-018`
- Protects: N/A
- Objective: Prevent multi-replica startup DDL migration races via PostgreSQL advisory locking in `DatabaseMigrator`, and ensure transient startup failures in recurring job registration retry cleanly in the background.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/DatabaseMigrator.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Hosting/PlatformJobsRegistrationHostedService.cs` (Create; Proposed)
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Program.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/PlatformJobsTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `DatabaseMigrator`, acquire a session-scoped PostgreSQL advisory lock (`SELECT pg_advisory_lock(@key)`) on a dedicated connection before running EF + Elsa migrations and release in `finally`.
  2. Move recurring job registration (`outbox.dispatch`, `sla.check`, `approval.expiry`) from `Program.cs:31-68` into `Proposed: PlatformJobsRegistrationHostedService` (`BackgroundService`) with exponential backoff retry until all 3 jobs are registered or cancellation is requested.
  3. Update `PlatformJobsTests.cs` to verify recurring jobs register via the hosted service.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/PlatformJobsTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Concurrent `DatabaseMigrator` executions serialize cleanly without DDL conflicts.
  - [ ] Transient Hangfire unavailability at startup recovers automatically without requiring a container restart.
  - [ ] Build (`0` warnings) and `PlatformJobsTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --filter "FullyQualifiedName~PlatformJobsTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed against disposable Postgres after implementation.
    - Safety prerequisites: Disposable PostgreSQL 16 instance.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: API host startup sequence only.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~120 changed LOC, ~1.5h.

### [T-033] Fix container healthchecks, pin base images, exclude `.env` in `.dockerignore`, harden `docker-compose.yml`, and expand CI
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-033, F-041`, `R-018`
- Protects: N/A
- Objective: Replace the `dotnet --info` placeholder healthcheck with a real HTTP probe against `/health/ready`, exclude `.env` from Docker build contexts, pin image tags/CI action SHAs, fix Compose service dependencies, and add Docker build + init-script checks to CI.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Dockerfile` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Dockerfile` (Modify; observed)
  - `.dockerignore` (Modify; observed)
  - `docker-compose.yml` (Modify; observed)
  - `.github/workflows/ci.yml` (Modify; observed)
- Implementation Steps:
  1. Add `.env` and `.env.*` (except `.env.example`) to `.dockerignore`.
  2. Replace `HEALTHCHECK CMD ["dotnet", "--info"]` in `Service.Api/Dockerfile` with an actual HTTP probe of `http://localhost:8080/health/ready` (e.g., via a `--healthcheck` CLI flag in `Service.Api` or confirmed base-image probe tool) and pin `sdk`/`aspnet` tags to explicit `10.0.x` patch versions.
  3. In `docker-compose.yml`, remove unused `WorkflowManager__BaseAddress` from `api`, set `ui` `depends_on: api: condition: service_healthy`, and ensure local dev signing/dev tokens are only used under `Development`.
  4. In `.github/workflows/ci.yml`, pin `actions/checkout` and `actions/setup-dotnet` to commit SHAs, add `master`/`main` to `pull_request.branches`, mount/apply `docker/postgres/init/01-create-workflow-mgr-schema.sql`, and add Docker build verification steps.
- Tests Added/Updated:
  - Verified via `docker build` and `docker compose config` validation (automated CI workflow check).
- Acceptance Criteria:
  - [ ] `.env` is excluded from Docker build context; API `HEALTHCHECK` fails when `/health/ready` is unhealthy and passes when healthy; CI validates Docker builds and init script.
- Verification Commands:
  - Targeted:
    - Command: `docker compose config -q && docker build -f src/WorkflowManager.Service.Api/Dockerfile . && docker build -f src/WorkflowManager.UI.Web/Dockerfile .`
    - Provenance: Proposed
    - Audit execution: Not executed (Docker build requires network/registry access; prohibited during audit)
    - Verification status: Must be executed during implementation in an environment with Docker access.
    - Safety prerequisites: Local Docker daemon; no push/deploy.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-009, T-010`
- Blast Radius & Rollback:
  - Impact: Container packaging, local Compose orchestration, and CI workflow only.
  - Rollback: Revert the task-specific commit.
- Size: M
- Estimate Assumptions: ~85 changed LOC, ~1.5h.

### [T-034] Configure OTel `service.name`, prevent OTLP path doubling, add Serilog shutdown flush, and align mobile/spec docs
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-034, F-037`, `R-018, R-019`
- Protects: N/A
- Objective: Set OpenTelemetry `service.name` resource attribute, prevent `/v1/traces` and `/v1/metrics` path doubling on `HttpProtobuf`, flush Serilog on host shutdown, and fix inaccurate SignalR verbs and route names in `docs/mobile-integration.md` and technical specification.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Program.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/ObservabilityTests.cs` (Modify; observed)
  - `docs/mobile-integration.md` (Modify; observed)
  - `docs/workflow_manager_service_technical_specification.md` (Modify; observed)
- Implementation Steps:
  1. In `ObservabilitySetup.cs`, add `.ConfigureResource(r => r.AddService(serviceName))` and check `endpoint.AbsolutePath.EndsWith("/v1/traces", ...)` (and `/v1/metrics`) before appending.
  2. In `Service.Api/Program.cs`, wrap `app.Run()` with `try { app.Run(); } finally { Log.CloseAndFlush(); }`.
  3. Add assertions in `ObservabilityTests.cs` for `service.name` resource attribute and non-doubled OTLP endpoint paths.
  4. Update `docs/mobile-integration.md:57-60` to document `POST /hubs/workflow/negotiate?negotiateVersion=1` and SignalR hub method `SubscribeAsync`, and note implemented `/api/v1/workflow-definitions` and `/api/v1/workflow-instances` routes in `docs/workflow_manager_service_technical_specification.md`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/ObservabilityTests.cs` (observed)
- Acceptance Criteria:
  - [ ] Exported OTel traces/metrics carry `service.name`; pre-suffixed OTLP endpoints are not doubled; Serilog flushes on shutdown; `docs/mobile-integration.md` matches actual SignalR transport.
  - [ ] Build (`0` warnings) and `ObservabilityTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --filter "FullyQualifiedName~ObservabilityTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` during audit)
    - Verification status: Must be executed after implementation.
    - Safety prerequisites: None (uses local loopback test listener).
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed after implementation.
    - Safety prerequisites: None
- Prerequisites: `T-012`
- Blast Radius & Rollback:
  - Impact: OTel resource metadata, graceful log flush, and documentation files.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~70 changed LOC, ~1h.

### [T-035] Verify `UI.Web` `UseHttpsRedirection()` and OIDC `redirect_uri` behavior behind a TLS-terminating reverse proxy
- Task Type: Verification
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-044`, `Recommendation: N/A — evidence gathering only`
- Protects: N/A
- Objective: Verify whether `UI.Web` running HTTP-only (`http://+:8080`) behind a TLS-terminating reverse proxy sending `X-Forwarded-Proto: https` emits `http://` OIDC `redirect_uri` values or redirect warnings without `UseForwardedHeaders()`.
- Files Affected:
  - None — verification via `WebApplicationFactory` test or local reverse-proxy test run; if confirmed, open a follow-up implementation task to add `UseForwardedHeaders()` to `UI.Web/Program.cs`.
- Implementation Steps:
  1. Send a simulated request with `X-Forwarded-Proto: https` and `X-Forwarded-Host: portal.example.com` against `UI.Web` in `Production` mode with OIDC configured.
  2. Inspect the generated OIDC challenge `Location` header (`redirect_uri` scheme) and ASP.NET Core `HttpsRedirectionMiddleware` logs to confirm or refute `[F-044]`.
- Tests Added/Updated:
  - None — evidence gathering only; convert to a regression test only if `[F-044]` is confirmed and scheduled for implementation.
- Acceptance Criteria:
  - [ ] Observed `redirect_uri` scheme and middleware log behavior are documented to confirm or close `[F-044]`.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj`
    - Provenance: Derived
    - Audit execution: Executed (`5/5` baseline)
    - Verification status: Existing suite passes; targeted reverse-proxy verification to be run during execution of `T-035`.
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (`PASS`, 0 warnings)
    - Verification status: Must be re-executed if any test harness is added.
    - Safety prerequisites: None
- Prerequisites: `T-011`
- Blast Radius & Rollback:
  - Impact: Zero repository changes.
  - Rollback: None required.
- Size: S
- Estimate Assumptions: 0 production LOC, ~0.5h.
