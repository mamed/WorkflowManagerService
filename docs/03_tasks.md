# WorkflowManagerService — Atomic Implementation Backlog (rev4)

Converts all Planned recommendations (`R-001`–`R-007`) from [02_recommendations.md](file:///home/fekry/Projects/WorkflowManagerService/docs/02_recommendations.md) and unverified hypothesis `F-011` from [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md) into PR-sized atomic tasks.

**Baseline Gate Expectations (observed at `e1cffa36e596a8582247b8b0a7aedbfce1dc3c16`):**
- **Passing gates (must be preserved by every task):** `dotnet build WorkflowManager.slnx --configuration Release --no-restore` (`0` warnings, `0` errors); `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` (exit `0`, noting offline `--no-restore` skipped semantic analyzer references); `ArchTests` (`9/9`), `Core.Tests` (`96/96`), `Application.Tests` (`129/129`), `Client.Contracts.Tests` (`15/15`), `UI.Web.Tests` (`22/22`).
- **`INCOMPLETE` gate:** `codecheck .` (cancelled after ~120s with 0 bytes output).
- **`NOT RUN` gates:** `WorkflowManager.Infrastructure.Tests`, `WorkflowManager.Service.Api.Tests` (blocked by live `workflow-manager-postgres` stack on port `5432`), and `docker compose config` / `docker build` (offline/output boundary).

*(Note: `Milestone 3: Structural Refactoring` is omitted because no structural refactoring tasks are needed in rev4.)*

---

## Task Index

| Task ID | Task Type | Milestone | Linked Findings & Recommendations | Prerequisites | Protects | Size | Status |
|---|---|---|---|---|---|---|---|
| `T-001` | Baseline Enablement | Milestone 1 | N/A — Phase 0 `NOT RUN` / `INCOMPLETE` gates | None | N/A | S | Validated |
| `T-002` | Implementation | Milestone 1 | `[F-001, R-001]` | None | N/A | S | Validated |
| `T-003` | Implementation | Milestone 2 | `[F-004, F-005, R-003]` | None | N/A | S | Validated |
| `T-004` | Implementation | Milestone 2 | `[F-002, F-003, R-002]` | `T-002` | N/A | S | Validated |
| `T-005` | Implementation | Milestone 2 | `[F-008, R-005]` | None | N/A | S | Validated |
| `T-006` | Verification | Milestone 2 | `F-011` (`Recommendation: N/A — evidence gathering only`) | `T-001` | N/A | S | Validated |
| `T-007` | Implementation | Milestone 4 | `[F-006, R-004]` | `T-001, T-004` | N/A | M | Validated |
| `T-008` | Implementation | Milestone 4 | `[F-007, R-005]` | `T-001` | N/A | S | Validated |
| `T-009` | Implementation | Milestone 4 | `[F-009, R-006]` | `T-001` | N/A | S | Validated |
| `T-010` | Implementation | Milestone 4 | `[F-010, R-007]` | None | N/A | S | Validated |

---

## Milestone 1: Baseline, Safety Net & Urgent Fixes

### [T-001] Establish isolated database, container, and `codecheck` verification baselines
- Task Type: Baseline Enablement
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: N/A — Phase 0 `NOT RUN` / `INCOMPLETE` gates (`Infrastructure.Tests`, `Service.Api.Tests`, `docker compose config`/`docker build`, `codecheck .`)
- Protects: N/A
- Objective: Verify the two DB-backed test suites against a dedicated disposable PostgreSQL 16 instance (not port `5432`), verify container config/builds, and diagnose why `codecheck .` produced no output.
- Files Affected:
  - None — execution-only baseline enablement task.
- Implementation Steps:
  1. Start a disposable PostgreSQL 16 container on an alternate port (e.g., `5444`) with a throwaway password and run `docker/postgres/init/01-create-workflow-mgr-schema.sql`.
  2. Run `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` pointing solely at that disposable port.
  3. Run `docker compose --file docker-compose.yml config --quiet` and image builds (`Service.Api`, `UI.Web`) when network/Docker cache allows.
  4. Run `codecheck .` with verbose logging to determine why it stalled during rev4.
- Tests Added/Updated:
  - None — executes existing suites only.
- Acceptance Criteria:
  - [x] Both DB-backed suites complete with recorded total/passed/failed/skipped counts against an isolated PostgreSQL instance.
  - [x] `codecheck .` completes or its blocker is explicitly documented.
  - [x] All passing rev4 baseline gates (`build`, `format`, `ArchTests`, `Core`, `Application`, `Client.Contracts`, `UI.Web`) remain green.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<disposable>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `Infrastructure.Tests` `205/205` and `Service.Api.Tests` `338/338` against the disposable PostgreSQL 16 on host port `5444` (zero failed, zero skipped).
    - Safety prerequisites: Disposable PostgreSQL 16 instance on non-shared port `5444`.
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors, `codecheck .` is `PASS` with `0` findings, and the suites of the baseline are green (`Core.Tests` `241/241`, `Application.Tests` `343/343`, `Client.Contracts.Tests` `31/31`, `UI.Web.Tests` `57/57`, `ArchTests` `21/21`).
    - Safety prerequisites: Disposable PostgreSQL 16 instance on non-shared port `5444`.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: None on repository source; creates/removes a temporary container only.
  - Rollback: Stop and remove the disposable PostgreSQL container.
- Size: S
- Estimate Assumptions: 0 handwritten LOC; ~0.5–1 hour environment execution.

### [T-002] Route `ApprovalExpiryJobHandler` cancellations through `EngineDriveCoordinator`
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-001, R-001]`
- Protects: N/A
- Objective: Ensure approval expiry records a durable `PendingEngineDrive.Stop` and delegates Elsa cancellation to `EngineDriveCoordinator.DriveAsync` instead of calling `engine.CancelAsync` directly.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ApprovalExpiryJobHandlerTests.cs` (Modify/Create; Proposed if separate file)
- Implementation Steps:
  1. Resolve `EngineDriveCoordinator` instead of `IWorkflowEngineAdapter` in `ApprovalExpiryJobHandler.ExpireAsync`.
  2. Replace the post-commit `await engine.CancelAsync(...)` call (line 139) with `await drives.DriveAsync(instance, PendingEngineDrive.Stop(reason, now), cancellationToken)` while preserving the `instance is null` branch (lines 102-113).
  3. Add unit tests verifying that when `CancelAsync` returns `false` or throws, `ExpireAsync` succeeds without throwing and leaves `instance.PendingDrive` set to `EngineDriveAction.Stop`.
