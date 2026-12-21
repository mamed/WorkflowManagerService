# WorkflowManagerService — Engineering Recommendations

All recommendations below synthesize Confirmed findings (`F-001` through `F-017`) from [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md). `F-018` and `F-019` were confirmed afterwards by runtime probes, but they carry no planned recommendation: their tasks were verification-only. The remedy of `F-019` is implemented since (the task `T-027` of the backlog: the platform owns the table of the diagnostic logs and the table does not grow for ever); the remedy of `F-018` is implemented since as well (the task `T-028`: the platform commits its decision first and drives the engine afterwards, and a drive that fails is retried by the job `engine.sync`). The remedy of `F-020` - the connection of the diagnostic logs - is implemented as well (the task `T-029`, the story `WM-79`: an empty name is no name, and the host of the tests writes its trail into the database of the tests). The remedy of `F-021` - the round that drives the engine again repairing a drive that is still in flight - is implemented as well (the task `T-030`, the story `WM-82`: the round leaves a drive that was asked for a moment ago to the request that asked for it, and the host of the tests schedules the round with the cron that never fires).

---

## 1. Prioritized Recommendations

### [R-001] Tenant-scope users, groups, group_members, and user_roles schema and repository queries
- Status: Planned
- Resolves Findings: [F-001]
- Priority and rationale: P0 (Critical). Eliminates cross-tenant group ownership overwrites and cross-tenant role leakage during `POST /api/v1/users-groups/sync` and `AclAuthorizationService.EvaluateAsync`.
- Architectural objective: Partition `users`, `groups`, `group_members`, and `user_roles` by `TenantId` at both schema/key and repository port levels while keeping `Core` free of persistence dependencies.
- Target pattern: Composite tenant-scoped primary keys `(TenantId, UserId)`, `(TenantId, GroupId)`, `(TenantId, GroupId, UserId)`, and `(TenantId, UserId, RoleId)` enforced via EF Core migration and tenant-parameterized `IUserGroupRepository` methods.
- Implementation strategy:
  1. Add `TenantId` to `UserRole` (`Core/Security`) and update `IUserGroupRepository` signatures (`GetUserAsync(tenantId, userId, ...)`, `ListUserRolesAsync(tenantId, userId, ...)`, `ReplaceUserRolesAsync(tenantId, userId, ...)`).
  2. Update `IdentityConfigurations`, `UserGroupEntity` models, `SecurityMappings`, and `UserGroupRepository` to key and filter `Users`, `Groups`, `GroupMembers`, and `UserRoles` by `TenantId`, plus generate an EF Core migration (`Proposed`).
  3. Update `SyncUserIdentityHandler` and `AclAuthorizationService` to pass `TenantId` to all user/role/group queries and saves.
- Alternatives considered:
  - *Enforcing global uniqueness with `409 Conflict` when a `GroupId` exists in another tenant*: Rejected because independent tenants legitimately use identical group names/IDs (`"admins"`, `"approvers"`), which `GroupMembershipResolver` already anticipates (`GroupMembershipResolver.cs:16`).
  - *Prefixing IDs internally (`{tenantId}:{groupId}`)*: Rejected because it leaks internal encoding into API responses (`GroupDto.GroupId`) and ACL entries (`AccessControlEntry.SubjectId`).
- Trade-offs: Requires an EF Core schema migration altering primary keys on identity tables (existing duplicate-free rows backfill `TenantId` from `users`/`groups`); introduces a breaking signature change on internal port `IUserGroupRepository` (public REST contracts remain unchanged).
- Expected benefit: Prevents cross-tenant group overwrite and cross-tenant `SystemRole` leakage even when OIDC `sub` or `groups` identifiers overlap across tenants.
- Effort estimate: L
- Estimate assumptions: ~2–3 engineering days including characterization tests, EF migration with data backfill, repository/handler updates, and cross-tenant PostgreSQL regression tests; PostgreSQL migration requires local DB execution.
- Implementation risk: High
- Deferral reason: N/A

