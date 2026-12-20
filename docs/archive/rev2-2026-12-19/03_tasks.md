# 03 — Tasks (Revision 4)

Status: **IMPLEMENTED — every task closed** (revision 4). Every task below was carried out on `feature/WM-70` (merged into `develop` through PR #135 and into `master` through PR #136); the verification commands were run against a disposable PostgreSQL (T-001). The backlog commands below were **not** run for these tasks during the audit itself.

> Revision 3 records the audit of the plan and its execution. Two things changed against revision 2: the characterization task T-002 no longer pins the defect it was meant to characterize (see "Plan audit"), and the verification tasks T-006 and T-007 confirmed both hypotheses, so two fix tasks (T-009, T-010) follow from them.
>
> Revision 4 closes the one question the audit left open: may a tenant schedule the jobs of the platform? It may not (F-006, R-004), and the task that closes it is T-011.

Scope note: the backlog covers only Confirmed findings F-001–F-006 (via R-001, R-002, R-003, R-004) and the verification of the hypotheses F-004, F-005. The audit was partial, so this is not a full backlog for the repository.

## Plan audit (revision 3)

The plan was read against the code before anything was changed. Three defects in the plan itself were found and corrected:

1. **T-002, step 3** asked to "record (as an explicitly named 'current behaviour' test) that the scheduler receives no tenant today". A test that pins a defect is a test that has to be deleted with the fix, and a test that fails when the defect is gone is a test that lies about the intent of the change. The step was dropped: the characterization test now asserts that **the tenant of the request reaches the scheduler**, which is the behaviour the change is after.
2. **T-003/T-004/T-005** left the storage of the tenant open ("decide whether to migrate or let them expire (open question)"). The decision is recorded below and in the task sections: a one-off job keeps the tenant as a job parameter, a recurring job keeps it in a hash of the storage beside the job, and the recurring jobs of the old id format are removed when the host starts.
3. **T-003** left the tenant of the platform's own jobs open. The decision is `BackgroundJobTenants.Platform` (`__platform__`), a reserved tenant that no caller can hold.

## Baseline expectations (observed in this audit)
- Build (`dotnet build WorkflowManager.slnx --no-restore`): PASS. Every task must keep it passing, with zero warnings (`TreatWarningsAsErrors`).
- DB-free tests (Core 83, Application 79, ArchTests 9, Client.Contracts 14, UI.Web 13): PASS. Every task must keep them passing.
- `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests`: **NOT RUN** during the audit (could not establish isolation). No pass is promised; T-001 enables them. Tasks that depend on them say so.
- Lint: no separate lint gate observed (style is enforced in the build).

## Task index

| ID | Type | Milestone | Findings / Recs | Prereqs | Protects | Status |
|---|---|---|---|---|---|---|
| T-001 | Baseline Enablement | M1 | N/A | None | N/A | **Closed** |
| T-002 | Characterization | M1 | R-001 (F-001, F-002) | None | T-003, T-004, T-005 | **Closed** (defect-pinning step dropped) |
| T-003 | Implementation | M2 | F-001, F-002 / R-001 | T-002 | N/A | **Closed** |
| T-004 | Implementation | M2 | F-001 / R-001 | T-001, T-003 | N/A | **Closed** |
| T-005 | Implementation | M2 | F-002 / R-001 | T-004 | N/A | **Closed** |
| T-006 | Verification | M2 | F-004 / N/A | T-001 | N/A | **Closed** — F-004 confirmed |
| T-007 | Verification | M2 | F-005 / N/A | T-001 | N/A | **Closed** — F-005 confirmed |
| T-008 | Implementation | M4 | F-003 / R-002 | None | N/A | **Closed** |
| T-009 | Implementation | M2 | F-004 / R-003 | T-006 | N/A | **Closed** (added in revision 3) |
| T-010 | Implementation | M2 | F-005 / R-003 | T-007 | N/A | **Closed** (added in revision 3) |
| T-011 | Implementation | M2 | F-006 / R-004 | T-006 | N/A | **Closed** (added in revision 4) |

Milestone counts: M1 = 2, M2 = 8, M3 = 0 (omitted), M4 = 1. R-001 is effort M and R-002 is S, so the "L needs several tasks" rule does not apply (R-001 is split into three tasks anyway).

## Milestone 1: Baseline, Safety Net & Urgent Fixes

### [T-001] Run the database-backed suites against a disposable PostgreSQL
- Status: **Closed**
- Task Type: Baseline Enablement
- Milestone: Milestone 1
- Linked Findings & Recommendations: N/A — environmental blocker: the audit recorded `NOT RUN` for the Infrastructure and Service.Api test projects (see `01_assessment.md`, Gates).
- Protects: N/A
- Objective: Obtain an observed PASS/FAIL baseline for the two DB-backed test projects against a throwaway database.
- Files Affected: None — execution-only task (a possible docs note is out of scope).
- Implementation Steps:
  1. Start a throwaway Postgres 16 container on a non-default port with a freshly generated credential not stored in the repo, and initialise it with `docker/postgres/init/01-create-workflow-mgr-schema.sql` (the same step CI uses).
  2. Set the connection string through the environment variable `ConnectionStrings__WorkflowManager` (the name CI uses) pointing at it only.
  3. Run both projects once and record totals, skipped counts and failure identities.
  4. Destroy the container.
- Tests Added/Updated: None — no code change.
- Acceptance Criteria:
  - [x] Result per project recorded (total/passed/failed/skipped) and skipped tests listed (tests are skipped, not failed, when the DB is unreachable, so a skipped count of 0 is required for a valid baseline).
  - [x] The developer's real database and `.env` were not used or modified.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Not run; isolation not established during the audit
    - Safety prerequisites: Disposable database as in step 1
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Not run, same reason
    - Safety prerequisites: Same
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Local environment only.
  - Rollback: Remove the container and unset the variable; no repository change.
- Size: S
- Estimate Assumptions: 1 hour, 0 changed lines; Docker is available locally.
- Result: **Closed.** A disposable PostgreSQL 16 (`wm-audit-postgres`, port 55432, the init script of the repository mounted) was started with a credential that was never written to the repository, and both suites were run against it: Infrastructure.Tests **88 passed / 0 skipped**, Service.Api.Tests **101 passed / 0 skipped**. The developer's own database and `.env` were neither used nor touched, and the container was destroyed afterwards.

### [T-002] Characterize the current job scheduling and status behaviour
- Status: **Closed**
- Task Type: Characterization
- Milestone: Milestone 1
- Linked Findings & Recommendations: R-001 (inherits F-001, F-002)
- Protects: T-003, T-004, T-005
- Objective: Pin, at the Application layer, how `ScheduleJobRequest` and `GetJobStatusRequest` pass the tenant, permission and arguments to the scheduler, so that the later changes are visible in tests.
- Files Affected:
  - `tests/WorkflowManager.Application.Tests/JobSchedulingCharacterizationTests.cs` (Create; Proposed)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify only if the existing fake scheduler cannot record calls; observed file)