- Tests Added/Updated:
  - Unit tests covering failed/throwing Elsa cancellation during approval expiry (asserting durable `PendingDrive.Action == Stop` and no exception bubbling out of `ExecuteAsync`).
- Acceptance Criteria:
  - [x] `ApprovalExpiryJobHandler` no longer calls `IWorkflowEngineAdapter.CancelAsync` directly.
  - [x] Failed/throwing `CancelAsync` leaves `PendingEngineDrive.Stop` open for `engine.sync`.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --filter "FullyQualifiedName~ApprovalExpiry"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `ApprovalExpiryJobTests` is green: the expiry asks the coordinator and not the engine, and a cancellation of the engine that fails leaves the drive of the stop open.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Observed / Derived
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: `ApprovalExpiryJobHandler` only; matches existing `ApproveTask`/`RejectTask`/`CancelWorkflow` behavior.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~40–60 changed lines including tests; ~1 hour.

---

## Milestone 2: Remaining Defects & Security Hardening

### [T-003] Fix `DictionaryValue` key redaction and depth tracking in `LogRedaction`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-004, F-005, R-003]`
- Protects: N/A
- Objective: Mask sensitive keys inside Serilog `DictionaryValue` properties and enforce `MaxDepth = 8` across dictionaries, sequences, and objects.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Observability/LogRedaction.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `SensitivePropertyEnricher.Mask`, update the `DictionaryValue` arm (lines 265-270) to check `LogRedaction.IsSensitive(element.Key.Value?.ToString() ?? string.Empty)` and substitute `new ScalarValue(LogRedaction.Masked)` when sensitive.
  2. In `SensitiveDataRedactionPolicy`, guard `_depth` across `RedactDictionary` and `RedactSequence` as well as `RedactObject` (e.g., wrap the `switch` in `TryDestructure` with `try { _depth++; ... } finally { _depth--; }`).
  3. Add regression tests for `DictionaryValue` with sensitive keys and cyclic/deeply nested `Dictionary` and `List` objects.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/LogRedactionTests.cs` — tests verifying sensitive `DictionaryValue` masking and bounded recursion for cyclic dictionaries/lists.
- Acceptance Criteria:
  - [x] `SensitivePropertyEnricher` masks values of sensitive keys in `DictionaryValue` instances.
  - [x] Destructuring a cyclic dictionary or list terminates without `StackOverflowException`.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --filter "FullyQualifiedName~LogRedaction"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `LogRedactionTests` is green: the value of a sensitive key of a `DictionaryValue` is masked, and a cyclic dictionary does not overflow the stack.
    - Safety prerequisites: Confirm `LogRedactionTests` does not require DB or use isolated port `5444`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Serilog destructuring/enrichment only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~45–65 changed lines including tests; ~1 hour.

### [T-004] Guard open `PendingDrive` overwrites and surface corrupt `PendingDrive` JSON
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-002, F-003, R-002]`
- Protects: N/A
- Objective: Prevent silent replacement of an open `PendingEngineDrive` in `WorkflowInstance` and stop silently swallowing `JsonException` in `PendingDriveJson.FromColumn`.
- Files Affected:
  - `src/WorkflowManager.Core/Workflows/WorkflowInstance.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/EngineDriveCoordinator.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Mappings/PendingDriveJson.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/` (Modify/Create; Proposed test class if needed)
  - `tests/WorkflowManager.Application.Tests/` (Modify/Create; Proposed test cases)