### [R-002] Keep OIDC access_token server-side across Blazor prerender and circuit initialization
- Status: Planned
- Resolves Findings: [F-002]
- Priority and rationale: P1 (High). Prevents raw OIDC bearer tokens from being serialized into HTML responses (`PersistentComponentState`) sent to browsers.
- Architectural objective: Pass the authenticated user's access token from the initial HTTP request to the Interactive Server circuit strictly in server memory without embedding JWTs in HTML markup.
- Target pattern: Server-side ephemeral `ITokenHandoffStore` (`Proposed`, e.g., `IMemoryCache` with short-lived single-use cryptographic opaque handle persisted in `PersistentComponentState` instead of the raw JWT) or resolving tokens directly via server-side `AuthenticationStateProvider` / `IHttpContextAccessor` + cookie ticket store.
- Implementation strategy:
  1. Introduce a `Proposed` server-side `CircuitTokenHandoff` service backed by `IMemoryCache` (short TTL, single-use `Consume(handle)`) so `AccessTokenBridge.razor` persists only a random opaque `Guid`/`RandomNumberGenerator` handle via `PersistentComponentState` during prerender and exchanges it for the token in `CircuitTokenProvider` once the circuit initializes.
  2. Add a bUnit test verifying `AccessTokenBridge` does not persist the raw JWT string into `PersistentComponentState`.
- Alternatives considered:
  - *Disabling prerendering globally (`InteractiveServerRenderMode(prerender: false)`)*: Rejected because it degrades initial load UX and still leaves the circuit needing the token from the WebSocket upgrade `HttpContext`.
  - *Backend-for-Frontend (BFF) cookie proxy*: Over-scoped for `UI.Web` since `WorkflowManagerClient` already runs server-side inside the Blazor Server process.
- Trade-offs: Single-use in-memory handoff assumes sticky sessions (already required by Blazor Server circuits); multi-instance scaling without sticky sessions would require distributed cache.
- Expected benefit: Eliminates bearer JWT exposure in rendered HTML while preserving seamless prerender-to-circuit API authentication.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day; localized to `WorkflowManager.UI.Web` and `WorkflowManager.UI.Web.Tests`.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-003] Restore MudBlazor.min.js script reference in App.razor
- Status: Planned
- Resolves Findings: [F-003]
- Priority and rationale: P1 (High). Unblocks all MudBlazor JS-backed components (`MudSelect`, popovers, dialogs, snackbars) in real browser sessions.
- Architectural objective: Ensure `App.razor` loads MudBlazor's client script required by MudBlazor `9.16.0`.
- Target pattern: Standard MudBlazor Blazor Web App layout script inclusion (`_content/MudBlazor/MudBlazor.min.js`).
- Implementation strategy: Add `<script src="_content/MudBlazor/MudBlazor.min.js"></script>` to `src/WorkflowManager.UI.Web/Components/App.razor` after `_framework/blazor.web.js` (per MudBlazor 9 setup) and add a rendering test verifying `App.razor` markup includes both MudBlazor CSS and JS references.
- Alternatives considered: Removing MudBlazor selects in favor of native `<select>` elements — rejected as it forfeits MudBlazor UI consistency across pages.
- Trade-offs: Minimal; adds a static framework asset script request on page load.
- Expected benefit: Restores interactive `MudSelect`, `MudPopoverProvider`, `MudDialogProvider`, and `MudSnackbarProvider` behavior in browsers.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day; 1-line markup change plus rendering test.
- Implementation risk: Low
- Deferral reason: N/A

### [R-004] Isolate per-item DI scopes in SlaCheckJobHandler and ApprovalExpiryJobHandler
- Status: Planned
- Resolves Findings: [F-004]
- Priority and rationale: P1 (High). Prevents one failed/conflicted workflow or approval task from poisoning the shared EF Core `ChangeTracker` and breaking every remaining item in the batch.
- Architectural objective: Give each batch item in `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` an isolated unit of work / `DbContext` lifetime.
- Target pattern: Per-item DI scope (`IServiceScopeFactory.CreateAsyncScope()`) inside the batch loop (preferred over adding `Clear()` to `IUnitOfWork` so `Application` stays decoupled from EF `ChangeTracker` lifecycle).
- Implementation strategy:
  1. Refactor `SlaCheckJobHandler` and `ApprovalExpiryJobHandler` to create an async DI scope per item in the batch, resolving scoped repositories, `DomainEventOutbox`, and `IUnitOfWork` inside that scope so a `CommitAsync` exception leaves zero stale tracked entities for subsequent items.
  2. Add unit and integration regression tests where item #1 fails `CommitAsync` (e.g., `WorkflowConcurrencyException`) and item #2 still succeeds.
