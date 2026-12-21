# WorkflowManagerService — Atomic Implementation Backlog

> **Status:** The 26 tasks of the backlog (T-001 … T-026) are implemented, validated and merged into `develop` (PRs #144, #145, #146, #147). The two confirmed findings the backlog left open have their own stories: **T-027** (the remedy of `F-019`, the table of the diagnostic logs) is merged into `develop` (PR #148); **T-028** (the remedy of `F-018`, the split-brain between the transaction of the platform and the one of the engine) is merged into `develop` (PR #149) and released into `master` (PR #150); **T-029** (the remedy of `F-020`, the connection of the diagnostic logs) is merged into `develop` (PR #151) and released into `master` (PR #152) - the story is `WM-79` and the issue is **Verified**; **T-030** (the remedy of `F-021`, the round that drives the engine again repairing a drive that is still in flight) is merged into `develop` (PR #157) and released into `master` - the story is `WM-82` and the issue is **Verified**.

This backlog translates Planned recommendations from [02_recommendations.md](file:///home/fekry/Projects/WorkflowManagerService/docs/02_recommendations.md) and Confirmed/Hypothesis findings from [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md) into PR-sized atomic tasks. Every task was implemented on its own branch and merged behind the gate of the suite (`dotnet test`) and of the mechanical quality gate (`codecheck`); the acceptance criteria of a task are ticked when its verification ran, and the `Status` column of the index is the summary of them.

**Observed Baseline Gate Expectations:**
- **Passing gates (must be preserved by every task):** `dotnet build WorkflowManager.slnx --configuration Release --no-restore` (0 warnings, 0 errors); `WorkflowManager.ArchTests` (9/9), `WorkflowManager.Core.Tests` (86/86), `WorkflowManager.Application.Tests` (91/91), `WorkflowManager.Client.Contracts.Tests` (14/14), `WorkflowManager.UI.Web.Tests` (13/13).
- **Failing gate (until `T-004` completes):** `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` (baseline failed with exit code 2 on `AclRepository.cs`, `ApiFactory.cs`, and 22 `IMPORTS` files; no new formatting errors permitted prior to `T-004`).
- **`NOT RUN` gates:** `WorkflowManager.Infrastructure.Tests`, `WorkflowManager.Service.Api.Tests`, and `docker compose config` / `docker build` (blocked by live local `workflow-manager-postgres` stack isolation / `.env` rules; enabled via `T-001` and `T-002`).

---

## Task Index

| Task ID | Task Type | Milestone | Linked Findings & Recommendations | Prerequisites | Protects | Size | Status |
|---|---|---|---|---|---|---|---|
| `T-001` | Baseline Enablement | Milestone 1 | N/A — Phase 0 `NOT RUN` integration & container gates | None | N/A | S | Validated |
| `T-002` | Implementation | Milestone 1 | `[F-017, R-015]` | None | N/A | M | Validated |
| `T-003` | Implementation | Milestone 1 | `[F-013, R-014]` | None | N/A | S | Validated |
| `T-004` | Implementation | Milestone 1 | `[F-012, R-014]` | `T-003` | N/A | Exception | Validated |
| `T-005` | Implementation | Milestone 1 | `[F-003, R-003]` | `T-004` | N/A | S | Validated |
| `T-006` | Characterization | Milestone 1 | `R-001` (inherits `F-001`) | `T-001, T-002, T-004` | `T-007, T-008, T-009` | M | Validated |
| `T-007` | Implementation | Milestone 1 | `[F-001, R-001]` | `T-006` | N/A | S | Validated |
| `T-008` | Implementation | Milestone 1 | `[F-001, R-001]` | `T-007` | N/A | Exception | Validated |
| `T-009` | Implementation | Milestone 1 | `[F-001, R-001]` | `T-008` | N/A | S | Validated |
| `T-010` | Implementation | Milestone 1 | `[F-002, R-002]` | `T-005` | N/A | M | Validated |
| `T-011` | Characterization | Milestone 1 | `R-004` (inherits `F-004`) | `T-001, T-002, T-004` | `T-012` | S | Validated |
| `T-012` | Implementation | Milestone 1 | `[F-004, R-004]` | `T-011` | N/A | M | Validated |
| `T-013` | Implementation | Milestone 1 | `[F-005, R-005]` | `T-004` | N/A | M | Validated |
| `T-014` | Implementation | Milestone 2 | `[F-006, R-006]` | `T-004` | N/A | S | Validated |
| `T-015` | Implementation | Milestone 2 | `[F-007, R-007]` | `T-004` | N/A | S | Validated |
| `T-016` | Implementation | Milestone 2 | `[F-008, R-008]` | `T-001, T-004` | N/A | S | Validated |
| `T-017` | Implementation | Milestone 2 | `[F-009, R-009]` | `T-004` | N/A | S | Validated |
| `T-018` | Implementation | Milestone 2 | `[F-010, R-010]` | `T-009` | N/A | S | Validated |
| `T-019` | Implementation | Milestone 2 | `[F-014, R-012]` | `T-004` | N/A | M | Validated |
| `T-020` | Implementation | Milestone 2 | `[F-015, R-013]` | `T-004` | N/A | S | Validated |
| `T-021` | Implementation | Milestone 2 | `[F-015, R-013]` | `T-020` | N/A | M | Validated |
| `T-022` | Implementation | Milestone 2 | `[F-011, R-011]` | `T-005, T-019` | N/A | M | Validated |
| `T-023` | Implementation | Milestone 2 | `[F-016, R-014]` | `T-004` | N/A | S | Validated |
| `T-024` | Implementation | Milestone 4 | `[F-012, R-014]` | `T-004` | N/A | S | Validated |
| `T-025` | Verification | Milestone 4 | `F-018` (Recommendation: N/A — evidence gathering only) | `T-001, T-004` | N/A | S | Validated |
| `T-026` | Verification | Milestone 4 | `F-019` (Recommendation: N/A — evidence gathering only) | `T-001` | N/A | S | Validated |
| `T-027` | Implementation | Milestone 4 | `[F-019]` (remedy of the confirmed finding) | `T-026` | N/A | M | Validated |
| `T-028` | Implementation | Milestone 4 | `[F-018]` (remedy of the confirmed finding) | `T-025` | N/A | L | Validated |
| `T-029` | Implementation | Milestone 4 | `[F-020]` (remedy of the confirmed finding) | `T-027` | N/A | S | Validated |
| `T-030` | Implementation | Milestone 4 | `[F-021]` (remedy of the confirmed finding) | `T-028` | N/A | S | Validated |

*(Note: `Milestone 3: Structural Refactoring` is omitted because all structural refactoring work (`R-001`, `R-004`, `R-015`) resolves Critical/High/Enablement items sequenced in Milestone 1.)*

---

## Milestone 1: Baseline, Safety Net & Urgent Fixes

### [T-001] Provision isolated PostgreSQL test target and verify integration baseline
- Task Type: Baseline Enablement
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: N/A — addresses Phase 0 `NOT RUN` integration & container gates (`tests/WorkflowManager.Infrastructure.Tests`, `tests/WorkflowManager.Service.Api.Tests`, `docker compose config`)
- Protects: N/A
- Objective: Establish an isolated disposable PostgreSQL 16 instance (distinct port/container from the live `workflow-manager-postgres` stack) and record a verified baseline for `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests`.
- Files Affected:
  - None — environment/execution-only baseline verification task (uses `ConnectionStrings__WorkflowManager` environment variable during execution).
- Implementation Steps:
  1. Start an isolated disposable PostgreSQL 16 container on a non-conflicting host port (e.g., `5433`) with dedicated test credentials and initialize the `workflow_mgr` schema via `docker/postgres/init/01-create-workflow-mgr-schema.sql`.
  2. Export `ConnectionStrings__WorkflowManager` targeting only that isolated container (`Port=5433`) and execute `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests`.
  3. Record observed pass/fail/skip counts before proceeding to DB-backed backlog tasks, then tear down the disposable container when done.
- Tests Added/Updated:
  - None — executes existing `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` suites.
- Acceptance Criteria:
  - [x] Isolated PostgreSQL test execution runs without touching port `5432` (`workflow-manager-postgres`) or `.env` secrets.
  - [x] `WorkflowManager.Infrastructure.Tests` and `WorkflowManager.Service.Api.Tests` baseline pass/fail counts are observed and recorded; passing unit/arch suites remain passing.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Unverified (`NOT RUN` during audit due to live `workflow-manager-postgres` stack on `5432`)
    - Safety prerequisites: Isolated disposable PostgreSQL 16 container listening on `5433` with no valuable data.
  - Regression:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Unverified (`NOT RUN` during audit)
    - Safety prerequisites: Isolated disposable PostgreSQL 16 container listening on `5433` with no valuable data.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Zero repository file changes; temporary disposable container only.
  - Rollback: Stop and remove the disposable test container (`docker rm -f <test-container>`).
- Size: S
- Estimate Assumptions: 0 changed LOC; ~0.5 hour execution/verification effort.

### [T-002] Defer PostgreSQL reachability check out of xUnit discovery constructors
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-017, R-015]`
- Protects: N/A
- Objective: Eliminate discovery-time TCP/Npgsql probing to `localhost:5432` in `[PostgresFact]` and `[PostgresHangfireFact]` so `--filter` runs of non-DB unit tests in `Infrastructure.Tests` and `Service.Api.Tests` perform zero database I/O.
- Files Affected:
  - `tests/WorkflowManager.Infrastructure.Tests/PostgresFactAttribute.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/PostgresFactDiscoverer.cs` (Create; Proposed)
  - `tests/WorkflowManager.Service.Api.Tests/PostgresFactAttribute.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/PostgresFactDiscoverer.cs` (Create; Proposed)
- Implementation Steps:
  1. Remove `PostgresDatabase.IsReachable()` from `PostgresFactAttribute` and `PostgresHangfireFactAttribute` constructors in both test assemblies.
  2. Implement `PostgresFactDiscoverer` (`IXunitTestCaseDiscoverer`, `Proposed`) or custom `XunitTestCase` that evaluates `PostgresDatabase.IsReachable()` only when a `[PostgresFact]` test case actually executes, setting `SkipReason` dynamically at execution time.
  3. Run filtered non-DB tests (`FullyQualifiedName~LogRedactionTests` and `FullyQualifiedName~HealthProbeTests`) with `ConnectionStrings__WorkflowManager` unset/pointing to an unreachable port and verify zero connection attempts to `5432`.
- Tests Added/Updated:
  - Existing non-DB `[Fact]` tests (`LogRedactionTests`, `AiManagerClientTests`, `HealthProbeTests`, `AuthenticationConfigurationTests`, `ExceptionHandlingTests`) verified runnable via `--filter` without DB probing.
- Acceptance Criteria:
  - [x] Running `dotnet test --filter "FullyQualifiedName~HealthProbeTests"` and `dotnet test --filter "FullyQualifiedName~LogRedactionTests"` performs zero connection attempts to `localhost:5432`.
  - [x] `dotnet build WorkflowManager.slnx --configuration Release --no-restore` passes with 0 warnings; all 5 passing baseline unit/arch test assemblies pass; `[PostgresFact]` still skips cleanly when DB is unreachable during execution.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~HealthProbeTests"`
    - Provenance: Derived
    - Audit execution: Not executed
    - Verification status: Unverified (`Service.Api.Tests` `NOT RUN` during audit)
    - Safety prerequisites: Verify `PostgresFactAttribute` constructor no longer invokes `IsReachable()` before running.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`: build 0 warnings; `ArchTests` 9/9)
    - Verification status: Baseline passed; must be re-run after changes.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Test infrastructure only across `Infrastructure.Tests` and `Service.Api.Tests`; zero production code changes.
  - Rollback: `git revert <task-commit-sha>` (binding commit SHA during implementation).
- Size: M
- Estimate Assumptions: ~90 changed lines across 4 test files; ~1.5 hours effort.

### [T-003] Replace literal NUL byte in CorrelationIdTests.cs with C# escape sequence
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-013, R-014]`
- Protects: N/A
- Objective: Replace the raw `0x00` byte in `CorrelationIdTests.cs` with an escaped C# string literal (`"corr\0" + "42"` or `"corr\u000042"`) so all text tooling treats the file as UTF-8 source text.
- Files Affected:
  - `tests/WorkflowManager.Service.Api.Tests/CorrelationIdTests.cs` (Modify; observed)
- Implementation Steps:
  1. Replace the literal `0x00` byte inside `[InlineData(...)]` at offset 753 of `CorrelationIdTests.cs` with `"corr\u000042"` (keeping identical runtime string `"corr\0" + "42"`).
  2. Verify `file tests/WorkflowManager.Service.Api.Tests/CorrelationIdTests.cs` reports text (not `data`) and `CorrelationIdTests` compiles cleanly.
- Tests Added/Updated:
  - Preserves existing `CorrelationIdTests` `[InlineData]` test cases with identical runtime input values.
- Acceptance Criteria:
  - [x] `CorrelationIdTests.cs` contains zero `0x00` bytes and is recognized as UTF-8 text by `file` and `grep`.
  - [x] `dotnet build WorkflowManager.slnx --configuration Release --no-restore` passes with 0 warnings; no new formatting errors introduced.
- Verification Commands:
  - Targeted:
    - Command: `file tests/WorkflowManager.Service.Api.Tests/CorrelationIdTests.cs && dotnet build tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Not executed (only `file` returned `data` at baseline)
    - Verification status: Unverified for post-edit state.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed (`.github/workflows/ci.yml:52`, `--no-restore`)
    - Audit execution: Executed at baseline (`PASS`, 0 warnings)
    - Verification status: Baseline passed; must be re-run after changes.
    - Safety prerequisites: None.
- Prerequisites: None
- Blast Radius & Rollback:
  - Impact: Single line in one test file.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~2 changed lines; ~0.25 hour effort.

### [T-004] Remediate dotnet format whitespace and import-ordering drift
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-012, R-014]`
- Protects: N/A
- Objective: Resolve all `WHITESPACE` and `IMPORTS` formatting violations reported by `dotnet format` so `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` exits `0`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/AclRepository.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs` (Modify; observed)
  - 14 additional `src/` `.cs` files and 6 additional `tests/` `.cs` files flagged with `IMPORTS` in Phase 0 `format.log` (Modify; observed)
- Implementation Steps:
  1. Run `dotnet format whitespace WorkflowManager.slnx --no-restore` or manually fix indentation in `AclRepository.cs:157-176` and `ApiFactory.cs:231` plus `System.*`-first `using` directive sorting across the 22 `IMPORTS` files.
  2. Verify `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` exits `0` (or confirm zero `WHITESPACE`/`IMPORTS` diagnostics).
- Tests Added/Updated:
  - None — pure whitespace and `using` directive ordering change with zero semantic behavior changes.
- Acceptance Criteria:
  - [x] Zero `WHITESPACE` and zero `IMPORTS` errors remain in `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`.
  - [x] Release build (`0` warnings) and all 5 passing baseline unit/arch test suites pass unchanged.
- Verification Commands:
  - Targeted:
    - Command: `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`FAIL`, exit code `2`)
    - Verification status: Baseline failed with 39 formatting diagnostics; re-verify exit code `0` after fix.
    - Safety prerequisites: Only run after `T-003` so `CorrelationIdTests.cs` is readable text.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-build --no-restore && dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-build --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-build --no-restore && dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --configuration Release --no-build --no-restore && dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 213/213 unit/arch tests)
    - Verification status: Baseline passed; must be re-run after changes.
    - Safety prerequisites: None.