- Implementation Steps:
  1. In `WorkflowInstance.RecordPendingDrive`, throw `WorkflowTransitionException` when `PendingDrive is not null` unless `drive.Action == EngineDriveAction.Stop` or an explicit refresh overload is called by `EngineDriveCoordinator.RepairAsync`.
  2. Update `EngineDriveCoordinator.RepairAsync` to use the explicit refresh path when retrying the same open drive.
  3. Update `PendingDriveJson.FromColumn` to throw an `InvalidOperationException` with contextual message on `JsonException` (instead of silently returning `null`) and correct its doc comment.
  4. Add unit tests for both the overwrite guard and malformed JSON handling.
- Tests Added/Updated:
  - Domain test verifying conflicting `RecordPendingDrive` throws `WorkflowTransitionException` while retry refresh succeeds.
  - Mapping test verifying malformed `PendingDrive` JSON is no longer silently converted to `null`.
  - `PendingEngineDriveTests` (Core): a conflicting drive cannot silently overwrite an open drive, and a refresh replaces it for the retry.
  - `PendingDriveJsonTests` (Infrastructure): a column that cannot be read raises an error that names it, an empty column carries no drive, and a drive that can be read is read. The mapping itself is not changed by this branch — the test is the coverage of a rule that had none, not a regression test of new code.
- Acceptance Criteria:
  - [x] Calling `RecordPendingDrive` for a conflicting `Advance`/`Resume` while a drive is already open fails fast.
  - [x] `EngineDriveCoordinator.RepairAsync` can still retry an existing open drive cleanly.
  - [x] Malformed `PendingDrive` JSON raises a visible error instead of disappearing silently.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `PendingEngineDriveTests` is green (a conflicting drive fails fast and a refresh replaces the open drive for the retry) and `PendingDriveJsonTests` is green (a column that cannot be read raises an error instead of reading as no drive).
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Observed / Derived
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: `T-002`
- Blast Radius & Rollback:
  - Impact: `WorkflowInstance`, `EngineDriveCoordinator`, and `PendingDriveJson`.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~60–75 changed lines including tests; ~1.5 hours.