- Alternatives considered:
  - *Adding `IUnitOfWork.Reset()` (`ChangeTracker.Clear()`)*: Leaks ORM state-reset semantics into `Core` abstractions and is error-prone if repositories hold local state.
- Trade-offs: Slightly higher DI scope and DB connection churn per item (bounded by `MaxBatchSize = 500`, Npgsql connection pooling mitigates connection overhead).
- Expected benefit: True per-item failure isolation in SLA and approval-expiry background jobs.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day across `Application` handlers and tests; keeping `IWorkflowRepository` / `IApprovalRepository` interfaces unchanged.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-005] Cascade workflow cancellation to pending ApprovalTasks
- Status: Planned
- Resolves Findings: [F-005]
- Priority and rationale: P1 (High). Eliminates orphaned pending approval gates when a `WaitingForApproval` workflow is cancelled.
- Architectural objective: Atomically cancel all pending `ApprovalTask`s of a `WorkflowInstance` whenever `CancelWorkflowHandler` cancels the instance.
- Target pattern: Domain aggregate coordination within `UnitOfWork`.
- Implementation strategy:
  1. Add `IApprovalRepository.ListPendingByInstanceAsync(Guid instanceId, CancellationToken)` (`Proposed`) and implement it in `ApprovalRepository`.
  2. Update `CancelWorkflowHandler` to fetch pending tasks for `instance.Id`, call `task.Cancel(reason)` on each, and `SaveAsync` them in the same `UnitOfWork` transaction.
  3. Add unit and API regression tests verifying cancelled workflows cancel their pending `ApprovalTask`s and remove them from pending queues.
- Alternatives considered:
  - *Guarding `ApproveTaskHandler` to reject approvals on cancelled instances without updating `ApprovalTask`*: Rejected because pending tasks would still pollute `/api/v1/approvals/pending` and `/api/v1/mobile/approvals` and trigger `ApprovalExpiryJobHandler`.
- Trade-offs: One extra indexed query on `approval_tasks` during workflow cancellation; preserves all existing REST contracts.
- Expected benefit: Eliminates stale approval inbox items and prevents post-cancellation `ApproveTask` / `ApprovalExpiry` state corruption.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day across `Core`, `Application`, `Infrastructure`, and tests (may require a composite index on `(InstanceId, Status)` if query volume warrants, though `InstanceId` FK index already exists).
- Implementation risk: Low
- Deferral reason: N/A

### [R-006] Tenant-scope SignalR user groups and authorize user-group subscription
- Status: Planned
- Resolves Findings: [F-006]
- Priority and rationale: P2 (Medium). Closes cross-tenant `ApprovalRequestedEvent` leakage on SignalR when `userId` values match across tenants.
- Architectural objective: Isolate SignalR user-targeted notifications by tenant and enforce permission checks consistently.
- Target pattern: Tenant-namespaced SignalR group key `tenant:{tenantId}:user:{userId}`.
- Implementation strategy:
  1. Update `WorkflowHub` (`UserGroupPrefix` / `ChangeGroupsAsync`) to require non-empty `tenantId` + `userId` and verify read/approval eligibility (`WorkflowInstanceRead` or `WorkflowApprovalDecide`) before subscribing to `tenant:{tenantId}:user:{userId}`.
  2. Update `HubOutboxPublisher.TargetGroup` to emit `ApprovalRequestedEvent` to `tenant:{message.TenantId}:user:{assignedUserId}`.
  3. Add multi-tenant SignalR hub tests verifying Tenant A's `user-1` does not receive Tenant B's `ApprovalRequestedEvent` for `user-1`.
- Alternatives considered:
  - *Validating `UserId` uniqueness globally*: Conflicts with `R-001` multi-tenant isolation goals.