- Prerequisites: `T-003`
- Blast Radius & Rollback:
  - Impact: Whitespace/using-order only across 24 `.cs` files; zero runtime impact.
  - Rollback: `git revert <task-commit-sha>`.
- Size: Exception
- Estimate Assumptions: Mechanical formatting change (~80–160 lines moved/re-indented across 24 files); exception justified because edits are strictly mechanical whitespace/using-sort isolated in a dedicated formatting PR before feature tasks.

### [T-005] Add MudBlazor.min.js script reference to App.razor
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-003, R-003]`
- Protects: N/A
- Objective: Include `_content/MudBlazor/MudBlazor.min.js` in `src/WorkflowManager.UI.Web/Components/App.razor` and add a test verifying MudBlazor CSS and JS references are present in rendered output.
- Files Affected:
  - `src/WorkflowManager.UI.Web/Components/App.razor` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/AppLayoutTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Add `<script src="_content/MudBlazor/MudBlazor.min.js"></script>` to `src/WorkflowManager.UI.Web/Components/App.razor` after `_framework/blazor.web.js`.
  2. Add a test in `AppLayoutTests.cs` (`Proposed`) rendering `App` or inspecting the root host response via `WebApplicationFactory<Program>` to assert `_content/MudBlazor/MudBlazor.min.css` and `_content/MudBlazor/MudBlazor.min.js` are present.
- Tests Added/Updated:
  - `tests/WorkflowManager.UI.Web.Tests/AppLayoutTests.cs` (`Proposed`): verifies rendered HTML includes MudBlazor CSS and JS assets.
- Acceptance Criteria:
  - [x] `App.razor` includes `_content/MudBlazor/MudBlazor.min.js`.
  - [x] `WorkflowManager.UI.Web.Tests` passes including the new asset test, and `dotnet build` + `dotnet format --verify-no-changes` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 13/13)
    - Verification status: Baseline passed; re-run with new test after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS`, format `FAIL` at baseline (`T-004` prerequisite ensures format passes prior to this task)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: `WorkflowManager.UI.Web` HTML shell only.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~30 changed lines; ~0.5 hour effort.