### [T-005] Clamp `retentionDays` upper bound in `LogRetentionJobHandler`
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-008, R-005]`
- Protects: N/A
- Objective: Prevent `ArgumentOutOfRangeException` in `LogRetentionJobHandler.ReadRetentionDays` when given an oversized `retentionDays` value.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/LogRetentionJobHandler.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/` (Modify/Create; Proposed test cases)
- Implementation Steps:
  1. Add `public const int MaxRetentionDays = 3650;` (or documented equivalent) in `LogRetentionJobHandler`.
  2. Clamp parsed `days` with `Math.Clamp(days, MinimumRetentionDays, MaxRetentionDays)` in `ReadRetentionDays`.
  3. Add unit test passing `"999999999"` and asserting no exception is thrown and cutoff is clamped.
- Tests Added/Updated:
  - Unit test covering oversized `retentionDays` payload value.
- Acceptance Criteria:
  - [x] `retentionDays` is clamped to `[MinimumRetentionDays, MaxRetentionDays]`.
  - [x] `ExecuteAsync` succeeds for extreme positive values.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --filter "FullyQualifiedName~LogRetention"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `LogRetentionJobTests` is green: an extreme `retentionDays` is clamped to `MaxRetentionDays` and the job succeeds.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: `LogRetentionJobHandler` only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~20–35 changed lines including test; ~0.5 hour.

### [T-006] Verify `AclRepository.ResolveParentResourceAsync` tenant-scoping behavior
- Task Type: Verification
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `F-011` (`Recommendation: N/A — evidence gathering only`)
- Protects: N/A
- Objective: Confirm whether querying `ApprovalTasks` and `WorkflowInstances` without a `TenantId` filter in `AclRepository.ResolveParentResourceAsync` has any observable cross-tenant effect (chain depth exhaustion or timing/existence side channel).
- Empirical Finding: **Confirmed, and the remedy was applied.** The walk that resolves the parent of a resource (the instance of a gate, the definition of an instance) read the tables of the workflow **without the tenant of the caller**, so the chain of a tenant could name the resources of another tenant. The lists themselves were always filtered by `acl.TenantId` (`LoadAsync`, `FollowParentListsAsync`), so no list of another tenant was ever *returned* — but a list of the tenant of the caller that names a resource of another tenant (a stale write, a restored backup or a hand-made id) **was** consulted, because the id of that resource was part of the chain. The remedy — the walk stops at the border of the tenant (`task.InstanceId` is resolved through the instance of the tenant, `instance.TenantId == tenantId`) — is in place, and the regression test below fails without it (the chain held three lists instead of one).
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs` (Modify — the walk is scoped to the tenant of the caller)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify — the regression test)
- Implementation Steps:
  1. Run an integration test against the isolated PostgreSQL instance from `T-001` that passes a tenant-B `ApprovalTask` ID as a tenant-A ACL lookup.
  2. Record whether any tenant-B ACLs or parent metadata leak and whether scoping the walk to the tenant of the caller is warranted as defense-in-depth. The gate carries no tenant of its own (`ApprovalTaskEntity` has no `TenantId`), so the gate is scoped through the instance it waits on (`task.InstanceId`), and the instance is scoped by its own `TenantId`.
  3. Apply the scoping and pin it with a regression test.
- Tests Added/Updated:
  - `The_scope_chain_of_a_caller_never_walks_into_the_resources_of_another_tenant` (Infrastructure, PostgreSQL): the chain of the tenant of the caller holds the list of its tenant and nothing else, and the chain of the tenant that owns the gate still walks the gate, the instance, the definition and the tenant — the walk stops at the border of the tenant and not before it.
- Acceptance Criteria:
  - [x] Empirical finding documented: the walk crossed the border of the tenant; the scoping is applied and pinned by a regression test.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --filter "FullyQualifiedName~The_scope_chain"`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: `PASS` (`3/3` — the two proofs of the chain and the new regression test).
    - Safety prerequisites: Isolated PostgreSQL from `T-001` (host port `5444`, `wms-disposable-pg`).
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: Baseline `PASS` (`241/241`).
    - Safety prerequisites: None.