- Trade-offs: Clients without a `tenant_id` claim or permission can no longer silently receive user-targeted events; aligns with `TenantlessCallerTests` policy.
- Expected benefit: Prevents cross-tenant SignalR notification leaks.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day; localized to `WorkflowHub.cs`, `HubOutboxPublisher.cs`, and `HubSubscriptionTests.cs`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-007] Enforce TenantOwnershipGuard before domain state checks in handlers
- Status: Planned
- Resolves Findings: [F-007]
- Priority and rationale: P2 (Medium). Prevents cross-tenant workflow status disclosure (`409` vs `403`) in `AdvanceWorkflowStepHandler` and avoids wasted queries in `GetWorkflowHistoryHandler`.
- Architectural objective: Make `TenantOwnershipGuard.EnsureSameTenant` the first check immediately after loading any tenant-owned aggregate.
- Target pattern: Guard-first handler ordering.
- Implementation strategy:
  1. Move `TenantOwnershipGuard.EnsureSameTenant` above `instance.AdvanceTo(request.StepKey)` in `AdvanceWorkflowStepHandler`.
  2. Move `TenantOwnershipGuard.EnsureSameTenant` above `checkpointRepository.ListAsync`/`CountAsync` in `GetWorkflowHistoryHandler`.
  3. Add a cross-tenant regression test on `AdvanceWorkflowStepHandler` asserting `AuthorizationDeniedException` (`403`) even when the target instance is in a non-`Running` state (`Completed`).
- Alternatives considered: Returning `404` instead of `403` for cross-tenant IDs — documented for consideration, but keeping `TenantOwnershipGuard`'s `403` contract preserves existing `TenantIsolationTests` expectations.
- Trade-offs: None; strictly reduces work on unauthorized paths.
- Expected benefit: Closes the cross-tenant workflow status oracle.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day across 2 handlers and `Application.Tests`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-008] Propagate disconnected RowVersion checks in WorkflowRepository.SaveInstanceAsync
- Status: Planned
- Resolves Findings: [F-008]
- Priority and rationale: P2 (Medium). Aligns `WorkflowRepository` optimistic concurrency semantics with `ApprovalRepository` so stale `AsNoTracking()` reads cannot silently overwrite concurrent workflow updates.
- Architectural objective: Ensure `WorkflowRepository.SaveInstanceAsync` always checks concurrency against the loaded `WorkflowInstance.RowVersion` and updates the aggregate with the incremented token.
- Target pattern: Optimistic concurrency token alignment (identical to `ApprovalRepository.SaveAsync`).
- Implementation strategy:
  1. Update `WorkflowRepository.SaveInstanceAsync` so when updating an existing entity (`entry.State != EntityState.Added`), if `instance.RowVersion != token`, `entry.Property(stored => stored.RowVersion).OriginalValue = instance.RowVersion`; then set `entity.RowVersion = token + 1` and call `instance.AcceptRowVersion(token + 1)`.
  2. Add a disconnected-aggregate optimistic concurrency test for `WorkflowInstance` in `Infrastructure.Tests`.
- Alternatives considered: Switching `ListOverdueAsync` to tracked queries — rejected because batch reads are intentionally `AsNoTracking()` and any future caller passing a detached `WorkflowInstance` would remain vulnerable.
- Trade-offs: Callers constructing `WorkflowInstance.Restore(...)` in tests must pass the current `rowVersion` when updating existing rows (consistent with `ApprovalTask.Restore`).
- Expected benefit: Prevents lost updates on concurrent `WorkflowInstance` mutations (e.g., SLA job vs user advance/approval).
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day in `WorkflowRepository.cs` and `RepositoryIntegrationTests.cs`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-009] Harden AuditBehavior against tenantless callers and post-commit audit failures
- Status: Planned
- Resolves Findings: [F-009]
- Priority and rationale: P2 (Medium). Prevents `AuditBehavior` from crashing with `ArgumentException` / `500` on tenantless dispatcher calls or masking committed transactions when `AuditWriter` fails after `CommitAsync`.
- Architectural objective: Keep audit failures from corrupting business outcomes or turning `403`/`400` exceptions into `500`s while preserving best-effort auditing.
- Target pattern: Separate post-commit audit handling and explicit tenantless audit guard.
- Implementation strategy:
  1. Move `AuditOutcome.Succeeded` recording outside the handler `catch` block (or handle post-commit audit write failure via structured error logging / dedicated handling without falsely calling `WriteAsync(..., Failed, ...)`).
  2. When `string.IsNullOrWhiteSpace(actorContext.TenantId)`, either use an explicit sentinel (`"__none__"`) or skip `AuditEvent.Create` rather than passing `string.Empty` and triggering `ArgumentException`.
  3. Add unit tests in `Application.Tests` covering tenantless dispatcher failure and post-commit `IAuditWriter` exception behavior.