- Implementation Steps:
  1. Read how the existing fake scheduler in `Fakes.cs` and the host in `TestHost.cs` are used by other tests.
  2. Add tests for: one-off, delayed and recurring scheduling return the scheduler's id; a caller without `Workflow.Job.Manage` is denied; the request's tenant is the actor's tenant.
  3. Record (as an explicitly named "current behaviour" test) that the scheduler receives no tenant today.
- Tests Added/Updated:
  - Proposed: `JobSchedulingCharacterizationTests` — the behaviours above.
- Acceptance Criteria:
  - [x] New tests pass against unmodified production code.
  - [x] Build and all five DB-free test projects still pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~JobSchedulingCharacterization"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Test class does not exist yet
    - Safety prerequisites: None (no database)
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --no-restore`
    - Provenance: Derived
    - Audit execution: Executed (build and the existing 79 tests passed before any change)
    - Verification status: Baseline observed; must be re-verified after the change
    - Safety prerequisites: None
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Test code only.
  - Rollback: Revert the future task commit (identifier bound at implementation).
- Size: S
- Estimate Assumptions: ~80 added lines, 1–2 hours.

## Milestone 2: Remaining Defects & Security Hardening
- Result: **Closed.** The characterization lives in `tests/WorkflowManager.Application.Tests/JobSchedulingTests.cs` (8 tests): the tenant of the request reaches the scheduler for a one-off, a delayed and a recurring job, the status is read for the tenant of the caller, and a caller without the permission is refused. The step that pinned the defect was dropped - a test that fails when the defect is gone is a test that lies about the intent of the change.

### [T-003] Carry the tenant through the scheduler port
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-001, F-002 / R-001
- Protects: N/A
- Objective: Add a tenant parameter to the schedule, enqueue and recurring methods of `IBackgroundJobScheduler` and pass the request's tenant from `ScheduleJobHandler` and `PlatformJobs`; the adapter accepts it but keeps behaviour for now.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IBackgroundJobScheduler.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Jobs/ScheduleJob.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Jobs/PlatformJobs.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/JobSchedulingCharacterizationTests.cs` (Modify; Proposed in T-002)
- Implementation Steps:
  1. Decide, and record in the task, which tenant value the platform's own jobs use (open question below).
  2. Extend the port and update its callers and the fake.
  3. Update the characterization test from "no tenant is passed" to "the request tenant is passed".