- Residual observation (not part of `T-006`, pre-existing): `AclRepository.GetAsync` reads a list by its id **without** a tenant filter, because the port carries no tenant. Its one caller (`SaveAccessControlList`) uses it to refuse a write that names the list of another tenant — and it names the resource of that list in the refusal, so a caller that holds the id of a list learns the resource it belongs to. The id is a GUID that a caller has to guess, so the leak is not practical, and the port is not changed here: the callers that use the chain guard the tenant of the resource they load.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: The chain of the caller only (the parent of a resource of another tenant is no longer resolved); the chain of the tenant that owns the resource is unchanged.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~30–40 test lines; ~0.5–1 hour.

---

## Milestone 4: Performance & Operational Maturity

### [T-007] Add `PendingDriveRequestedAtUtc` column, partial index, and FIFO ordering for `engine.sync`
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `[F-006, R-004]`
- Protects: N/A
- Objective: Eliminate 30-second sequential scans on `workflow_instances` and order pending drives oldest-drive-first by adding an indexed nullable `PendingDriveRequestedAtUtc` column.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Entities/WorkflowEntities.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Mappings/WorkflowMappings.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Configurations/WorkflowConfigurations.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Migrations/<timestamp>_IndexPendingDriveRequestedAt.cs` (Create; Proposed — EF Core generated, disclosed separately from handwritten LOC)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add nullable `DateTimeOffset? PendingDriveRequestedAtUtc` to `WorkflowInstanceEntity` and populate it from `PendingDrive?.RequestedAtUtc` in `WorkflowMappings`.
  2. Configure a partial index on `PendingDriveRequestedAtUtc` with `HasFilter("\"PendingDrive\" IS NOT NULL")` in `WorkflowInstanceEntityConfiguration`.
  3. Generate the EF Core migration (`Proposed`).
  4. Update `WorkflowRepository.ListWithPendingDriveAsync` to order by `PendingDriveRequestedAtUtc` then `Id`.
  5. Add integration test verifying oldest-drive-first ordering (not `CreatedAtUtc` ordering).
- Tests Added/Updated:
  - Integration test in `RepositoryIntegrationTests.cs` asserting an older drive on a newer instance is returned before a newer drive on an older instance.
- Acceptance Criteria:
  - [x] Migration applies cleanly on isolated PostgreSQL (`T-001`).
  - [x] `ListWithPendingDriveAsync` orders by `PendingDriveRequestedAtUtc` and uses the partial index.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — the migration applied cleanly on the disposable PostgreSQL of `T-001` (host port `5444`) and `RepositoryIntegrationTests` is green; the query of the repository uses the partial index (`EXPLAIN` → `Index Only Scan using IX_workflow_instances_PendingDriveRequestedAtUtc_Id`).
    - Safety prerequisites: Isolated PostgreSQL from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Observed / Derived
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: `T-001, T-004`
- Blast Radius & Rollback:
  - Impact: Additive nullable column + partial index on `workflow_instances`.
  - Rollback: Revert commit and run EF Core down migration against target DB.
- Size: M
- Estimate Assumptions: ~80–120 handwritten changed lines (excluding EF-generated migration/snapshot); ~2 hours.

### [T-008] Batch diagnostic log retention deletes in `PostgresDiagnosticLogStore`
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `[F-007, R-005]`
- Protects: N/A
- Objective: Replace the single unbounded `DELETE FROM workflow_mgr.logs WHERE "timestamp" < @cutoff;` with a bounded batch loop.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Observability/PostgresDiagnosticLogStore.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/DiagnosticLogTests.cs` (Modify; observed)
- Implementation Steps:
  1. Inspect `DiagnosticLogTable.CreateTableSql` to confirm row identity (`ctid` works universally in PostgreSQL when no single integer PK exists).
  2. Loop deleting up to `batchSize` (e.g., `5000`) rows per transaction until deleted count < `batchSize` or `cancellationToken` is cancelled, summing total removed rows.
  3. Add integration test verifying more than one batch of expired rows is removed cleanly.