- Alternatives considered: Allowing whitespace `TenantId` in `AuditEvent.Create` — rejected because `AuditEvent` enforces non-empty tenant attribution at the domain boundary.
- Trade-offs: If `AuditWriter` fails *after* `UnitOfWork.CommitAsync` succeeds, logging rather than throwing preserves the committed response to the client while trading strict fail-closed audit guarantees for post-commit availability (requires monitoring `AuditWriter` errors).
- Expected benefit: Eliminates spurious 500s and preserves `AuthorizationDeniedException` propagation for tenantless requests.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day in `AuditBehavior.cs` and `Application.Tests`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-010] Align IAclExtensionProvider placement in AclAuthorizationService domainChain
- Status: Planned
- Resolves Findings: [F-010]
- Priority and rationale: P2 (Medium). Ensures persisted `ResourceScope.Domain` ACLs with `InheritanceMode.Explicit` cannot silently suppress `IAclExtensionProvider` entries (including explicit `Deny` rules).
- Architectural objective: Make `IAclExtensionProvider` domain rules participate reliably in `PermissionEvaluator.Evaluate` regardless of persisted `Domain` ACL inheritance flags.
- Target pattern: Evaluate extension-contributed `Domain` entries at the resource's level (or as an independent extension chain / merged `ResourceScope.Domain` level) without being cut off by persisted `Explicit` lists.
- Implementation strategy:
  1. Update `AclAuthorizationService` so `domainList` from `IAclExtensionProvider` is placed before persisted parent domain lists (or evaluated as a `Hierarchical` level / merged into the matching `(ResourceType, ResourceId)` level) so `PermissionEvaluator.ApplyInheritance` never skips extension `Deny`/`Allow` entries when a persisted `Domain` list exists.
  2. Add unit tests in `Application.Tests` covering a persisted `Explicit` `Domain` ACL paired with an `IAclExtensionProvider` `Deny` (and `Allow`) entry.
- Alternatives considered: Changing `PermissionEvaluator.ApplyInheritance` — rejected because `ApplyInheritance`'s stop-on-`Explicit` behavior is correct for parent chains; the bug is `AclAuthorizationService` appending extension entries *after* persisted lists.
- Trade-offs: Requires confirming whether persisted `Domain` `Explicit` ACLs are intended to override `IAclExtensionProvider` `Allow`s or combine via `Deny`-beats-`Allow`; placing extension entries at the same resource level preserves `Deny`-beats-`Allow`.
- Expected benefit: Prevents accidental bypass of upper-system `IAclExtensionProvider` access controls.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day in `AclAuthorizationService.cs` and `ExtensionHookTests.cs`.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-011] Enable version-1 definition creation and valid starter payload in Definitions.razor
- Status: Planned
- Resolves Findings: [F-011]
- Priority and rationale: P2 (Medium). Makes the Blazor `/definitions` page functional for creating initial workflow definitions as well as publishing subsequent versions.
- Architectural objective: Allow portal users to create new definitions (`POST /api/v1/workflow-definitions`), publish new versions (`PUT /api/v1/workflow-definitions`), and supply `Description` and `ServiceLevelMinutes` with a valid starter Elsa payload.
- Target pattern: Explicit Create / Publish-Version UX in `Definitions.razor`.
- Implementation strategy:
  1. Update `Definitions.razor` to detect whether `_key` exists in `_definitions` (or provide explicit "Create new" vs "Publish new version" actions) calling `Client.CreateDefinitionAsync` vs `Client.UpdateDefinitionAsync`.
  2. Add optional `Description` and `ServiceLevelMinutes` fields and replace the invalid `"{}"` default payload with a valid minimal Elsa 3.5 flowchart JSON template matching `docs/workflow-definition-payload.md`.
  3. Add bUnit tests in `WorkflowManager.UI.Web.Tests` (`Proposed` `DefinitionsPageTests.cs`) covering create vs update requests.