### [T-006] Add characterization tests for UserGroupRepository, SyncUserIdentityHandler, and AclAuthorizationService
- Task Type: Characterization
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `R-001` (inherits `F-001`)
- Protects: `T-007, T-008, T-009`
- Objective: Establish behavioral characterization tests locking down current single-tenant `SyncUserIdentityHandler`, `UserGroupRepository` persistence, and `AclAuthorizationService` role/group evaluation prior to refactoring identity keys for tenant isolation.
- Files Affected:
  - `tests/WorkflowManager.Application.Tests/SyncUserIdentityTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Review `SyncUserIdentityTests.cs` and add any missing assertions covering group creation on sync, membership replacement within a tenant, and `SystemRole` replacement/evaluation in `AclAuthorizationService`.
  2. Add PostgreSQL integration test cases in `RepositoryIntegrationTests.cs` characterizing single-tenant `SaveUserAsync`, `SaveGroupAsync`, `ReplaceUserMembershipsAsync`, and `ReplaceUserRolesAsync` round-trips.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/SyncUserIdentityTests.cs`: characterizes single-tenant sync + ACL evaluation behavior.
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs`: characterizes EF repository round-trips for users, groups, memberships, and roles.
- Acceptance Criteria:
  - [x] All characterization tests pass against the existing implementation before `T-007` begins.
  - [x] Release build and all passing unit/arch suites pass; `Infrastructure.Tests` passes against the isolated `T-001` DB.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~SyncUserIdentityTests"`
    - Provenance: Derived
    - Audit execution: Executed as full assembly at baseline (`PASS`, 91/91)
    - Verification status: Baseline passed; re-run after adding tests.
    - Safety prerequisites: None.
  - Regression:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-001, T-002, T-004`
- Blast Radius & Rollback:
  - Impact: Test files only; zero production code changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~90 changed test lines; ~1.5 hours effort.

### [T-007] Tenant-scope UserRole domain model and IUserGroupRepository port
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-001, R-001]`
- Protects: N/A
- Objective: Add `TenantId` to `UserRole` and update `IUserGroupRepository` method contracts so user, group, and role queries/writes explicitly require `tenantId`.
- Files Affected:
  - `src/WorkflowManager.Core/Security/UserRole.cs` (Modify; observed)
  - `src/WorkflowManager.Core/Abstractions/IUserGroupRepository.cs` (Modify; observed)
  - `tests/WorkflowManager.Core.Tests/UserRoleTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Add `TenantId` property (`Create`/`Restore` requiring non-whitespace `tenantId`) to `WorkflowManager.Core/Security/UserRole.cs`.
  2. Update `IUserGroupRepository` (`GetUserAsync(string tenantId, string userId, ...)`, `ListUserRolesAsync(string tenantId, string userId, ...)`, `ReplaceUserRolesAsync(string tenantId, string userId, ...)`).
  3. Note: `T-008` and `T-009` update `Infrastructure` and `Application` callers in the same coordinated PR or immediately following; if splitting PRs breaks compilation, document `T-007`+`T-008`+`T-009` as sequential commits within one PR so `dotnet build` stays green at PR merge.
- Tests Added/Updated:
  - `tests/WorkflowManager.Core.Tests/UserRoleTests.cs` (`Proposed`): verifies `UserRole.Create`/`Restore` enforces non-whitespace `TenantId`.
- Acceptance Criteria:
  - [x] `UserRole` carries `TenantId` and `IUserGroupRepository` requires `tenantId` on all user/role lookups and mutations.
  - [x] `WorkflowManager.Core` retains zero external package dependencies (`WorkflowManager.ArchTests` passes once solution compiles with `T-008`/`T-009`).
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Core.Tests/WorkflowManager.Core.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 86/86)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 9/9)
    - Verification status: Requires `T-008` and `T-009` if building full solution (`WorkflowManager.ArchTests` references all `src/` projects).
    - Safety prerequisites: None.
- Prerequisites: `T-006`
- Blast Radius & Rollback:
  - Impact: Breaking internal port signature change across `Core`, `Application`, `Infrastructure`, and tests (keep `T-007`, `T-008`, `T-009` in one PR or add temporary default-interface overloads removed in `T-009` to keep intermediate builds green).
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~50 changed lines; ~1 hour effort. (If keeping every commit individually compilable, add temporary obsolete-free forwarding or land `T-007`..`T-009` as one multi-commit PR.)

### [T-008] Migrate users, groups, group_members, and user_roles to tenant-scoped keys in Infrastructure
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-001, R-001]`
- Protects: N/A
- Objective: Update EF Core entities, configurations, mappings, `UserGroupRepository`, and generate an EF Core migration so `users`, `groups`, `group_members`, and `user_roles` use tenant-scoped composite primary keys and tenant-filtered queries.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Entities/IdentityEntities.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Configurations/IdentityConfigurations.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Mappings/SecurityMappings.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UserGroupRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Migrations/*_TenantScopeIdentityKeys.cs` + `.Designer.cs` + `WorkflowManagerDbContextModelSnapshot.cs` (Create/Modify; Proposed generated EF migration)
- Implementation Steps:
  1. Add `TenantId` to `GroupMemberEntity` and `UserRoleEntity`; update `IdentityConfigurations` keys to `(TenantId, UserId)` on `users`, `(TenantId, GroupId)` on `groups`, `(TenantId, GroupId, UserId)` on `group_members`, and `(TenantId, UserId, RoleId)` on `user_roles`, with corresponding composite FKs.
  2. Update `SecurityMappings` and `UserGroupRepository` (`GetUserAsync`, `SaveUserAsync`, `SaveGroupAsync`, `SaveGroupMemberAsync`, `ListUserRolesAsync`, `ReplaceUserRolesAsync`, `ReplaceUserMembershipsAsync`, `ListMembershipsAsync`) to filter by `TenantId` everywhere.
  3. Generate an EF Core migration (`dotnet ef migrations add TenantScopeIdentityKeys ...`) including safe SQL backfill of `TenantId` into `group_members` and `user_roles` from `groups`/`users` before altering primary/foreign keys.
- Tests Added/Updated:
  - Verified via `RepositoryIntegrationTests` updates in `T-009` (and `DatabaseMigratorTests` against isolated Postgres).
- Acceptance Criteria:
  - [x] EF Core model snapshot has no pending model changes and migration applies cleanly on both empty DB and pre-populated DB.
  - [x] `UserGroupRepository` never reads or overwrites a `User`, `Group`, `GroupMember`, or `UserRole` belonging to another `TenantId`.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet ef migrations has-pending-model-changes --project src/WorkflowManager.Infrastructure --startup-project src/WorkflowManager.Service.Api`
    - Provenance: Proposed
    - Audit execution: Not executed
    - Verification status: Unverified until implemented against isolated `T-001` DB.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
  - Regression:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~DatabaseMigratorTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-007`
- Blast Radius & Rollback:
  - Impact: `workflow_mgr.users`, `groups`, `group_members`, and `user_roles` schema PKs/FKs; irreversible if duplicate cross-tenant rows already exist without cleanup.
  - Rollback: Roll back database with `dotnet ef database update <previous-migration>` on isolated/staging DB and `git revert <task-commit-sha>`.
- Size: Exception
- Estimate Assumptions: ~120 handwritten lines across entities/configs/mappings/repository, plus EF Core generated migration & `ModelSnapshot` (~250–400 generated lines, disclosed separately); ~2.5 hours effort.

### [T-009] Update Application callers for tenant-scoped roles/groups and add cross-tenant collision tests
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-001, R-001]`
- Protects: N/A
- Objective: Update `SyncUserIdentityHandler`, `AclAuthorizationService`, `GetUserHandler`, and in-memory test fakes to pass `TenantId` for user/role lookups, and add regression tests proving identical `GroupId`/`UserId` across tenants remain isolated.
- Files Affected:
  - `src/WorkflowManager.Application/Security/SyncUserIdentity.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Security/AclAuthorizationService.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Security/Queries.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/SyncUserIdentityTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/AuthorizationTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/UserGroupApiTests.cs` (Modify; observed)
- Implementation Steps:
  1. Update `SyncUserIdentityHandler`, `AclAuthorizationService`, and `GetUserHandler` to pass `TenantId` to `GetUserAsync`, `ListUserRolesAsync`, and `ReplaceUserRolesAsync`.
  2. Update `Application.Tests` fakes to key users, groups, and roles by `(TenantId, Id)`.
  3. Add cross-tenant regression tests: Tenant A and Tenant B syncing the same `GroupId` (`"admins"`) and same `UserId` (`"user-1"`) with distinct roles; verify neither overwrites nor leaks across tenants.
- Tests Added/Updated:
  - `SyncUserIdentityTests.cs`: cross-tenant `GroupId` and `UserId` sync isolation.
  - `AuthorizationTests.cs`: `SystemRole` granted in Tenant A does not grant permission in Tenant B.
  - `UserGroupApiTests.cs`: two tenants calling `/api/v1/users-groups/sync` with overlapping `groups`/`roles` stay isolated.
- Acceptance Criteria:
  - [x] Tenant A's groups, user profile, and roles remain intact and isolated when Tenant B syncs identical `GroupId`/`UserId` values.
  - [x] Release build, `dotnet format --verify-no-changes --no-restore`, all 5 unit/arch suites, and `Infrastructure.Tests` / `Service.Api.Tests` pass on isolated `T-001` DB.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore --filter "FullyQualifiedName~UserGroupApiTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-008`
- Blast Radius & Rollback:
  - Impact: `Application` security handlers and test fakes; no public REST contract changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~70 changed lines; ~1.5 hours effort.

### [T-010] Replace raw JWT PersistentComponentState in AccessTokenBridge with server-side opaque token handoff
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-002, R-002]`
- Protects: N/A
- Objective: Keep the OIDC `access_token` strictly in server memory across Blazor prerender and Interactive Server circuit initialization so no bearer JWT is serialized into rendered HTML.
- Files Affected:
  - `src/WorkflowManager.UI.Web/Services/CircuitTokenHandoff.cs` (Create; Proposed)
  - `src/WorkflowManager.UI.Web/Components/AccessTokenBridge.razor` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Program.cs` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/AccessTokenBridgeTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Create a `Proposed` singleton `CircuitTokenHandoff` service backed by `IMemoryCache` (short TTL, e.g., 60s) with `Store(string token)` returning a random base64url handle and `TryConsume(string handle, out string? token)` removing the entry on first read.
  2. Register `AddMemoryCache()` and `CircuitTokenHandoff` in `WorkflowManager.UI.Web/Program.cs`.
  3. Update `AccessTokenBridge.razor` to persist only the opaque handle via `PersistentComponentState` during prerender and exchange it via `TryConsume` into `CircuitTokenProvider` on interactive initialization.
  4. Add `AccessTokenBridgeTests.cs` (`Proposed`) asserting the persisted JSON state contains only the opaque handle and never the raw JWT string, and that a handle cannot be consumed twice.
- Tests Added/Updated:
  - `tests/WorkflowManager.UI.Web.Tests/AccessTokenBridgeTests.cs` (`Proposed`): verifies no raw JWT appears in `PersistentComponentState` and single-use consumption.
- Acceptance Criteria:
  - [x] Rendered HTML from prerendered routes never contains the user's OIDC `access_token`.
  - [x] `WorkflowManager.UI.Web.Tests`, `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 13/13)
    - Verification status: Must be re-run with new `AccessTokenBridgeTests` after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS`, format `FAIL` at baseline (`T-004` clears format)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-005`
- Blast Radius & Rollback:
  - Impact: `WorkflowManager.UI.Web` token handoff only; requires sticky sessions in multi-instance deployments (already required by Blazor Server circuits).
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~100 changed lines across 4 files; ~1.5 hours effort.

### [T-011] Add characterization tests for SlaCheckJobHandler and ApprovalExpiryJobHandler batch processing
- Task Type: Characterization
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `R-004` (inherits `F-004`)
- Protects: `T-012`
- Objective: Lock down current multi-item happy-path and single-failure behavior of `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` with characterization tests before refactoring them to per-item DI scopes.
- Files Affected:
  - `tests/WorkflowManager.Application.Tests/SlaCheckJobTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ApprovalExpiryJobTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add characterization cases verifying multi-item batch execution, batch-size clamping (`MaxBatchSize = 500`), and `AggregateException` error aggregation in `SlaCheckJobTests.cs` and `ApprovalExpiryJobTests.cs`.
  2. Verify all characterization tests pass against the current implementation.
- Tests Added/Updated:
  - `SlaCheckJobTests.cs` & `ApprovalExpiryJobTests.cs`: multi-item batch happy path and `AggregateException` summary verification.
- Acceptance Criteria:
  - [x] Characterization tests pass on the existing handlers before `T-012` begins.
  - [x] `WorkflowManager.Application.Tests`, `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~SlaCheckJobTests|FullyQualifiedName~ApprovalExpiryJobTests"`
    - Provenance: Derived
    - Audit execution: Executed as full assembly at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-001, T-002, T-004`
- Blast Radius & Rollback:
  - Impact: Test files only.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~60 changed test lines; ~1 hour effort.

### [T-012] Isolate per-item DI scopes in SlaCheckJobHandler and ApprovalExpiryJobHandler
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-004, R-004]`
- Protects: N/A
- Objective: Refactor `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` to execute each batch item inside its own `IServiceScopeFactory.CreateAsyncScope()` so a `CommitAsync` failure on item #1 cannot poison the `ChangeTracker` for subsequent items.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/SlaCheckJobHandler.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Jobs/ApprovalExpiryJobHandler.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/SlaCheckJobTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ApprovalExpiryJobTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/SlaCheckJobIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Inject `IServiceScopeFactory` into `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` (removing direct scoped repository/`IUnitOfWork`/`DomainEventOutbox` fields where resolved per item, or using an outer read scope for listing the batch and a fresh inner `CreateAsyncScope()` per item).
  2. Inside each per-item `await using var scope = scopeFactory.CreateAsyncScope()`, resolve `IWorkflowRepository`, `IApprovalRepository`, `IWorkflowEngineAdapter`, `DomainEventOutbox`, and `IUnitOfWork`, execute the transition/save/commit, and collect per-item exceptions into `failures`.
  3. Add unit and PostgreSQL integration regression tests simulating a `WorkflowConcurrencyException` on item #1 and asserting item #2 still commits and publishes its outbox event.
- Tests Added/Updated:
  - `SlaCheckJobTests.cs` & `ApprovalExpiryJobTests.cs`: unit regression tests with stateful fake `IUnitOfWork` simulating `ChangeTracker` poisoning if reused.
  - `SlaCheckJobIntegrationTests.cs`: real EF Core / PostgreSQL test verifying item #2 succeeds after item #1 hits a concurrency conflict.
- Acceptance Criteria:
  - [x] Failure on item #1 in `SlaCheckJobHandler` or `ApprovalExpiryJobHandler` does not prevent item #2 from committing in the same round.
  - [x] `Application.Tests`, `Infrastructure.Tests` (on `T-001` DB), `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-build --no-restore --filter "FullyQualifiedName~SlaCheckJobIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Infrastructure.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-011`
- Blast Radius & Rollback:
  - Impact: `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` constructors (`IServiceScopeFactory` is already registered by ASP.NET Core / `ServiceCollection`).
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~130 changed lines across 5 files; ~2 hours effort.

### [T-013] Cascade workflow cancellation to pending ApprovalTasks
- Task Type: Implementation
- Milestone: Milestone 1: Baseline, Safety Net & Urgent Fixes
- Linked Findings & Recommendations: `[F-005, R-005]`
- Protects: N/A
- Objective: Cancel all pending `ApprovalTask`s belonging to a `WorkflowInstance` when `CancelWorkflowHandler` cancels the instance so no orphaned pending gates remain actionable.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/ApprovalRepository.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/CancelWorkflow.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/WorkflowUseCaseTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/CancelWorkflowTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add `Task<IReadOnlyList<ApprovalTask>> ListPendingByInstanceAsync(Guid instanceId, CancellationToken cancellationToken)` (`Proposed`) to `IApprovalRepository` and implement it in `ApprovalRepository` (with `AsNoTracking()`).
  2. Inject `IApprovalRepository` into `CancelWorkflowHandler` and, inside `HandleAsync`, cancel (`task.Cancel(reason)`) and `SaveAsync` every pending task for `instance.Id`.
  3. Add unit and API integration tests starting a workflow, raising an approval gate, cancelling the workflow, and asserting pending approvals list is empty and `ApproveTask` returns `409 Conflict`.
- Tests Added/Updated:
  - `WorkflowUseCaseTests.cs` & `Service.Api.Tests/CancelWorkflowTests.cs`: verify pending `ApprovalTask` becomes `Cancelled`, disappears from `/api/v1/approvals/pending`, and rejects subsequent approve attempts.
- Acceptance Criteria:
  - [x] Cancelling a `WaitingForApproval` workflow atomically transitions all its `Pending` `ApprovalTask`s to `Cancelled`.
  - [x] `Application.Tests`, `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `Service.Api.Tests` (`CancelWorkflowTests`) on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore --filter "FullyQualifiedName~CancelWorkflowTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: `IApprovalRepository`, `ApprovalRepository`, `CancelWorkflowHandler`, and any in-memory test fakes implementing `IApprovalRepository` (update fakes in `Application.Tests` within the task).
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~110 changed lines; ~1.5 hours effort.

---

## Milestone 2: Remaining Defects & Security Hardening

### [T-014] Tenant-scope SignalR user groups and authorize user-group subscription
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-006, R-006]`
- Protects: N/A
- Objective: Namespace SignalR user groups by tenant (`tenant:{tenantId}:user:{userId}`) and require valid `tenantId` + read/approval permission before joining in `WorkflowHub` and `HubOutboxPublisher`.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Hubs/WorkflowHub.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Publishing/HubOutboxPublisher.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/HubSubscriptionTests.cs` (Modify; observed)
- Implementation Steps:
  1. Add helper `WorkflowHub.UserGroup(string tenantId, string userId)` returning `$"tenant:{tenantId}:user:{userId}"` (`Proposed`).
  2. Update `WorkflowHub.ChangeGroupsAsync` to require non-empty `tenantId` and check `MayReadTheTenantAsync` or `WorkflowApprovalDecide` before adding the connection to the user group.
  3. Update `HubOutboxPublisher.TargetGroup` to publish `ApprovalRequestedEvent` to `WorkflowHub.UserGroup(message.TenantId, assignedUserId)`.
  4. Add a multi-tenant test in `HubSubscriptionTests.cs` verifying Tenant A's `user-1` never receives Tenant B's `ApprovalRequestedEvent` addressed to `user-1`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/HubSubscriptionTests.cs`: cross-tenant same-`userId` isolation test and unauthorized user-group test.
- Acceptance Criteria:
  - [x] SignalR connections in Tenant A with `sub="user-1"` never receive `ApprovalRequestedEvent` for Tenant B's `"user-1"`.
  - [x] `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `HubSubscriptionTests` on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~HubSubscriptionTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: SignalR internal group naming (`WorkflowHub` + `HubOutboxPublisher` only; `WorkflowHubContract` method names unchanged).
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~60 changed lines; ~1 hour effort.

### [T-015] Enforce TenantOwnershipGuard before domain state checks in AdvanceWorkflowStep and GetWorkflowHistory
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-007, R-007]`
- Protects: N/A
- Objective: Check `TenantOwnershipGuard.EnsureSameTenant` immediately after loading `WorkflowInstance` in `AdvanceWorkflowStepHandler` and `GetWorkflowHistoryHandler` so cross-tenant callers always receive `403` without leaking workflow status or querying checkpoints.
- Files Affected:
  - `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs` (Modify; observed)
  - `src/WorkflowManager.Application/Workflows/GetWorkflowHistory.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Move `TenantOwnershipGuard.EnsureSameTenant(...)` above `instance.AdvanceTo(request.StepKey)` in `AdvanceWorkflowStepHandler`.
  2. Move `TenantOwnershipGuard.EnsureSameTenant(...)` above `checkpointRepository.ListAsync`/`CountAsync` in `GetWorkflowHistoryHandler`.
  3. Add a regression test in `TenantIsolationTests.cs` where Tenant A attempts to advance a `Completed` instance belonging to Tenant B and asserts `AuthorizationDeniedException` (not `WorkflowTransitionException`).
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/TenantIsolationTests.cs`: cross-tenant advance on non-`Running` instance throws `AuthorizationDeniedException`.
- Acceptance Criteria:
  - [x] Cross-tenant `AdvanceWorkflowStepRequest` throws `AuthorizationDeniedException` regardless of target instance `WorkflowStatus`.
  - [x] `WorkflowManager.Application.Tests`, `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~TenantIsolationTests"`
    - Provenance: Derived
    - Audit execution: Executed as full assembly at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run with new test after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Build + `Application.Tests` `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: Two `Application` query/command handlers; zero schema or contract changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~35 changed lines; ~0.5 hour effort.

### [T-016] Propagate disconnected RowVersion checks in WorkflowRepository.SaveInstanceAsync
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-008, R-008]`
- Protects: N/A
- Objective: Update `WorkflowRepository.SaveInstanceAsync` to compare `OriginalValue` against `instance.RowVersion` and update `instance.AcceptRowVersion(token + 1)` cleanly, matching `ApprovalRepository.SaveAsync`.
- Files Affected:
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/WorkflowRepository.cs` (Modify; observed)
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Mirror `ApprovalRepository.SaveAsync` lines 111-131 in `WorkflowRepository.SaveInstanceAsync`: handle `entry.State == EntityState.Added`, set `entry.Property(stored => stored.RowVersion).OriginalValue = instance.RowVersion` when `instance.RowVersion != token`, advance `entity.RowVersion = token + 1`, and call `instance.AcceptRowVersion(token + 1)`.
  2. Add an integration test in `RepositoryIntegrationTests.cs` loading an instance via `ListOverdueAsync` (`AsNoTracking()`), updating the same row in another scope, and asserting `SaveInstanceAsync` + `CommitAsync` throws `WorkflowConcurrencyException`.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs`: disconnected `WorkflowInstance` concurrency-conflict test.
- Acceptance Criteria:
  - [x] Saving a stale `WorkflowInstance` loaded via `AsNoTracking()` throws `WorkflowConcurrencyException` instead of overwriting newer DB state.
  - [x] `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `RepositoryIntegrationTests` on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~RepositoryIntegrationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-001, T-004`
- Blast Radius & Rollback:
  - Impact: `WorkflowRepository.SaveInstanceAsync` only.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~45 changed lines; ~0.75 hour effort.

### [T-017] Harden AuditBehavior against tenantless failures and post-commit audit errors
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-009, R-009]`
- Protects: N/A
- Objective: Prevent `AuditBehavior` from throwing `ArgumentException` when `ActorContext.TenantId` is empty on failure and prevent post-commit `IAuditWriter` failures from triggering a spurious `AuditOutcome.Failed` write or `500` after `UnitOfWork.CommitAsync` succeeds.
- Files Affected:
  - `src/WorkflowManager.Application/Behaviors/AuditBehavior.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/AuditBehaviorTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Inject `ILogger<AuditBehavior<TRequest, TResponse>>` (optional or standard DI) and execute `var response = await next(cancellationToken);` inside the `try` block while moving `WriteAsync(auditable, AuditOutcome.Succeeded, ...)` *after* the `try/catch` (wrapping post-commit audit errors in try/log so a committed transaction still returns `response`).
  2. When `string.IsNullOrWhiteSpace(actorContext.TenantId)`, pass a non-empty sentinel (e.g., `"__unassigned__"`) or skip `AuditEvent.Create` consistently without throwing `ArgumentException`, preserving `AuthorizationDeniedException` and validation/domain exceptions.
  3. Add unit tests in `AuditBehaviorTests.cs` (`Proposed`) covering tenantless `AuthorizationDeniedException`, tenantless `ValidationException`, and post-commit `IAuditWriter` failure.
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/AuditBehaviorTests.cs` (`Proposed`): covers tenantless exception preservation and post-commit audit writer failure resilience.
- Acceptance Criteria:
  - [x] Tenantless `IRequestDispatcher` requests failing with `AuthorizationDeniedException` or `ValidationException` propagate their original exception rather than `ArgumentException`/`AggregateException`.
  - [x] Post-commit `IAuditWriter` failure does not emit a false `AuditOutcome.Failed` record or fail a committed response.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run with new `AuditBehaviorTests` after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: `AuditBehavior` only; `AuditWriter` and `AuditEvent` contracts unchanged.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~70 changed lines; ~1 hour effort.

### [T-018] Fix IAclExtensionProvider placement in AclAuthorizationService domainChain
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-010, R-010]`
- Protects: N/A
- Objective: Ensure `IAclExtensionProvider` domain entries are never shadowed by persisted `ResourceScope.Domain` ACLs marked `InheritanceMode.Explicit` during `PermissionEvaluator.ApplyInheritance`.
- Files Affected:
  - `src/WorkflowManager.Application/Security/AclAuthorizationService.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/ExtensionHookTests.cs` (Modify; observed)
- Implementation Steps:
  1. Update `AclAuthorizationService.EvaluateAsync` and `BuildDomainListAsync` so `domainList` from `IAclExtensionProvider` is ordered at the resource's level ahead of persisted `Domain` lists with `InheritanceMode.Hierarchical` (so persisted `Domain` lists still participate and `Explicit` stops only ancestor lists above, never extension `Deny`s).
  2. Add unit tests in `ExtensionHookTests.cs` verifying that when a persisted `Domain` ACL has `InheritanceMode.Explicit` and `Allow`, an `IAclExtensionProvider` `Deny` still denies (and vice versa).
- Tests Added/Updated:
  - `tests/WorkflowManager.Application.Tests/ExtensionHookTests.cs`: verifies `IAclExtensionProvider` `Deny`/`Allow` evaluation alongside persisted `Explicit` `Domain` ACLs.
- Acceptance Criteria:
  - [x] Persisted `ResourceScope.Domain` ACLs with `InheritanceMode.Explicit` cannot suppress `IAclExtensionProvider` `Deny` entries.
  - [x] `Application.Tests`, `Core.Tests`, `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~ExtensionHookTests"`
    - Provenance: Derived
    - Audit execution: Executed as full assembly at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-build --no-restore`
    - Provenance: Derived
    - Audit execution: Build + `Application.Tests` `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-009`
- Blast Radius & Rollback:
  - Impact: `AclAuthorizationService` domain-chain assembly only.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~45 changed lines; ~0.75 hour effort.

### [T-019] Handle duplicate WorkflowDefinition keys and concurrent version conflicts as 409 Conflict
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-014, R-012]`
- Protects: N/A
- Objective: Return `409 Conflict` instead of `500 UnexpectedError` when creating a duplicate `(TenantId, Key)` definition or when concurrent `UpdateWorkflowDefinition` calls collide on version numbers.
- Files Affected:
  - `src/WorkflowManager.Application/Workflows/CreateWorkflowDefinition.cs` (Modify; observed)
  - `src/WorkflowManager.Infrastructure/Persistence/Repositories/UnitOfWork.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/WorkflowUseCaseTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/DefinitionPayloadTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `CreateWorkflowDefinitionHandler.HandleAsync`, check `await repository.GetLatestDefinitionByKeyAsync(request.Key, request.TenantId, cancellationToken)` and throw `DomainConflictException` if a definition with that key already exists for the tenant.
  2. In `UnitOfWork.SaveAsync`, catch `DbUpdateException` whose inner `PostgresException.SqlState == PostgresErrorCodes.UniqueViolation` (`23505`) and throw `WorkflowConcurrencyException` (which derives from `DomainConflictException` -> `409 Conflict`).
  3. Add unit and API tests verifying duplicate key creation returns `409 Conflict` and concurrent version collisions translate cleanly.
- Tests Added/Updated:
  - `WorkflowUseCaseTests.cs` & `DefinitionPayloadTests.cs`: duplicate `CreateWorkflowDefinition` key returns `DomainConflictException` / `409 Conflict`.
- Acceptance Criteria:
  - [x] Duplicate `POST /api/v1/workflow-definitions` returns `409 Conflict` (`ApiError.Code == "Conflict"`).
  - [x] `Application.Tests`, `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `DefinitionPayloadTests` on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~WorkflowUseCaseTests"`
    - Provenance: Derived
    - Audit execution: Executed as full assembly at baseline (`PASS`, 91/91)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore --filter "FullyQualifiedName~DefinitionPayloadTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: `CreateWorkflowDefinitionHandler` and `UnitOfWork.SaveAsync` unique-violation translation.
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~80 changed lines; ~1.25 hours effort.

### [T-020] Reject reserved __platform__ tenant claim at API actor boundary
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-015, R-013]`
- Protects: N/A
- Objective: Reject any caller token whose `tenant_id` / `tid` claim equals `BackgroundJobTenants.Platform` (`"__platform__"`) at `ActorClaims` / `ActorContextMiddleware` so external callers cannot impersonate the platform-internal background job tenant.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Hosting/ActorClaims.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Middleware/ActorContextMiddleware.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/TenantlessCallerTests.cs` (Modify; observed)
- Implementation Steps:
  1. In `ActorClaims.TenantOf` (or `ActorContextMiddleware.InvokeAsync` before setting `actorContext.TenantId`), treat `BackgroundJobTenants.Platform` (`StringComparison.OrdinalIgnoreCase`) as disallowed/null (or throw `UnauthorizedAccessException` / `AuthorizationDeniedException` when matched on an incoming token).
  2. Add a test in `TenantlessCallerTests.cs` verifying a JWT carrying `tenant_id = "__platform__"` is refused with `401`/`403` and schedules no jobs or writes.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/TenantlessCallerTests.cs`: verifies `tenant_id = "__platform__"` token is rejected.
- Acceptance Criteria:
  - [x] Requests carrying `tenant_id = "__platform__"` receive `401 Unauthorized` or `403 Forbidden` and never reach handlers as `__platform__`.
  - [x] `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `TenantlessCallerTests` on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~TenantlessCallerTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: `Service.Api` claim extraction only; internal `PlatformJobs` continues calling `IBackgroundJobScheduler` directly with `BackgroundJobTenants.Platform`.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~40 changed lines; ~0.75 hour effort.

### [T-021] Implement CancelJob use case, DELETE /api/v1/jobs/{jobId} endpoint, and client method
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-015, R-013]`
- Protects: N/A
- Objective: Expose tenant-isolated job cancellation across `Application` (`CancelJobRequest`/`CancelJobHandler`), `Service.Api` (`DELETE /api/v1/jobs/{jobId}`), and `Client.Contracts` (`WorkflowManagerClient.CancelJobAsync`), matching the technical specification.
- Files Affected:
  - `src/WorkflowManager.Application/Jobs/CancelJob.cs` (Create; Proposed)
  - `src/WorkflowManager.Application/ApplicationServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/Endpoints/JobEndpoints.cs` (Modify; observed)
  - `src/WorkflowManager.Client.Contracts/Jobs/JobDtos.cs` (Modify; observed)
  - `src/WorkflowManager.Client.Contracts/WorkflowManagerClient.cs` (Modify; observed)
  - `tests/WorkflowManager.Application.Tests/JobSchedulingTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Client.Contracts.Tests/WorkflowManagerClientTests.cs` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/JobTenantIsolationTests.cs` (Modify; observed)
- Implementation Steps:
  1. Create `CancelJobRequest` (`IAuthorizableRequest` requiring `PermissionKey.WorkflowJobManage` at `ResourceScope.Domain`) and `CancelJobHandler` calling `scheduler.CancelAsync(request.TenantId, request.JobId, cancellationToken)`, throwing `ResourceNotFoundException` (`404`) when `false` or returning `CancelJobResponse(JobId, Cancelled)`.
  2. Register `CancelJobHandler` in `ApplicationServiceCollectionExtensions.cs`, map `DELETE /{jobId}` in `JobEndpoints.cs`, and add `CancelJobResponse` + `CancelJobAsync` (`Proposed`) in `Client.Contracts`.
  3. Add unit, client contract, and cross-tenant API tests proving Tenant A can cancel its own job while Tenant B receives `404` and cannot cancel Tenant A's job.
- Tests Added/Updated:
  - `JobSchedulingTests.cs`, `WorkflowManagerClientTests.cs`, and `JobTenantIsolationTests.cs`: verify `CancelJob` authorization, client URL encoding, and cross-tenant isolation.
- Acceptance Criteria:
  - [x] `DELETE /api/v1/jobs/{jobId}` enforces `Workflow.Job.Manage` and tenant ownership, and `WorkflowManagerClient.CancelJobAsync` round-trips cleanly.
  - [x] `Application.Tests`, `Client.Contracts.Tests`, `ArchTests`, `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `JobTenantIsolationTests` on `T-001` DB pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.Application.Tests/WorkflowManager.Application.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~JobSchedulingTests" && dotnet test tests/WorkflowManager.Client.Contracts.Tests/WorkflowManager.Client.Contracts.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`: `Application.Tests` 91/91, `Client.Contracts.Tests` 14/14)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore && ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-build --no-restore --filter "FullyQualifiedName~JobTenantIsolationTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Service.Api.Tests` `NOT RUN` at baseline)
    - Verification status: Unverified until `T-001` isolated DB is active.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
- Prerequisites: `T-020`
- Blast Radius & Rollback:
  - Impact: Additive `CancelJob` endpoint, handler, and typed client method; zero breaking changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~135 changed lines across 8 files; ~2 hours effort.

### [T-022] Enable version-1 definition creation and valid starter payload in Definitions.razor
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-011, R-011]`
- Protects: N/A
- Objective: Allow Blazor portal users to create version-1 workflow definitions (`CreateDefinitionAsync`) as well as publish new versions (`UpdateDefinitionAsync`), provide `Description` and `ServiceLevelMinutes` inputs, and default to a valid minimal Elsa 3.5 flowchart payload.
- Files Affected:
  - `src/WorkflowManager.UI.Web/Components/Pages/Definitions.razor` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/DefinitionsPageTests.cs` (Create; Proposed)
- Implementation Steps:
  1. Update `Definitions.razor` to detect whether the entered `Key` exists in `_definitions` (or provide Create vs New Version behavior) and call `Client.CreateDefinitionAsync` for new keys or `Client.UpdateDefinitionAsync` for existing keys.
  2. Add optional `Description` and `ServiceLevelMinutes` fields, and initialize `_payload` to a valid minimal Elsa 3.5 flowchart JSON payload matching `docs/workflow-definition-payload.md`.
  3. Create `DefinitionsPageTests.cs` (`Proposed`) using bUnit + `StubServiceHandler` verifying `POST /api/v1/workflow-definitions` is sent for new keys and `PUT /api/v1/workflow-definitions` for existing keys.
- Tests Added/Updated:
  - `tests/WorkflowManager.UI.Web.Tests/DefinitionsPageTests.cs` (`Proposed`): covers create vs update submission and default payload validation structure.
- Acceptance Criteria:
  - [x] `/definitions` dispatches `POST` for a new definition key and `PUT` for an existing key, and default payload is a valid Elsa flowchart JSON document.
  - [x] `WorkflowManager.UI.Web.Tests`, `dotnet build`, and `dotnet format --verify-no-changes --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 13/13)
    - Verification status: Must be re-run with new `DefinitionsPageTests` after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-005, T-019`
- Blast Radius & Rollback:
  - Impact: `Definitions.razor` UI component only.
  - Rollback: `git revert <task-commit-sha>`.
- Size: M
- Estimate Assumptions: ~110 changed lines across 2 files; ~1.5 hours effort.

### [T-023] Validate RateLimiting:PermitLimit at startup, align dev ports, and fix Admin.razor error display
- Task Type: Implementation
- Milestone: Milestone 2: Remaining Defects & Security Hardening
- Linked Findings & Recommendations: `[F-016, R-014]`
- Protects: N/A
- Objective: Fail fast at startup when `RateLimiting:PermitLimit <= 0`, align local development base URL / CORS ports across `Service.Api` and `UI.Web`, and surface `failure.Error.Message` consistently in `Admin.razor:444`.
- Files Affected:
  - `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs` (Modify; observed)
  - `src/WorkflowManager.Service.Api/appsettings.Development.json` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Program.cs` (Modify; observed)
  - `src/WorkflowManager.UI.Web/Components/Pages/Admin.razor` (Modify; observed)
  - `tests/WorkflowManager.Service.Api.Tests/AuthenticationConfigurationTests.cs` (Modify; observed)
  - `tests/WorkflowManager.UI.Web.Tests/AdminPageTests.cs` (Modify; observed)
- Implementation Steps:
  1. Validate `permitLimit > 0` inside `AddWorkflowManagerApi` (`ApiServiceCollectionExtensions.cs`), throwing `InvalidOperationException` at startup if `<= 0`.
  2. Update `UI.Web/Program.cs:19` fallback `WorkflowManager:BaseAddress` to `"http://localhost:5052"` (matching `Service.Api/launchSettings.json`) and `Service.Api/appsettings.Development.json` `Cors:AllowedOrigins` to include `"http://localhost:5031"`.
  3. Update `Admin.razor:444` from `failure.Message` to `failure.Error.Message` and add unit tests covering non-positive `RateLimiting:PermitLimit` and `Admin.razor` save error display.
- Tests Added/Updated:
  - `AuthenticationConfigurationTests.cs` (or dedicated config test): asserts `RateLimiting:PermitLimit = 0` throws `InvalidOperationException` during DI registration.
  - `AdminPageTests.cs`: asserts `SaveAsync` displays `ApiError.Message` on `PUT /api/v1/acl` failure.
- Acceptance Criteria:
  - [x] `RateLimiting:PermitLimit <= 0` fails at startup rather than at first HTTP request.
  - [x] `UI.Web.Tests`, `dotnet build`, `dotnet format --verify-no-changes --no-restore`, and `AuthenticationConfigurationTests` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet test tests/WorkflowManager.UI.Web.Tests/WorkflowManager.UI.Web.Tests.csproj --configuration Release --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`PASS`, 13/13)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore && dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Build `PASS` at baseline
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: Startup validation, local development defaults, and one error alert line in `Admin.razor`.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~55 changed lines; ~0.75 hour effort.

---

## Milestone 4: Performance & Operational Maturity

### [T-024] Enforce dotnet format check and verify container checks in CI workflow
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `[F-012, R-014]`
- Protects: N/A
- Objective: Add `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` to `.github/workflows/ci.yml` after `dotnet restore` so formatting drift fails CI automatically, and verify container build/compose checks in CI/local Docker.
- Files Affected:
  - `.github/workflows/ci.yml` (Modify; observed)
- Implementation Steps:
  1. Add a `Format` step (`run: dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`) in `.github/workflows/ci.yml` immediately after `Restore`.
  2. Validate YAML syntax and verify `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` passes locally after restore.
- Tests Added/Updated:
  - None — CI workflow gate addition.
- Acceptance Criteria:
  - [x] `.github/workflows/ci.yml` executes `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` as a hard gate.
  - [x] `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore` and `dotnet build WorkflowManager.slnx --configuration Release --no-restore` pass.
- Verification Commands:
  - Targeted:
    - Command: `dotnet format WorkflowManager.slnx --verify-no-changes --no-restore`
    - Provenance: Derived
    - Audit execution: Executed at baseline (`FAIL`, exit code `2`; cleared by `T-004`)
    - Verification status: Must be re-run after `T-004` and `T-024`.
    - Safety prerequisites: None.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed (`.github/workflows/ci.yml:52`, `--no-restore`)
    - Audit execution: Executed at baseline (`PASS`, 0 warnings)
    - Verification status: Must be re-run after edit.
    - Safety prerequisites: None.
- Prerequisites: `T-004`
- Blast Radius & Rollback:
  - Impact: CI workflow only; zero runtime code changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~5 changed lines; ~0.25 hour effort.

### [T-025] Verify post-engine UnitOfWork commit failure split-brain hypothesis (F-018)
- Task Type: Verification
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-018` (`Recommendation: N/A — evidence gathering only`)
- Protects: N/A
- Objective: Execute a fault-injection test against `ApproveTaskHandler` / `ResumeWorkflowHandler` simulating a `UnitOfWork.CommitAsync` failure immediately after `ElsaWorkflowEngineAdapter.ResumeAsync` completes, confirming or refuting split-brain divergence between `workflow_mgr` and `Elsa` schemas.
- Files Affected:
  - `tests/WorkflowManager.Service.Api.Tests/SplitBrainVerificationTests.cs` (Create; Proposed temporary or diagnostic verification test)
- Implementation Steps:
  1. Using the isolated `T-001` PostgreSQL container, register a decorating `IUnitOfWork` in a test `WebApplicationFactory` that succeeds on `FlushAsync` and throws on `CommitAsync` after `engine.ResumeAsync` completes.
  2. Inspect `workflow_mgr.workflow_instances`, `workflow_mgr.approval_tasks`, and `"Elsa"."WorkflowInstances"` after the failure.
  3. Record findings; if confirmed, promote `F-018` to Confirmed in [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md) and plan compensation/outbox-driven engine execution before implementing a fix.
- Tests Added/Updated:
  - `tests/WorkflowManager.Service.Api.Tests/SplitBrainVerificationTests.cs` (`Proposed`): diagnostic verification test for `F-018`.
- Acceptance Criteria:
  - [x] Observed DB state in both `workflow_mgr` and `Elsa` schemas after post-engine commit failure is recorded with evidence.
  - [x] No regression in existing passing unit/arch or `T-001` integration suites.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~SplitBrainVerificationTests"`
    - Provenance: Proposed
    - Audit execution: Not executed
    - Verification status: Unverified evidence-gathering task.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001`.
  - Regression:
    - Command: `dotnet build WorkflowManager.slnx --configuration Release --no-restore`
    - Provenance: Observed (`.github/workflows/ci.yml:52`, `--no-restore`)
    - Audit execution: Executed at baseline (`PASS`, 0 warnings)
    - Verification status: Must be re-run if test file is retained.
    - Safety prerequisites: None.
- Prerequisites: `T-001, T-004`
- Blast Radius & Rollback:
  - Impact: Test/verification only; zero production code changes.
  - Rollback: `git revert <task-commit-sha>`.
- Size: S
- Estimate Assumptions: ~60 changed test lines; ~1 hour effort.

### [T-026] Verify Serilog PostgreSQL sink behavior under least-privilege DB role and log retention needs (F-019)
- Task Type: Verification
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-019` (`Recommendation: N/A — evidence gathering only`)
- Protects: N/A
- Objective: Test `ObservabilitySetup` (`Serilog.Sinks.PostgreSQL` with `needAutoCreateTable: true`) against the isolated `T-001` PostgreSQL instance using a non-owner application role (`SELECT, INSERT, UPDATE, DELETE` only without `CREATE` on `workflow_mgr`) to verify startup behavior and document log table retention requirements.
- Files Affected:
  - None — verification run against isolated disposable PostgreSQL container (or diagnostic integration test if retained).
- Implementation Steps:
  1. On the isolated `T-001` PostgreSQL container, run migrations first, then create a least-privilege app role without `CREATE` on schema `workflow_mgr`.
  2. Start the host or execute `AddWorkflowManagerObservability(..., logConnectionString)` and emit an information log event.
  3. Record whether `Serilog.Sinks.PostgreSQL` fails or drops logs when `workflow_mgr.logs` does not yet exist, and confirm whether an explicit EF/SQL migration + retention job should be scheduled.
- Tests Added/Updated:
  - None — execution-only operational verification.
- Acceptance Criteria:
  - [x] Behavior of `needAutoCreateTable: true` under least-privilege DB roles is empirically verified and documented.
  - [x] Zero impact on passing baseline suites or live `5432` stack.
- Verification Commands:
  - Targeted:
    - Command: `LOGS_CONNECTION_STRING="Host=localhost;Port=5444;Database=wms_logs_probe;Username=app_rw;Password=<test-only>" /tmp/opencode/run-api.sh` (the host of `T-001`, with the logs connection string pointed at the least-privilege role) and the sink harness `Serilog.Sinks.PostgreSQL` with `Serilog.Debugging.SelfLog` enabled
    - Provenance: Observed (executed against the disposable container of `T-001`; the live stack on `5432` was only read)
    - Audit execution: Executed
    - Verification status: **Verified** — the sink refuses the least-privilege role with `42501 permission denied for schema workflow_mgr`, drops every event and reports nothing; the owner role writes 3 rows per run and creates the table itself. `F-019` is promoted to Confirmed in [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md) with the evidence table.
    - Safety prerequisites: Isolated disposable PostgreSQL container from `T-001` only (`wms-disposable-pg`, host port `5444`); the harness was terminated immediately after the log check.
  - Regression:
    - Command: `dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~ObservabilityTests"`
    - Provenance: Derived
    - Audit execution: Not executed (`Infrastructure.Tests` was not touched by this task)
    - Verification status: No production code changed, so no baseline suite can regress.
    - Safety prerequisites: Complete `T-002` or target `Port=5444`.
- Prerequisites: `T-001`
- Blast Radius & Rollback:
  - Impact: Zero repository file changes beyond this documentation; isolated disposable container only. The role `app_rw` and the database `wms_logs_probe` live on the disposable container and vanish with it.
  - Rollback: Stop and remove the disposable test container.
- Size: S
- Estimate Assumptions: 0 changed LOC; ~0.5 hour verification effort.

---

## Milestone 4: Performance & Operational Maturity — the remedies of the confirmed findings

### [T-027] The platform owns the table of the diagnostic logs, and the table does not grow for ever (F-019)
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-019` (Confirmed by the runtime probe of `T-026`)
- Protects: N/A
- Objective: The table of the diagnostic logs belongs to the platform and not to the sink that writes it, so a role that may only write to the logs can write to them; and the table has a retention, so it does not grow for ever.
- Files Affected:
  - `src/WorkflowManager.Core/Abstractions/IDiagnosticLogStore.cs` (new) — the port of the table of the logs.
  - `src/WorkflowManager.Infrastructure/Observability/DiagnosticLogTable.cs` (new) — the schema, the name and the DDL of the table, the one place that knows its shape.
  - `src/WorkflowManager.Infrastructure/Observability/DiagnosticLogConnection.cs` (new) — the database the logs live in.
  - `src/WorkflowManager.Infrastructure/Observability/DiagnosticLogTableProvisioner.cs` (new) — brings the schema and the table up on the connection of the logs, and leaves a table that is there alone.
  - `src/WorkflowManager.Infrastructure/Observability/PostgresDiagnosticLogStore.cs` (new) — removes the logs that are too old to keep.
  - `src/WorkflowManager.Infrastructure/Observability/ObservabilitySetup.cs` — `needAutoCreateTable: false` and Serilog's own `SelfLog` on the error stream of the process.
  - `src/WorkflowManager.Application/Jobs/LogRetentionJobHandler.cs` (new) — the job `logs.retention`.
  - `src/WorkflowManager.Application/Jobs/WorkflowJobNames.cs`, `src/WorkflowManager.Application/Jobs/PlatformJobs.cs` — the name and the scheduling of the job.
  - `src/WorkflowManager.Infrastructure/Persistence/Migrations/20261220161429_AddDiagnosticLogTable.cs` (new) — the migration that creates the table in the database of the platform.
  - `src/WorkflowManager.Service.Api/Program.cs`, `src/WorkflowManager.Service.Api/Hosting/ApiServiceCollectionExtensions.cs`, `src/WorkflowManager.Service.Api/Hosting/PlatformJobsRegistrationHostedService.cs` — the wiring of the table and of the job.
  - `.env.example`, `docker-compose.yml`, `src/WorkflowManager.Service.Api/appsettings.json` — the window of the retention and the cron of the job.
- Implementation Steps:
  1. The DDL of the table moves into the platform (`DiagnosticLogTable`), the sink stops creating the table, and the platform brings it up - by its own migration and by a provisioner on the connection of the logs.
  2. A table that is already there is left alone: a deployment that keeps its own shape keeps it.
  3. The job `logs.retention` removes the logs that are older than the window of the deployment (fourteen days by default, a minimum of one), and the host schedules it every day.
  4. A failure of the sink is a line in the log of the container: Serilog's own `SelfLog` is enabled.
- Tests Added/Updated:
  - `tests/WorkflowManager.Infrastructure.Tests/DiagnosticLogTests.cs` (new) — the platform brings the table up with the shape of the sink, a table that is there is left alone, a role that may only write to the logs writes to them, and the retention removes the logs that are too old.
  - `tests/WorkflowManager.Application.Tests/LogRetentionJobTests.cs` (new) — the window of the job, its floor and its failure.
  - `tests/WorkflowManager.Service.Api.Tests/PlatformJobsTests.cs` — the host schedules the fourth job of the platform.
- Acceptance Criteria:
  - [x] The sink runs with `needAutoCreateTable: false`, and the table is created by the platform.
  - [x] A role with `USAGE` on the schema and `INSERT` on the table writes every log - proved at runtime, with zero `42501` in the log of the host.
  - [x] A table that is already there is left alone.
  - [x] The job `logs.retention` removes the logs that are older than the window, and the host schedules it.
  - [x] A failure of the sink is visible: `SelfLog` writes on the error stream of the process.
  - [x] The Release build holds 0 warnings, `dotnet format --verify-no-changes` exits 0, and the whole suite passes against the disposable PostgreSQL of `T-001`.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~DiagnosticLogTests"`
    - Provenance: Observed
    - Audit execution: Executed
    - Verification status: **Verified** — 4/4 passed, and the runtime proof of the host against the disposable container wrote 63 rows through the least-privilege role with zero `42501`.
    - Safety prerequisites: The disposable PostgreSQL of `T-001` only (host port `5444`); the live stack on `5432` was never written to.
  - Regression:
    - Command: `dotnet test --configuration Release --no-build` (the whole solution)
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: **Verified** — 487 tests passed, 0 failed (91 Core, 15 Contracts, 122 Application, 9 ArchTests, 22 UI.Web, 122 Service.Api, 106 Infrastructure).
    - Safety prerequisites: Complete `T-001` or target `Port=5444`.
- Prerequisites: `T-026`
- Blast Radius & Rollback:
  - Impact: The sink no longer creates the table - a deployment whose table was never created and that may not create it has to bring it up itself (the DDL is written down in `DiagnosticLogTable.CreateTableSql`). The log table of a deployment keeps its shape: the table is left alone.
  - Rollback: The migration `20261220161429_AddDiagnosticLogTable` drops the table; the sink may be put back on `needAutoCreateTable: true` and the job may be removed from the registration of the host.
- Size: M
- Estimate Assumptions: ~0 changed LOC; ~4 hours of work and of runtime proof.

### [T-028] The platform commits its decision first and drives the engine afterwards (F-018)
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-018` (Confirmed by the fault injection of `T-025`)
- Protects: N/A
- Objective: The engine is never driven inside the transaction of the platform: the request commits the decision of the platform first, drives Elsa afterwards, and a drive that fails is retried by a job.
- Files Affected:
  - The five handlers that drive the engine: `src/WorkflowManager.Application/Approvals/ApproveTask.cs`, `src/WorkflowManager.Application/Approvals/RejectTask.cs`, `src/WorkflowManager.Application/Workflows/AdvanceWorkflowStep.cs`, `src/WorkflowManager.Application/Workflows/ResumeWorkflow.cs`, `src/WorkflowManager.Application/Workflows/CancelWorkflow.cs`.
  - The coordinator that drives the engine after the commit: `src/WorkflowManager.Application/Workflows/EngineDriveCoordinator.cs`.
  - The record of the drive that is pending on the instance (`src/WorkflowManager.Core/Workflows/PendingEngineDrive.cs`), and the column that carries it (`PendingDrive`, a `jsonb`).
  - The adapter of the engine, with the state of the engine's instance (`GetStateAsync`) and a `CancelAsync` that reports whether the workflow was stopped.
  - The job `engine.sync` (`src/WorkflowManager.Application/Jobs/EngineSyncJobHandler.cs`), which drives or reconciles the instances whose drive is pending.
- Implementation Steps:
  1. The drive that is pending is recorded on the instance - the action, the target, the moment it was asked for and the state the engine was in before.
  2. The request commits its decision and drives the engine afterwards; a drive that fails does not undo the decision.
  3. The job `engine.sync` picks the instances whose drive is pending up: it drives the engine when the engine did not move, and it reconciles the state of the platform with the state of the engine when the engine did.
- Tests Added/Updated:
  - The fault injection of `T-025` inverted: the commit succeeds and the drive fails, and the job repairs the instance (`tests/WorkflowManager.Service.Api.Tests/EngineDriveTests.cs`).
  - The test of `T-025` inverted with it: a commit that is refused happens before the engine is driven, so the two schemas stay together (`tests/WorkflowManager.Service.Api.Tests/SplitBrainVerificationTests.cs`).
  - The order of the platform (`tests/WorkflowManager.Application.Tests/EngineDriveTests.cs`), the record of the drive (`tests/WorkflowManager.Core.Tests/PendingEngineDriveTests.cs`) and the round trip of the column (`tests/WorkflowManager.Infrastructure.Tests/RepositoryIntegrationTests.cs`).
- Acceptance Criteria:
  - [x] A commit that is refused does not leave the engine ahead of the platform.
  - [x] A drive that fails leaves the platform committed, and the job brings the engine back to the state of the platform.
  - [x] The Release build holds 0 warnings, `dotnet format --verify-no-changes` exits 0, and the whole suite passes against the disposable PostgreSQL of `T-001`.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~SplitBrain"`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: **Verified** — the fault injection was inverted and the two schemas stay together; the drive that fails leaves the platform committed and the job `engine.sync` repairs the workflow. The whole suite passes: 499 tests passed, 0 failed (96 Core, 15 Contracts, 127 Application, 9 ArchTests, 22 UI.Web, 123 Service.Api, 107 Infrastructure). `codecheck .` reports 0 findings and `dotnet format --verify-no-changes --no-restore` exits 0.
    - Safety prerequisites: Complete `T-001` or target `Port=5444`.
- Prerequisites: `T-025`
- Blast Radius & Rollback:
  - Impact: The three handlers that drive the engine change the order of their steps, and the instances carry a column of their own.
  - Rollback: The handlers drive the engine inside the transaction again, and the column is dropped by a migration.
- Size: L
- Estimate Assumptions: ~0 changed LOC; ~1 day of work.

### [T-029] The connection of the diagnostic logs is the one of the deployment, and the tests write theirs into their own database (F-020)
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-020` (Confirmed by the run of the CI behind PR #148)
- Protects: N/A
- Objective: The host writes its diagnostic logs into the database the deployment names for them, and the host of the tests writes them into the database of the tests.
- Files Affected:
  - The connection of the logs and the rule that resolves it (`src/WorkflowManager.Infrastructure/Observability/DiagnosticLogConnection.cs`), and the two places that read it (`ApiServiceCollectionExtensions`, `InfrastructureServiceCollectionExtensions`).
  - The host of the tests (`tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs`).
  - The deployment of the CI (`.github/workflows/ci.yml`), which names the database of the logs the way the compose stack does.
- Implementation Steps:
  1. An empty name is no name: the connection of the logs falls back to the connection of the platform when the deployment names no database for the logs.
  2. The host of the tests names the database of the tests for its logs, so the tests write their trail into the database they own.
- Tests Added/Updated:
  - The rule of the connection (`tests/WorkflowManager.Infrastructure.Tests/DiagnosticLogConnectionTests.cs`) and the host of the tests (`tests/WorkflowManager.Service.Api.Tests/DiagnosticLogConnectionTests.cs`).
- Acceptance Criteria:
  - [x] A deployment that names no database for the logs starts, and its logs land next to its data.
  - [x] The tests write their logs into the database of the tests and not into the trail of another stack.
  - [x] The Release build holds 0 warnings, `dotnet format --verify-no-changes` exits 0, and the whole suite passes against the disposable PostgreSQL of `T-001`.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~DiagnosticLogConnectionTests"`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: **Verified** - the CI's situation was reproduced locally (a configuration of the development whose password does not authenticate): the API suite failed with the very same error before the fix (92 of 122 tests) and passes with it (124 tests). The whole suite passes: 504 tests passed, 0 failed (96 Core, 15 Contracts, 127 Application, 9 ArchTests, 22 UI.Web, 124 Service.Api, 111 Infrastructure). `codecheck .` reports 0 findings and `dotnet format --verify-no-changes --no-restore` exits 0.
    - Safety prerequisites: Complete `T-001` or target `Port=5444`.
- Prerequisites: `T-027`
- Blast Radius & Rollback:
  - Impact: The host of a deployment that named an empty database for the logs now writes them next to its data instead of refusing to start; the host of the tests writes them into the database of the tests.
  - Rollback: The rule of the connection is put back to a null check and the host of the tests names no database for its logs.
- Size: S
- Estimate Assumptions: ~0 changed LOC; ~2 hours of work.

### [T-030] The round that drives the engine again leaves a drive that is still in flight to the request that asked for it (F-021)
- Task Type: Implementation
- Milestone: Milestone 4: Performance & Operational Maturity
- Linked Findings & Recommendations: `F-021` (Confirmed by the run of the CI behind PR #156)
- Protects: N/A
- Objective: The round that drives the engine again repairs the drives that were abandoned, and it leaves the drives that are still in flight to the request that asked for them.
- Files Affected:
  - The round that drives the engine again (`src/WorkflowManager.Application/Jobs/EngineSyncJobHandler.cs`), which now reads the clock and leaves a young drive alone.
  - The scheduling of the round (`src/WorkflowManager.Application/Jobs/PlatformJobs.cs` and `src/WorkflowManager.Service.Api/Hosting/PlatformJobsRegistrationHostedService.cs`), which carries the window in the payload of the job.
  - The host of the tests (`tests/WorkflowManager.Service.Api.Tests/ApiFactory.cs`), which schedules the round with the cron that never fires.
- Implementation Steps:
  1. The record of an open drive carries the moment the platform asked for it, so the round can tell a drive that is in flight from a drive that was abandoned.
  2. The round leaves a drive that is younger than the window of the deployment (`Jobs:EngineSyncMinimumDriveAgeSeconds`, two minutes by default) to the request that asked for it; an older drive is repaired as before.
  3. The host of the tests schedules the round with the cron that never fires, like the other jobs of the platform.
- Tests Added/Updated:
  - The round that leaves a young drive alone and the window that the deployment may set (`tests/WorkflowManager.Application.Tests/EngineDriveTests.cs`).
  - The round through the API (`tests/WorkflowManager.Service.Api.Tests/EngineDriveTests.cs`) and the scheduling of the round (`tests/WorkflowManager.Service.Api.Tests/PlatformJobsTests.cs`).
- Acceptance Criteria:
  - [x] The engine does not run a step twice because a round ran beside the request that asked for the drive.
  - [x] A drive that was abandoned is still repaired by the round.
  - [x] The Release build holds 0 warnings, `dotnet format --verify-no-changes` exits 0, and the whole suite passes against the disposable PostgreSQL of `T-001`.
- Verification Commands:
  - Targeted:
    - Command: `ConnectionStrings__WorkflowManager="Host=localhost;Port=5444;Database=workflow_manager;Username=workflow_manager;Password=<test-only>" dotnet test tests/WorkflowManager.Service.Api.Tests/WorkflowManager.Service.Api.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~EngineDrive"`
    - Provenance: Derived
    - Audit execution: Executed
    - Verification status: **Verified** - the situation of the CI was reproduced locally (the round of the test host on the cron of the deployment): the API suite failed three times out of three before the fix and passes with it (three runs in a row). The whole suite passes: 508 tests passed, 0 failed (96 Core, 15 Contracts, 129 Application, 9 ArchTests, 22 UI.Web, 126 Service.Api, 111 Infrastructure). `codecheck .` reports 0 findings and `dotnet format --verify-no-changes --no-restore` exits 0.
    - Safety prerequisites: Complete `T-001` or target `Port=5444`.
- Prerequisites: `T-028`
- Blast Radius & Rollback:
  - Impact: A drive that was abandoned is repaired two minutes later than before, and the round no longer touches a workflow that a request is working on.
  - Rollback: The window is set to zero (`Jobs:EngineSyncMinimumDriveAgeSeconds`), and the round repairs every drive it finds again.
- Size: S
- Estimate Assumptions: ~0 changed LOC; ~3 hours of work.