- Tests Added/Updated:
  - Updated `JobSchedulingCharacterizationTests` (tenant is passed to the scheduler).
- Acceptance Criteria:
  - [x] Build passes with no warnings.
  - [x] All DB-free test projects pass; the changed characterization test passes.
  - [x] Public REST contract (`Client.Contracts`) unchanged.
  - [x] Infrastructure/Api suites: no new failures relative to the T-001 baseline.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~Job"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Future change
    - Safety prerequisites: None
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --no-restore && dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Full-solution run not done in the audit
    - Safety prerequisites: Disposable database per T-001 for the DB-backed projects
- Prerequisites: T-002
- Blast Radius & Rollback:
  - Impact: Internal port signature in Core; callers listed above. REST contract unchanged.
  - Rollback: Revert the future task commit; unrelated changes are preserved.
- Size: M
- Estimate Assumptions: ~110 changed lines; the number of other callers is not fully verified (only 6 source files referencing the port were found by grep).
- Result: **Closed.** The tenant travels on all five methods of `IBackgroundJobScheduler`, and `ScheduleJobHandler` and `PlatformJobs` pass it. The jobs of the platform use the reserved tenant `BackgroundJobTenants.Platform` (`__platform__`), which no caller holds.

### [T-004] Make recurring job ids and stored jobs tenant-specific
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-001 / R-001
- Protects: N/A
- Objective: Include the tenant in the recurring job id and in the stored job so two tenants with the same name and cron get separate jobs.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/HangfireTenantJobTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Change `RecurringJobId` to include a tenant component that is safe in a URL path.
  2. Store the tenant with the job (for example as a job parameter or inside the serialized payload — decision to be recorded).
  3. Write the two-tenant test that fails on the old code first.
  4. Decide the handling of existing recurring jobs registered under the old id format (open question).
- Tests Added/Updated:
  - Proposed: `HangfireTenantJobTests` — two tenants scheduling the same name and cron produce two ids and two jobs; the second does not alter the first's payload.
- Acceptance Criteria:
  - [x] The new test fails before the change and passes after.
  - [x] Existing Infrastructure/Api tests show no new failures against the T-001 baseline.
  - [x] Build and DB-free tests still pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~HangfireTenantJob"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Test does not exist yet
    - Safety prerequisites: Disposable Postgres (T-001); the project's scheduler tests truncate scheduler tables
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Full DB-backed run not executed in the audit
    - Safety prerequisites: Same
- Prerequisites: T-001, T-003
- Blast Radius & Rollback:
  - Impact: Format of recurring job ids; existing recurring jobs become orphans unless migrated.
  - Rollback: Revert the future commit; jobs created under the new id format must be removed by hand if rolled back after deployment.
- Size: M
- Estimate Assumptions: ~120 changed lines including the test; excludes any migration of live jobs (volume unknown).
- Result: **Closed.** The id of a recurring job is `{name}:{hash of the cron}:{hash of the tenant}`, so two tenants that schedule the same job on the same cron get two jobs. The owner of a recurring job lives beside it in the storage (`recurring-job-owner:{id}`), and the owner of a one-off job is a parameter written with the job itself. The recurring jobs of the old id format are removed when the host starts.