- Alternatives considered: Auto-creating on `PUT` in the backend API — rejected because `POST` vs `PUT` semantics (`409` vs `404`) are explicit in the REST contract.
- Trade-offs: Minimal; starter JSON template in UI must remain valid against `ElsaWorkflowPayloadValidator`.
- Expected benefit: Unblocks end-to-end definition authoring in the Blazor desktop portal.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day in `Definitions.razor` and `UI.Web.Tests`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-012] Return 409 Conflict for duplicate WorkflowDefinition keys and concurrent version updates
- Status: Planned
- Resolves Findings: [F-014]
- Priority and rationale: P2 (Medium). Replaces unhandled `500 UnexpectedError` responses on duplicate `POST /api/v1/workflow-definitions` or concurrent `PUT /api/v1/workflow-definitions` with deterministic `409 Conflict` responses.
- Architectural objective: Enforce conflict detection at the Application/Infrastructure boundary for `WorkflowDefinition` creation and versioning.
- Target pattern: Pre-check in `CreateWorkflowDefinitionHandler` + `RowVersion` / PostgreSQL `23505` unique-violation translation in `UnitOfWork`.
- Implementation strategy:
  1. In `CreateWorkflowDefinitionHandler`, check `repository.GetLatestDefinitionByKeyAsync(request.Key, request.TenantId, cancellationToken)` and throw `DomainConflictException` if version 1 already exists.
  2. In `UnitOfWork.SaveAsync` (or `WorkflowDefinition` `RowVersion` + migration), catch `DbUpdateException` caused by PostgreSQL `PostgresErrorCodes.UniqueViolation` (`23505`) and translate it to `DomainConflictException` (`409`) so concurrent `POST` or `PUT` races never emit 500s.
  3. Add unit and integration tests for duplicate key create and concurrent definition update.
- Alternatives considered: Only adding `GetLatestDefinitionByKeyAsync` pre-check without DB `23505` translation — rejected because two simultaneous `POST` or `PUT` requests would still race and throw `DbUpdateException` (500).
- Trade-offs: Translating `23505` in `UnitOfWork` avoids a schema migration on `workflow_definitions` while handling concurrent races cleanly.
- Expected benefit: Clean, deterministic `409 Conflict` API responses under duplicates and concurrent definition publishing.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day across `Application`, `Infrastructure`, and tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-013] Block reserved __platform__ tenant claim at API boundary and expose CancelJob endpoint
- Status: Planned
- Resolves Findings: [F-015]
- Priority and rationale: P2 (Medium). Prevents any caller token carrying `tenant_id = "__platform__"` from impersonating the internal platform job owner, and restores the documented `CancelJob` API surface.
- Architectural objective: Enforce `BackgroundJobTenants.Platform` reservation at `ActorContextMiddleware`/`ActorClaims` and expose `DELETE /api/v1/jobs/{jobId}` end-to-end.
- Target pattern: Boundary rejection of reserved tenant sentinel + standard `RequestDispatcher` command for `CancelJob`.
- Implementation strategy:
  1. Reject `string.Equals(tenantId, BackgroundJobTenants.Platform, StringComparison.OrdinalIgnoreCase)` in `ActorClaims` / `ActorContextMiddleware` (or `AuthorizationBehavior`) so callers cannot assume the reserved platform tenant.
  2. Implement `CancelJobRequest`/`CancelJobHandler` (`PermissionKey.WorkflowJobManage`), `DELETE /api/v1/jobs/{jobId}` in `JobEndpoints`, and `WorkflowManagerClient.CancelJobAsync` (`Proposed`), returning `404` or `{ jobId, cancelled }` cleanly.
  3. Add unit and API tests for `__platform__` claim rejection and tenant-isolated `CancelJob`.