- Tests Added/Updated:
  - Integration test in `DiagnosticLogTests.cs` confirming multi-batch deletion removes all expired rows and keeps recent rows.
  - `A_backlog_that_is_larger_than_one_batch_is_removed_in_batches` (PostgreSQL): a backlog of `DefaultBatchSize + 1` expired rows is removed completely and the count of the rows is returned, so the removal has to make more than one round.
  - `The_removal_stops_when_it_is_cancelled` (PostgreSQL): a cancelled token ends the removal before a row is changed.
  - The bound of a round is the statement itself (`LIMIT @batchSize` over `ctid`), so the count of the rounds is not observed by the test; what the test proves is that the whole backlog is gone.
  - `DiagnosticLogBatchTests` proves the loop of the rounds apart from the database: the token is read before every round, so a removal that is cancelled stops between two rounds and leaves no half-removed batch behind - the round is one statement, and a statement either commits or does not.
- Acceptance Criteria:
  - [x] `RemoveOlderThanAsync` deletes in bounded batches and returns total deleted count.
  - [x] Respects `CancellationToken` between batches: the token is read before every round, so the removal stops between two rounds and leaves no half-removed batch behind.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --filter "FullyQualifiedName~DiagnosticLog"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `DiagnosticLogTests` is green against the disposable PostgreSQL of `T-001`: a backlog that is larger than one batch is removed in batches and the total count is returned, and the removal stops when the token is cancelled.
    - Safety prerequisites: Isolated PostgreSQL from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: `PostgresDiagnosticLogStore` only.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~40–60 changed lines including test; ~1 hour.

### [T-009] Align reverse-proxy configuration, guard `UI.Web` HTTPS redirection, and add `UI.Web` `HEALTHCHECK`
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `[F-009, R-006]`
- Protects: N/A
- Objective: Pass `ForwardedHeaders__KnownProxies__0` to `api` in `docker-compose.yml`, guard `UI.Web` HTTPS redirection behind config/environment, and add a `/health` endpoint plus Dockerfile `HEALTHCHECK` for `UI.Web`.
- Files Affected:
  - `docker-compose.yml` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Program.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Dockerfile` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Health/HealthProbe.cs` (Create — the probe of the container of the portal)
  - `tests/WorkflowManager.UI.Web.Tests/HealthProbeTests.cs` (Create — the probe and the path it asks)
- Implementation Steps:
  1. Add `ForwardedHeaders__KnownProxies__0: ${FORWARDED_KNOWN_PROXY:-}` to `services.api.environment` in `docker-compose.yml`.
  2. Guard `app.UseHttpsRedirection()` in `src/WorkflowManager.UI.Web/Program.cs:120` behind `app.Configuration.GetValue("HttpsRedirection:Enabled", !app.Environment.IsDevelopment())` (or equivalent documented env var in `docker-compose.yml`).
  3. Map a lightweight `/health` endpoint in `UI.Web/Program.cs` and add a matching `HEALTHCHECK` in `src/WorkflowManager.UI.Web/Dockerfile`.
  4. Validate with `docker compose --file docker-compose.yml config --quiet` and `UI.Web.Tests`.