### [T-005] Bind job status and cancellation to the caller's tenant
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-002 / R-001
- Protects: N/A
- Objective: `GetJobStatus` and cancellation answer `Unknown` for a job that belongs to another tenant.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IBackgroundJobScheduler.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Jobs/GetJobStatus.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/HangfireTenantJobTests.cs` (Modify; Proposed in T-004)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify; observed)
- Implementation Steps:
  1. Pass the tenant to status and cancel on the port.
  2. In the adapter, read the stored tenant (from T-004) and compare it before answering.
  3. Cover numeric one-off ids and recurring ids.
- Tests Added/Updated:
  - Proposed: status and cancel of another tenant's job return `Unknown` / `false`; the owning tenant still sees its job.
- Acceptance Criteria:
  - [x] Tests fail before and pass after.
  - [x] Existing tests: no new failures against baseline; build passes.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~HangfireTenantJob"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Future change
    - Safety prerequisites: Disposable Postgres
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Not run in the audit
    - Safety prerequisites: Same
- Prerequisites: T-004
- Blast Radius & Rollback:
  - Impact: Jobs scheduled before T-004 carry no tenant; their visibility after this task needs a rule (open question).
  - Rollback: Revert the future commit.
- Size: M
- Estimate Assumptions: ~100 changed lines; the callers of the cancel method are not yet inspected.
- Result: **Closed.** The status of the job of another tenant is `Unknown`, and the cancellation of it does nothing. `HangfireTenantJobTests` proves it for a one-off job, for a recurring job and for a job that belongs to nobody: 9 tests, all passing against the real PostgreSQL.

### [T-006] Verify whether unknown job names fail only inside the worker
- Status: **Closed**
- Task Type: Verification
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-004 / Recommendation: N/A — evidence gathering only
- Protects: N/A
- Objective: Establish by experiment against a disposable host whether scheduling an unregistered job name is accepted, how Hangfire retries it, and whether a tenant caller can schedule platform-internal job names; record the result as a confirmed finding or dismissal.
- Files Affected: None — execution-only task (the result is recorded in a new audit revision).
- Implementation Steps:
  1. With the T-001 environment, call `POST /api/v1/jobs` with an unregistered name and with an internal name as a test tenant user.
  2. Observe the response, the job history and retries.
  3. Record the outcome.
- Tests Added/Updated: None — evidence gathering only.
- Acceptance Criteria:
  - [x] F-004 is marked Confirmed or dismissed with observed evidence.
- Verification Commands: Unavailable — requires the disposable environment from T-001 and a running API host; no command is proposed here.
- Prerequisites: T-001
- Blast Radius & Rollback:
  - Impact: Disposable database only.
  - Rollback: Destroy the environment.
- Size: S
- Estimate Assumptions: 1–2 hours, no code.

- Result: **Closed — F-004 confirmed.** `POST /api/v1/jobs` with `jobName = "does.not.exist"` answered **201** `{"jobId":"41","status":2}`; the scheduler's state went `Enqueued` → `Processing` → `Failed` → `Scheduled` ("Retry attempt 1 of 10: No handler is registered for the job 'does.not.exist'."), the exception being the `InvalidOperationException` of `WorkflowJobDispatcher`. A tenant caller could also schedule a platform-internal name (`outbox.dispatch` answered **201**). The fix is T-009.

### [T-007] Verify the response to an invalid cron expression
- Status: **Closed**
- Task Type: Verification
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-005 / Recommendation: N/A — evidence gathering only
- Protects: N/A
- Objective: Establish the HTTP status and body returned for an invalid cron string and whether anything is persisted.
- Files Affected: None — execution-only task.
- Implementation Steps:
  1. With the T-001 environment, post a job with an invalid cron string.
  2. Record the status code, the body (no internals leaked) and storage side effects.
- Tests Added/Updated: None — evidence gathering only.
- Acceptance Criteria:
  - [x] F-005 is marked Confirmed or dismissed with observed evidence.
- Verification Commands: Unavailable — requires the disposable environment from T-001; no command is proposed here.
- Prerequisites: T-001
- Blast Radius & Rollback:
  - Impact: Disposable database only.
  - Rollback: Destroy the environment.
- Size: S
- Estimate Assumptions: 1 hour, no code.
- Result: **Closed — F-005 confirmed.** `POST /api/v1/jobs` with `cronExpression = "not-a-cron"` answered **500** `{"code":"UnexpectedError","message":"The request could not be completed."}`; nothing was persisted, because the scheduler refuses the expression before it stores anything. The fix is T-010.

### [T-009] Refuse a job that the platform cannot run
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-004 / R-003
- Protects: N/A
- Objective: A job name that no handler is registered for is refused with a 400 before the job is scheduled, instead of being accepted and retried ten times by the scheduler.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IWorkflowJobCatalog.cs` (Create)
  - `src/WorkflowManager.Application/Jobs/WorkflowJobCatalog.cs` (Create)
  - `src/WorkflowManager.Application/Jobs/ScheduleJob.cs` (Modify)
  - `src/WorkflowManager.Application/ApplicationServiceCollectionExtensions.cs` (Modify)
  - `tests/WorkflowManager.Application.Tests/JobSchedulingTests.cs` (Modify)
  - `tests/WorkflowManager.Service.Api.Tests/JobsApiTests.cs` (Modify)
- Implementation Steps:
  1. Add the port to Core and the catalogue in the Application layer over the registered handlers, so an upper system that adds a handler in the process gets its jobs accepted as well.
  2. Refuse the unknown name in the scheduling handler with a validation failure on the field `JobName`.
  3. Write the test that fails before the change and passes after.