- Alternatives considered: Only checking `BackgroundJobTenants.Platform` inside `ScheduleJobHandler` — rejected because `GetJobStatus`, `WorkflowHub`, and `ActorContext` would still treat `"__platform__"` as a normal tenant.
- Trade-offs: Adds a new `DELETE /api/v1/jobs/{jobId}` route and client method (additive, non-breaking).
- Expected benefit: Closes reserved-tenant impersonation vector and aligns job management endpoints with the technical specification.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day across `Application`, `Service.Api`, `Client.Contracts`, and tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-014] Fix formatting drift, CorrelationIdTests NUL byte, startup config validation, and dev URLs
- Status: Planned
- Resolves Findings: [F-012, F-013, F-016]
- Priority and rationale: P3 (Low). Restores clean `dotnet format` verification in CI, makes `CorrelationIdTests.cs` text-safe, prevents runtime rate-limiter config crashes, and aligns local dev ports.
- Architectural objective: Eliminate tooling friction, formatting drift, and trivial configuration/UI papercuts.
- Target pattern: Standard CI formatting gate, `.NET` options validation, and consistent local defaults.
- Implementation strategy:
  1. Replace raw `0x00` in `CorrelationIdTests.cs` with `"\0"` (concatenated/escaped `"corr\0" + "42"` or `"corr\u000042"`).
  2. Run formatting remediation (`AclRepository.cs`, `ApiFactory.cs`, 22 `using`-order files) and add `dotnet format --verify-no-changes --no-restore` to `.github/workflows/ci.yml`.
  3. Validate `RateLimiting:PermitLimit > 0` at startup in `ApiServiceCollectionExtensions`, align `UI.Web/Program.cs` default base address (`http://localhost:5052`) and `Service.Api/appsettings.Development.json` CORS (`http://localhost:5031`), and update `Admin.razor:444` to show `failure.Error.Message`.
- Alternatives considered: Suppressing `dotnet format` rules in `.editorconfig` — rejected; `.editorconfig` is deliberate and only minor drift occurred.
- Trade-offs: Formatting touch touches ~24 files (`WHITESPACE` / `IMPORTS` only) and should be isolated in its own PR/task before feature work to keep diffs clean.
- Expected benefit: Clean CI formatting gate, searchable `CorrelationIdTests.cs`, fail-fast config validation, and working out-of-the-box local dev launch.
- Effort estimate: S
- Estimate assumptions: <0.5 engineering day split across clean atomic tasks.
- Implementation risk: Low
- Deferral reason: N/A

### [R-015] Defer PostgreSQL probing out of xUnit discovery constructors
- Status: Planned
- Resolves Findings: [F-017]
- Priority and rationale: P2 (Medium). Enables safe `--filter` execution of non-DB unit tests inside `Infrastructure.Tests` and `Service.Api.Tests` without probing `localhost:5432` during test discovery.
- Architectural objective: Separate pure unit tests from PostgreSQL-dependent tests at discovery time so offline/filtered runs never touch live database sockets.
- Target pattern: Explicit test trait/category or runtime skip (or separate non-DB unit test classes/projects) instead of network I/O inside `[FactAttribute]` constructors.
- Implementation strategy:
  1. Refactor `[PostgresFact]` / `[PostgresHangfireFact]` using xUnit's `IXunitTestCaseDiscoverer` (or `BeforeAfterTestAttribute` / runtime skip helper or move non-DB tests such as `AiManagerClientTests`, `LogRedactionTests`, `ObservabilityTests`, `EngineOutcomeMapperTests`, `AuthenticationConfigurationTests`, `ExceptionHandlingTests`, `HealthProbeTests` into dedicated non-DB unit assemblies) so `dotnet test --filter` on non-DB tests performs zero network I/O to `5432`.
  2. Verify filtered unit execution in offline/live-DB environments without touching `workflow-manager-postgres`.
- Alternatives considered: Keeping discovery-time probing and relying on CI environment isolation — rejected because local developer machines running `docker compose up -d` cannot safely run filtered unit tests in those assemblies.
- Trade-offs: Moving tests into new projects adds 2 `.csproj` files to `WorkflowManager.slnx`, whereas fixing `PostgresFactAttribute` via xUnit discoverer keeps existing project layout intact; either preserves all test coverage.
- Expected benefit: Safe, deterministic offline unit test execution across the entire solution.
- Effort estimate: M
- Estimate assumptions: ~0.5–1 engineering day in `tests/WorkflowManager.Infrastructure.Tests` and `tests/WorkflowManager.Service.Api.Tests`.
- Implementation risk: Low
- Deferral reason: N/A