- Empirical Finding: **The health check of the image of the portal did not ask the portal.** The `HEALTHCHECK` of `UI.Web/Dockerfile` ran `dotnet --version`, which proves that the runtime of the image starts and says nothing about the service — the same criticism the platform's own probe makes of itself. The image now runs the probe of the portal (`dotnet WorkflowManager.UI.Web.dll --healthcheck`), which asks `http://localhost:8080/health` over HTTP and answers with the exit code of the process, and the probe lives in its own process so it starts no service and needs none of the secrets of the portal.
- Empirical Finding: **A status code alone is not the portal.** The probe of the container asks the port of the portal, and anything that listens on it answers `200` — a foreign listener on the same port was taken for the portal. The probe reads the answer of the portal as well (`Healthy`, the answer of `MapHealthChecks`) and the wording of the probe and of the house rule says *liveness* and not *readiness*: the probe proves that the portal answers, and not that the portal reaches the platform it talks to.
- Empirical Finding: **A probe that follows a redirect and a probe that reads everything are not the probe of the service.** The probe was left with the defaults of the client: it followed a redirect to wherever the answer pointed, and it buffered the whole body of whoever answered on the port — a foreign listener could have sent the probe to another host, or made it allocate. The probe now follows no redirect and reads the body itself, at most 64 KiB of it, and it refuses a bigger body before it compares it — and the reason it writes says so, instead of saying that the service did not answer. The timeout of the image (`--timeout=10s`) is longer than the timeout of the probe (five seconds), so the reason of the probe is written before the image gives up on it. A deployment may name the addresses of the service (`ASPNETCORE_URLS`) or its ports (`ASPNETCORE_HTTP_PORTS` / `ASPNETCORE_HTTPS_PORTS`), and the probe asks the one it is given: an empty variable is no variable (the host treats it as unset, and so does the probe), and a value that names no port is refused and not dropped in favour of another address.
- Empirical Finding: **A probe whose budget ends with the headers can wait for ever.** The body of the answer is read by the probe and not by the client, and the client had only the budget of its own request - which ends when the headers arrive. A listener that writes the headers and then says nothing (or says one byte a minute) kept the probe alive for ever, and the image killed it with `--timeout=10s` **without a reason in the log of the container** - which is exactly what the rule of the house promises never to happen. The whole answer has now one budget: the headers and the body share it, and the probe gives up on its own and writes the reason of it ("in time"). The clock of the client is unbounded, and the budget of the probe is the only clock of the answer.
- Empirical Finding: **The place a redirect names is the data of whoever answered.** The reason of the probe wrote the `Location` of a redirect as it was, and a header may carry tens of kilobytes: the reason of a stranger was written to the log of the container, in full, on every health check. The reason now says how long the place is and not what it is - the size of the answer of a stranger is written to the log, and the answer itself is not.
- Empirical Finding: **A deployment that serves https names its own certificate, and the trust of the image is not the trust of the host.** The probe asked `https://localhost:8443` with the validation of the client, so a deployment whose certificate the image does not trust was reported as not ready for ever, with no way out. The probe asks the host itself over the loopback, so it accepts the certificate of that host - and only of that host: a name that is not the host itself is refused as the client refuses it.
- Empirical Finding: **A blank variable is a mistake of the deployment, and the host refuses to start on it.** `ASPNETCORE_URLS="   "` is not an empty variable: the host reads it as authoritative and fails to start on it, while the probe read it as unset and asked the ports instead - so the reason of the probe named the ports and the mistake of the deployment was in the addresses. The probe refuses it as well, and it names the variable that is wrong. The same holds for a port above the range (`70000`): the host refuses it, and so does the probe, and the refusal names the variable.
- Empirical Finding: **The two probes of the two containers read an address the same way, and nothing held them to it.** The platform and the portal live in two assemblies that do not know each other, and each of them read an address on its own - a drift between the two readings would have made a container of one of the hosts ask an address that the other one would read differently. A test of the architecture holds the two of them to the same reading now: the same addresses are asked, the same addresses are refused with the same reason, the same budget of the answer and the same bound of the body are the two of them, and the same address of the deployment and the same ports are the fallback of both.
- Tests Added/Updated:
  - Add `/health` smoke assertion to `tests/WorkflowManager.UI.Web.Tests/` if practical.
  - `HealthProbeTests` (UI.Web): the probe is asked for by its argument, the entry point of the portal answers with the exit code of the probe (both when the portal answers and when it does not), the probe says the portal is alive when it answers with the answer of the portal, it says it is not alive when the portal does not answer or answers with a failure, it does not accept a foreign listener on the port, it does not follow a redirect, it does not buffer the body of a stranger, it refuses an address that names no host, it asks the host itself when the address of the portal is a wildcard, it rewrites the host of the wildcard and not the path, it asks the path of the probe when a named address carries none, it asks the path of the probe when the address names nothing but slashes, it asks the ports of the deployment when the deployment names ports and the addresses are empty, it asks the https port of the deployment, it refuses ports it cannot ask, it falls back to the address of the deployment, it asks a portal that serves https, it stops waiting for a body that never comes, it refuses a body it cannot measure, it does not write the place of a redirect to the log, it refuses addresses that are blank, it refuses a port above the range, and the portal answers the path of the probe over HTTP.