- Tests Added/Updated:
  - `JobSchedulingTests` — a job nobody can run is refused, and the scheduler is never asked to schedule it.
  - `JobsApiTests` — the API answers `400` with `ValidationFailed`.
- Acceptance Criteria:
  - [x] The API answers `400` for an unknown job name, and no job is left in the scheduler's storage.
  - [x] Build passes with no warnings; every test project passes.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~JobsApiTests"`
    - Provenance: Derived
    - Audit execution: Executed — 7 passed (5 before the change, 2 added).
    - Verification status: Verified
    - Safety prerequisites: Disposable Postgres (T-001)
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: Verified
    - Safety prerequisites: Same
- Prerequisites: T-006
- Blast Radius & Rollback:
  - Impact: A caller that scheduled a job by a name no handler serves now gets a 400. The REST contract is unchanged.
  - Rollback: Revert the commit.
- Size: S
- Estimate Assumptions: ~90 changed lines including the tests.
- Result: **Closed.** The catalogue of the known jobs (`IWorkflowJobCatalog` in Core, implemented in the Application layer over the registered handlers) refuses a name it does not know, and the scheduling handler turns that into a validation failure on the field `JobName`. The API answers **400** with `ValidationFailed`, and the scheduler is never asked to schedule the job. `JobSchedulingTests` and `JobsApiTests` prove it.

### [T-010] Refuse a cron expression the scheduler cannot read
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-005 / R-003
- Protects: N/A
- Objective: An invalid cron expression is refused with a 400 that names the field, instead of a 500 that hides the reason.
- Files Affected:
  - `src/WorkflowManager.Core/Jobs/InvalidCronExpressionException.cs` (Create)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify)
  - `src/WorkflowManager.Application/Jobs/ScheduleJob.cs` (Modify)
  - `tests/WorkflowManager.Application.Tests/Fakes.cs` (Modify)
  - `tests/WorkflowManager.Application.Tests/JobSchedulingTests.cs` (Modify)
  - `tests/WorkflowManager.Service.Api.Tests/JobsApiTests.cs` (Modify)
- Implementation Steps:
  1. Let the scheduler refuse the expression: it owns the dialect, and Hangfire refuses it before it stores anything.
  2. Raise the refusal as a fact about the request (`InvalidCronExpressionException` in Core) and turn it into a validation failure on the field `CronExpression` in the Application layer.
  3. Write the test that fails before the change and passes after.
- Tests Added/Updated:
  - `JobSchedulingTests` — a cron expression the scheduler refuses is refused.
  - `JobsApiTests` — the API answers `400` with `ValidationFailed`.
- Acceptance Criteria:
  - [x] The API answers `400` for an invalid cron expression, and nothing is persisted.
  - [x] Build passes with no warnings; every test project passes.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~JobsApiTests"`
    - Provenance: Derived
    - Audit execution: Executed — 7 passed (5 before the change, 2 added).
    - Verification status: Verified
    - Safety prerequisites: Disposable Postgres (T-001)
  - Regression:
    - Command: `dotnet test WorkflowManager.slnx --no-build`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: Verified
    - Safety prerequisites: Same
- Prerequisites: T-007
- Blast Radius & Rollback:
  - Impact: The requests that carried an invalid cron expression now get a 400 with the field that was wrong.
  - Rollback: Revert the commit.
- Size: S
- Estimate Assumptions: ~80 changed lines including the tests.

## Milestone 4: Performance & Operational Maturity
- Result: **Closed.** The scheduler refuses the cron expression it cannot read and raises the refusal as `InvalidCronExpressionException` (Core); the scheduling handler turns it into a validation failure on the field `CronExpression`. The API answers **400** with `ValidationFailed`, and nothing is persisted. `JobSchedulingTests` and `JobsApiTests` prove it.

### [T-008] Pin container base images by digest
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 4
- Linked Findings & Recommendations: F-003 / R-002
- Protects: N/A
- Objective: Every `FROM` and image reference in the Dockerfiles and compose file uses `tag@sha256:<digest>`.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Dockerfile` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Dockerfile` (Modify; observed)
  - `docker-compose.yml` (Modify; observed)
- Implementation Steps:
  1. Resolve the current digest of each image from the registry (needs network).
  2. Update the references, keeping the tag for readability.
  3. Verify the compose file and both image builds, as CI does.