---

## 2. Quick Wins

High-impact, low-effort (`S`) changes that can land early with minimal blast radius:
- **R-003 (`F-003`)**: Add `<script src="_content/MudBlazor/MudBlazor.min.js"></script>` to `App.razor`.
- **R-006 (`F-006`)**: Tenant-scope `WorkflowHub` user groups (`tenant:{tenantId}:user:{userId}`).
- **R-007 (`F-007`)**: Move `TenantOwnershipGuard.EnsureSameTenant` before `AdvanceTo` in `AdvanceWorkflowStepHandler`.
- **R-008 (`F-008`)**: Propagate `OriginalValue` and `AcceptRowVersion` in `WorkflowRepository.SaveInstanceAsync`.
- **R-009 (`F-009`)**: Guard `AuditBehavior` against empty `TenantId` and separate post-commit audit writes.
- **R-010 (`F-010`)**: Fix `IAclExtensionProvider` placement in `AclAuthorizationService.domainChain`.
- **R-014 (`F-012`, `F-013`, `F-016`)**: Escape NUL byte in `CorrelationIdTests.cs`, fix formatting drift, validate `PermitLimit`, align dev URLs.

---

## 3. Foundational / Architectural Changes

- **R-001 (`F-001`)**: Tenant-scoped identity schema migration (`users`, `groups`, `group_members`, `user_roles`) and `IUserGroupRepository` port updates — foundational security fix required before true multi-tenant production onboarding.
- **R-002 (`F-002`)**: Server-side opaque token handoff replacing HTML-embedded JWTs in `AccessTokenBridge.razor`.
- **R-004 (`F-004`)**: Per-item DI scope isolation in batch background jobs (`SlaCheckJobHandler`, `ApprovalExpiryJobHandler`).
- **R-005 (`F-005`) & R-012 (`F-014`)**: Cross-aggregate cancellation consistency and definition versioning conflict translation.
- **R-015 (`F-017`)**: Discovery-safe test isolation for `Infrastructure.Tests` and `Service.Api.Tests`.

---

## 4. Explicit Non-Goals and Rejected Alternatives

- **No workflow engine or scheduler replacement:** Elsa `3.5.3` and Hangfire `1.8.25` / `Hangfire.PostgreSql 1.21.1` are cleanly encapsulated and deliberate pins (`Directory.Packages.props`); replacing them is unjustified and out of scope.
- **No distributed saga/2PC across Elsa and `workflow_mgr`:** Full two-phase commit between `WorkflowManagerDbContext` and Elsa's internal EF DbContexts is rejected as unnecessary complexity; the impact of `F-018` was verified by fault injection, and the remedy that was chosen instead (the platform commits its decision first and drives the engine afterwards, with the job `engine.sync` driving it again when a drive failed) closes the window without one.
- **No BFF reverse-proxy rewrite for `UI.Web`:** `WorkflowManager.UI.Web` already calls `Service.Api` server-side via `WorkflowManagerClient`; eliminating `PersistentComponentState` token leakage (`R-002`) solves `F-002` directly without re-architecting the UI hosting model.
- **No breaking REST endpoint URL or DTO renames:** All recommendations preserve existing `/api/v1` routes and public contract shapes (only adding `DELETE /api/v1/jobs/{jobId}` in `R-013`).

---

## 5. Deferred / Accepted Findings

None — all 17 Confirmed findings (`F-001` through `F-017`) are addressed by Planned recommendations `R-001` through `R-015`. `F-018` and `F-019` were confirmed by runtime probes afterwards and stay outside the planned recommendations: their tasks were verification-only. The remedy of `F-019` is implemented since (the task `T-027`); the remedy of `F-018` is implemented since as well (the task `T-028`: the platform commits its decision first and drives the engine afterwards, and the job `engine.sync` drives it again when a drive failed). The remedy of `F-020` is implemented since as well (the task `T-029`): the connection of the logs falls back to the connection of the platform when the deployment names no database for the logs, and the host of the tests names the database of the tests. The remedy of `F-021` is implemented since as well (the task `T-030`): the round that drives the engine again leaves a drive that was asked for a moment ago to the request that asked for it, so the engine does not run a step twice and the request does not lose the race for its own workflow.