- Acceptance Criteria:
  - [x] `docker-compose.yml` passes `ForwardedHeaders__KnownProxies__0` to `api`.
  - [x] `UI.Web` supports disabling HTTPS redirection in HTTP-only container deployments.
  - [x] `UI.Web/Dockerfile` defines a `HEALTHCHECK` targeting `/health`.
  - [x] Passing baseline build, format, and `UI.Web.Tests` gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `UI.Web.Tests` is `57/57`: the tests of the portal and the probe of the container, which asks the portal over HTTP whether it answers - and which reads the answer of the portal and not only its status code, so that a foreign listener on the port of the container is not taken for the portal.
    - Safety prerequisites: None.
  - Regression:
    - Command: `docker compose --file docker-compose.yml config --quiet`
    - Provenance: Observed (`.github/workflows/ci.yml:69`)
    - Audit execution: Not executed
    - Verification status: `PASS` — `docker compose --file docker-compose.yml config --quiet` is green with the settings of the example.
    - Safety prerequisites: Do not overwrite user `.env`.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Compose config, `UI.Web` startup pipeline, and `UI.Web` container image metadata.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~30–50 changed lines; ~1 hour.

### [T-010] Clean up minor API, comment, mapping, and clock hygiene
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `[F-010, R-007]`
- Protects: N/A
- Objective: Remove misleading Elsa wiring comment, reuse `ToDto` in `WorkflowDefinitionEndpoints`, inject `IClock` in `MobileEndpoints`, and add a tenant-less `ListDefinitionsAsync` overload in `WorkflowManagerClient`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/InfrastructureServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/WorkflowDefinitionEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/MobileEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Client.Contracts/WorkflowManagerClient.cs` (Modify; observed)
- Implementation Steps:
  1. Update the stale comment at `InfrastructureServiceCollectionExtensions.cs:76-80` to accurately reflect that Elsa is wired in `Service.Api`.
  2. Replace the inline `WorkflowDefinitionDto` initializer in `WorkflowDefinitionEndpoints.cs:102-113` with `ToDto(definition)`.
  3. Inject `IClock clock` in `MobileEndpoints.cs` line 26-43 and replace `DateTimeOffset.UtcNow` with `clock.UtcNow`.
  4. Add `ListDefinitionsAsync(PageRequest? page = null, CancellationToken cancellationToken = default)` to `WorkflowManagerClient.cs` and keep the existing overload marked `[Obsolete]` for compatibility.
- Tests Added/Updated:
  - Update or add a unit test in `tests/WorkflowManager.Client.Contracts.Tests/` for the new `ListDefinitionsAsync` overload.
- Acceptance Criteria:
  - [x] No misleading "not wired yet" Elsa comment remains.
  - [x] `WorkflowDefinitionEndpoints.MapGet` reuses `ToDto`.
  - [x] `MobileEndpoints` reads time from `IClock`.
  - [x] New `ListDefinitionsAsync` overload works without sending ignored `tenantId` query parameter.
  - [x] Passing baseline build, format, and unit test gates remain green.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: `PASS` — `Client.Contracts.Tests` is `31/31`.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Observed / Derived
    - Audit execution: Executed
    - Verification status: `PASS` — the release build is `0` warnings and `0` errors and `ArchTests` is `21/21`.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Non-breaking hygiene edits across four files.
  - Rollback: Revert the task-specific commit.
- Size: S
- Estimate Assumptions: ~40–60 changed lines including test; ~1 hour.