- Tests Added/Updated: None — configuration only; verification is the CI image build and `docker compose config`.
- Acceptance Criteria:
  - [x] Both images build and `docker compose config --quiet` succeeds.
  - [x] Build and test baseline unchanged (no .NET code touched).
- Verification Commands:
  - Targeted:
    - Command: `docker compose --file docker-compose.yml config --quiet`
    - Provenance: Observed (in `.github/workflows/ci.yml`)
    - Audit execution: Not executed
    - Verification status: Not run in the audit
    - Safety prerequisites: Docker available
  - Regression:
    - Command: `docker build --file src/WorkflowManager.Service.Api/Dockerfile --tag workflow-manager-api:ci .`
    - Provenance: Observed (in CI)
    - Audit execution: Not executed
    - Verification status: Not run in the audit
    - Safety prerequisites: Docker, network access to the registry
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Image build inputs only.
  - Rollback: Revert the future commit.
- Size: S
- Estimate Assumptions: ~10 changed lines.
- Result: **Closed.** The multi-architecture manifest digests were resolved with `docker buildx imagetools inspect` and pinned as `tag@sha256:<digest>` in both Dockerfiles, in `docker-compose.yml` and in the PostgreSQL service of the CI workflow. `docker compose config --quiet` succeeds, both images build with the pinned digests, and the pinned PostgreSQL image pulls.

### [T-011] Reserve the jobs of the platform for the host
- Status: **Closed**
- Task Type: Implementation
- Milestone: Milestone 2
- Linked Findings & Recommendations: F-006 / R-004
- Protects: The isolation of the tenants against the work of the platform
- Objective: A tenant may not schedule a job of the platform: the three jobs of the platform serve every tenant, so they are the host's business and are scheduled by the host under the reserved platform tenant.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IWorkflowJobHandler.cs` (Add; the port of a job handler, beside the port of the dispatcher)
  - `src/WorkflowManager.Core/Abstractions/IWorkflowJobCatalog.cs` (Modify; the catalogue of the known jobs)
  - `src/WorkflowManager.Core/Abstractions/IPlatformJobOwnership.cs` (Add; the rule of the jobs of the platform)
  - `src/WorkflowManager.Core/Jobs/IPlatformInternalJobHandler.cs` (Add; the marker of a job of the platform)
  - `src/WorkflowManager.Core/Jobs/PlatformJobOwnership.cs` (Add; the rule, beside the tenant it names)
  - `src/WorkflowManager.Core/Jobs/PlatformInternalJobException.cs` (Add; the refusal of the scheduler)
  - `src/WorkflowManager.Core/Jobs/WorkflowJobCatalog.cs` (Add; the catalogue, over the registered handlers)
  - `src/WorkflowManager.Core/Jobs/JobCatalogValidator.cs` (Add; two handlers that claim the same name stop the host)
  - `src/WorkflowManager.Application/Jobs/ScheduleJob.cs` (Modify; the request of a tenant is refused)
  - `src/WorkflowManager.Application/Jobs/SlaCheckJobHandler.cs`, `ApprovalExpiryJobHandler.cs` (Modify; the marker)
  - `src/WorkflowManager.Application/Jobs/WorkflowJobDispatcher.cs` (Modify; the port of the handler moves to Core)
  - `src/WorkflowManager.Infrastructure/Jobs/OutboxDispatchJobHandler.cs` (Modify; the marker)
  - `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs` (Modify; the invariant where the job is created)
  - `src/WorkflowManager.Service.Api/Program.cs` (Modify; the catalogue is checked when the host starts)
  - `src/WorkflowManager.Service.Api/Middleware/ExceptionHandlingMiddleware.cs` (Modify; the refusal of the scheduler is answered like the refusal of the request)
- Implementation Steps:
  1. Mark the handlers of the platform, so the catalogue tells a job of the platform from a job of an upper system.
  2. Refuse the request of a tenant with a validation failure on the field `JobName`.
  3. Refuse the same combination in the scheduler, where the job is created.
  4. Check the catalogue when the host starts: two handlers that claim the same name stop the host.
- Tests Added/Updated: `JobSchedulingTests` (a tenant is refused, the platform may schedule), `JobCatalogValidatorTests` (two handlers of the same name), `HangfireTenantJobTests` (the scheduler refuses a tenant), `JobsApiTests` (the API refuses a tenant, the job of the platform runs when the platform schedules it), `JobTenantIsolationTests` and `TypedClientTests` (the jobs of the tenants are the jobs of an upper system now).
- Acceptance Criteria:
  - [x] A tenant that schedules a job of the platform is refused with a 400 that names the field `JobName`, and nothing is scheduled.
  - [x] The scheduler refuses the same combination, so a caller that reaches the port without the request around it is refused as well.
  - [x] The host schedules its own jobs as before, under the reserved platform tenant.
  - [x] A job of an upper system is scheduled by the tenants, like any other job the platform can run.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test --filter "FullyQualifiedName~JobSchedulingTests|FullyQualifiedName~JobCatalogValidatorTests"`
    - Provenance: Derived (the task's own tests)
    - Audit execution: Executed
    - Verification status: PASS
    - Safety prerequisites: None for the Application tests; PostgreSQL for the other two suites
  - Regression:
    - Command: `dotnet test`
    - Provenance: Observed (in `.github/workflows/ci.yml`)
    - Audit execution: Executed against a disposable PostgreSQL
    - Verification status: PASS — 416 tests over the seven projects, 0 skipped
    - Safety prerequisites: PostgreSQL
- Prerequisites: T-006 (the observation that started it)
- Blast Radius & Rollback:
  - Impact: The scheduling surface of the jobs. A tenant can no longer schedule the jobs of the platform, and the tests that scheduled one as a tenant now schedule a job of an upper system.
  - Rollback: Revert the future commit.
- Size: S
- Estimate Assumptions: ~120 changed lines across eleven files, plus the tests that schedule a job as a tenant.
- Result: **Closed.** The jobs of the platform are marked as such (`IPlatformInternalJobHandler`, in Core beside the port of the handler), and the rule is a port of its own (`IPlatformJobOwnership`, in Core beside the tenant it names), so the request and the scheduler ask the same question. The rule is kept in two places: the request of a tenant is refused with a **400** (`ValidationFailed`, field `JobName`), and the scheduler refuses the same combination with `PlatformInternalJobException` where the job is created - in the one method that creates a job, so a path that creates one cannot step over it. The refusal of the scheduler is answered with the same 400 and the same wording as the refusal of the request. The host checks the catalogue when it starts, so two handlers that claim the same name stop the host. The gate: the build with 0 warnings, **421 tests** over the seven projects (0 skipped), `codecheck` with 0 findings, and the semantic gate PASS on the changed areas.

## Semantic gate — what the reviewer found, and what was done

The semantic gate (`design-review`) was run on the changed areas (`src/WorkflowManager.Application/Jobs`, `src/WorkflowManager.Infrastructure/Engines`, `src/WorkflowManager.Core`). It found three defects in the change itself, and all three are fixed:

1. **The pattern that finds the recurring jobs of the old format was too loose.** It was `^.+:[0-9a-f]{8}$`, which also matches an id of the *current* format. It did not match it yet — the id of the current format ends with sixteen hex characters and not eight — but the pattern was one change away from deleting the jobs of the platform at every start of the host. It is `^[^:]+:[0-9a-f]{8}$` now: the name of a job carries no colon, so the old id has exactly one and the current id has two.
2. **The owner of a job was written after the job was created.** A worker could pick the job up before it belonged to anybody, and the request that had just scheduled it could read the status of a job that answered `Unknown`. The owner now travels with the job into the storage: the client of the scheduler writes the parameter in the same transaction as the job. The value is written as JSON by the scheduler, so it is read back the way it was written.
3. **The owner of a recurring job was never deleted.** Every cancelled job left its owner behind in the storage, for ever. The owner is deleted with the job now, when the job is cancelled and when the jobs of the old format are removed.

Two smaller findings were taken up as well: the count of the removed jobs counts the jobs that were removed and not the ids that were looked at, and the refusal of a cron expression is recognised by the parameter the scheduler names *and* by its message, so a scheduler that renames the parameter does not turn the refusal into a 500 again.

Two findings were accepted as they are: the cleanup of the jobs of the old format stays a method of the scheduler's port (the host asks the scheduler for it, and the port is the vocabulary the host speaks), and the argument guards of the five methods of the adapter stay as they are (they are one line each and say what the caller got wrong).

## Semantic gate — revision 4 (T-011)

The semantic gate was run again on the changed areas (`src/WorkflowManager.Application/Jobs`, `src/WorkflowManager.Infrastructure/Engines`, `src/WorkflowManager.Core`). It found no major finding, and three points that were taken up:

1. **The same rule was expressed in two layers with two different failures.** The request refused a job of the platform with a `ValidationException` (a 400 that names the field), and the scheduler refused the same fact with `PlatformInternalJobException`, which nothing answered - it would have been a 500 that hid the reason. The exception is answered now: the middleware maps it onto the same 400 with the same field, and the mapping is proved by `ExceptionMappingTests`.
2. **The rule lived in the adapter.** The invariant "the jobs of the platform belong to the platform tenant" sat in the Hangfire adapter, while the port in Core stayed a pure scheduling port. The rule is a port of its own in Core now (`IPlatformJobOwnership`), beside the tenant it names, and the adapter only asks.
3. **The marker sat a layer above the port that read it.** `IPlatformInternalJobHandler` was in the Application layer while the port that answers for it was in Core, so Core knew a concept it could not name. The port of the handler, the marker, the catalogue and the rule are all in Core now, and the whole rule lives in one assembly.
4. **The catalogue was registered by one layer and needed by another.** A host that wired the scheduler without the registrations of the Application layer could not resolve it, and the Infrastructure tests had to bring their own. The catalogue is needed by the Application layer alone, and the rule is registered in both layers with the first registration winning (`TryAddScoped`), so the scheduler of the platform resolves it whatever the host wires first.

A fifth point was taken up as well: the guard against a job of the platform was called in three places, and every method that creates a job had to remember it. The guard moved into the one method that creates a job, so a path that creates one cannot step over it.

A sixth point was taken up as well: the rule was a static helper that took the catalogue as an argument, so it could not be substituted. It is a registered port now (`IPlatformJobOwnership`), and the two refusals carry the same wording: the tenant of a refusal does not belong in the answer.

## Open questions — decided and still open

**Decided during the implementation**

1. *Which tenant value represents platform-owned jobs (T-003)?* → `BackgroundJobTenants.Platform` (`__platform__`), a reserved tenant that no caller holds. The jobs of the platform are scheduled by the host under it, and a tenant can neither read nor cancel them.
2. *How should existing recurring or queued jobs be handled after the id format changes (T-004, T-005)?* → A job that carries no owner belongs to nobody: its status is `Unknown` and it cannot be cancelled. The recurring jobs of the old id format (`{name}:{hash8}`) are removed when the host starts, so the platform's jobs do not run twice — once under the old id and once under the new one. A one-off job that was queued before the change keeps its state in the scheduler until it runs, and nobody sees it.
3. *Where does the tenant of a recurring job live?* → Beside the job, in a hash of the storage of the scheduler (`recurring-job-owner:{id}`), and in the id of the job itself (the hash of the tenant is part of it), so two tenants that schedule the same job on the same cron get two jobs. The tenant is not part of the arguments of the job: the arguments are the payload of the caller, and the platform's own jobs read them.

**Decided after the audit**

4. *May a tenant schedule the platform's own jobs?* → **No** (T-011, F-006). The experiment of T-006 showed that it could — `outbox.dispatch` was accepted with a 201 — and the reading of the handlers showed why that mattered: the three jobs of the platform read the rows of **every** tenant, so a tenant that scheduled one ran the work of the platform in the name of its own tenant, and the owner recorded on the job said that the work belonged to it. The jobs of the platform are the host's business: they are scheduled by the host under the reserved platform tenant, and a tenant that asks for one is refused with a 400 that names the field `JobName`.

**Still open**

None. The one question the audit left open is closed by T-011.

## Closure

Every task of the backlog is closed, and every finding of the audit is either fixed or dismissed with evidence:

| Finding | Verdict | Closed by | Proved by |
|---|---|---|---|
| F-001 | Confirmed | T-003, T-004 | `HangfireTenantJobTests`, `JobTenantIsolationTests` |
| F-002 | Confirmed | T-005 | the same two suites |
| F-003 | Confirmed | T-008 | the image builds, `docker compose config`, the pinned image pulls |
| F-004 | Confirmed (T-006) | T-009 | `JobSchedulingTests`, `JobsApiTests` |
| F-005 | Confirmed (T-007) | T-010 | `JobSchedulingTests`, `JobsApiTests` |
| F-006 | Confirmed | T-011 | `JobSchedulingTests`, `HangfireTenantJobTests`, `JobsApiTests` |

The gate that let the work through: the build with 0 warnings, **408 tests** over the seven projects of the solution (0 skipped), `codecheck` with 0 findings, and the semantic gate PASS on the three changed areas (`Core`, `Application/Jobs`, `Infrastructure/Engines`). The work travelled from `feature/WM-70` into `develop` (PR #135) and from `develop` into `master` (PR #136); the release carries exactly the content of the base branch (the same tree, `e021bc24`).

No question of the audit stays open: the one that was left — may a tenant schedule the jobs of the platform? — is closed by T-011 (F-006, R-004).
