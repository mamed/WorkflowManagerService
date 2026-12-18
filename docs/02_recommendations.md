# WorkflowManagerService — Phase 2 Engineering Recommendations

> **Basis:** Synthesizes **Confirmed** findings (`F-001` through `F-042`) from `docs/01_assessment.md`. Unverified hypotheses (`F-043`, `F-044`) are excluded from implementation recommendations and routed to verification tasks in Phase 3.
> **Note:** All proposed file paths, interfaces, and symbols are labeled `Proposed`.

---

## 1. Prioritized Recommendations

### [R-001] Enforce end-to-end multi-tenant ownership and resource-level isolation across ACLs, Application handlers, and Infrastructure repositories
- Status: Planned
- Resolves Findings: `[F-001, F-002, F-010, F-024]`
- Priority and rationale: **P0 (Critical).** Cross-tenant IDOR in `SaveAccessControlListHandler` and 16+ Application/Infrastructure handlers/repositories enables cross-tenant data access, mutation, and privilege escalation. Must be closed before any production or multi-tenant deployment.
- Architectural objective: Guarantee defense-in-depth tenant isolation at every layer: repository ports require `tenantId`, EF queries filter by `TenantId`, loaded aggregates are verified against `request.TenantId`, `SaveAccessControlListHandler` binds `request.Id` to the authorized `(TenantId, Scope, ResourceType, ResourceId)`, and `IAuthorizableRequest` targets match the resource being authorized.
- Target pattern: Repository-enforced tenant scoping + explicit ownership guard helper (`Proposed: TenantOwnershipGuard`) in Application handlers + `tenantId`-scoped `GroupMembershipResolver.Expand`.
- Implementation strategy:
  1. In `SaveAccessControlListHandler`, when `request.Id` is supplied, verify `acl.TenantId`, `acl.Scope`, `acl.ResourceType`, and `acl.ResourceId` match the request (throwing `AuthorizationDeniedException` on mismatch).
  2. Update `IApprovalRepository`, `IWorkflowRepository`, and `IUserGroupRepository` ports and EF implementations so all read/list queries (`ListMembershipsAsync`, `GetEffectiveGroupMembershipsAsync`, `ListPendingForUserAsync`, `ListPendingForGroupAsync`, `ListInstancesByCorrelationAsync`, `Get*Async`) filter by `tenantId` (via join to `Groups`/`WorkflowInstances` where needed).
  3. Add explicit `entity.TenantId == request.TenantId` verification in every workflow, approval, user, and job handler.
  4. Fix `IAuthorizableRequest` target `ResourceType`/`ResourceId`/`Scope` on `StartWorkflowRequest` (`WorkflowDefinition`/`DefinitionId`), `RequestApprovalRequest` (`WorkflowInstance`/`InstanceId`), and `RecordCheckpointRequest` (`WorkflowInstance`/`InstanceId`), separating audit artifact metadata from authorization target if needed.
  5. Add `tenantId` parameter to `GroupMembershipResolver.Expand` and fix the inverted XML doc in `Group.cs`.
- Alternatives considered: Relying solely on EF Core global query filters (`HasQueryFilter`) tied to ambient `IActorContext`. Rejected as sole mechanism because background Hangfire jobs (`SlaCheckJobHandler`, `ApprovalExpiryJobHandler`, `OutboxDispatchJobHandler`) legitimately operate across all tenants without an HTTP actor context; explicit `tenantId` parameters on ports/queries are safer and clearer, with optional global filters only if carefully bypassed for system jobs.
- Trade-offs: Breaking changes to internal Core repository interface signatures (`IApprovalRepository`, `IWorkflowRepository`, `IUserGroupRepository`) requiring updates to `Infrastructure` implementations and `Application.Tests` fakes; zero external REST contract breaking changes.
- Expected benefit: Eliminates cross-tenant IDOR, cross-tenant ACL overwrite, and resource-level Deny bypasses.
- Effort estimate: L
- Estimate assumptions: Touches ~20 handler/repository files and corresponding unit/integration tests across `Core`, `Application`, and `Infrastructure`.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-002] Enforce shared assignee authorization across `ApproveTaskHandler`, `RejectTaskHandler`, and `DelegateApprovalHandler`
- Status: Planned
- Resolves Findings: `[F-003]`
- Priority and rationale: **P0 (High).** Any user with `Workflow.Approval.Decide` can currently bypass `ApproveTaskHandler`'s assignee restriction by rejecting or self-delegating another user's task.
- Architectural objective: Apply one consistent assignee-or-group-member authorization policy to all three approval decision handlers.
- Target pattern: Shared Application-layer policy service (`Proposed: ApprovalAssigneePolicy`) injected into `ApproveTaskHandler`, `RejectTaskHandler`, and `DelegateApprovalHandler`.
- Implementation strategy: Extract `EnsureMayDecide` from `ApproveTaskHandler` into `Proposed: ApprovalAssigneePolicy`, call it in `RejectTaskHandler` and `DelegateApprovalHandler` before mutating `ApprovalTask`, and update `ApprovalUseCaseTests` (including reversing the existing test that expects non-assignee delegation to succeed, unless an explicit `Workflow.Approval.Reassign` admin override is introduced).
- Alternatives considered: Duplicating `EnsureMayDecide` in each handler. Rejected to prevent future drift.
- Trade-offs: Changes existing behavior where non-assignees could delegate tasks; callers needing administrative reassignment would require an explicit permission/role decision.
- Expected benefit: Closes approval-gate privilege bypass across reject and delegate flows.
- Effort estimate: S
- Estimate assumptions: ~100 LOC across 4 files plus unit tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-003] Harden API authentication, Hangfire Dashboard authorization, and reverse-proxy header handling
- Status: Planned
- Resolves Findings: `[F-004, F-008, F-031]`
- Priority and rationale: **P0 (High).** Unguarded symmetric JWT keys in `Production`, cross-tenant Hangfire Dashboard access, OIDC role/scope claim mismatches, unvalidated `X-Correlation-Id`, and missing `UseForwardedHeaders()` directly threaten production security and multi-tenant isolation.
- Architectural objective: Fail fast on misconfigured auth, restrict symmetric JWT keys to Development, restrict `/hangfire` to platform operators with OIDC-compatible claim parsing, validate `X-Correlation-Id`, and configure forwarded headers for reverse-proxied deployments.
- Target pattern: Startup configuration validation (`IHostEnvironment.IsDevelopment()` guard) + `Proposed: PlatformOperatorPolicy` + `ForwardedHeadersMiddleware`.
- Implementation strategy:
  1. Pass `IHostEnvironment` into `AddWorkflowManagerApi`: forbid `Authentication:SigningKey` outside `IsDevelopment()`, fail fast at startup if neither `Authority` nor (dev-only) `SigningKey` is configured, and require `ValidateIssuer = true` and `ValidateAudience = true` in non-Development.
  2. Separate `/hangfire` authorization to a dedicated platform-operator claim/scope policy (e.g., `workflow.platform.admin` or configurable operator claim) instead of tenant `Administrator`, and fix `HasAdministratorRole` to inspect both `"role"` and `"roles"` claims and split space-delimited `"scope"` claims.
  3. Validate `X-Correlation-Id` in `ActorContextMiddleware` (treat whitespace/empty as absent, enforce max length <= 128 and safe printable ASCII subset `[A-Za-z0-9._-:]`, otherwise fall back to `TraceIdentifier` or reject).
  4. Register and apply `UseForwardedHeaders()` ahead of `UseHsts()`/`UseHttpsRedirection()`/`UseRateLimiter()` (configured via `ForwardedHeaders` options), and guard `UseHttpsRedirection()` when running HTTP-only behind TLS termination.
- Alternatives considered: Keeping `SigningKey` allowed in Production via a boolean opt-in flag. Rejected because symmetric HMAC keys shared across services/compose files are unnecessary when OIDC is the documented production auth model.
- Trade-offs: Local `docker-compose.yml` must explicitly set `ASPNETCORE_ENVIRONMENT=Development` when using `AUTHENTICATION_SIGNING_KEY` and `AUTHENTICATION_DEVELOPMENT_TOKEN`.
- Expected benefit: Prevents forged tokens in Production, eliminates cross-tenant job exposure on `/hangfire`, restores OIDC admin access, and ensures accurate client IP/scheme handling behind proxies.
- Effort estimate: M
- Estimate assumptions: ~180 LOC across `ApiServiceCollectionExtensions`, `ApiApplicationBuilderExtensions`, `ActorContextMiddleware`, `docker-compose.yml`, and API tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-004] Gate `UI.Web` `DevelopmentToken` to Development only and implement OIDC sign-in and token forwarding for Blazor Interactive Server
- Status: Planned
- Resolves Findings: `[F-005, F-006]`
- Priority and rationale: **P0 (High).** `UI.Web` currently allows a static `DevelopmentToken` to override real user auth in `Production`, while genuine OIDC deployments cannot sign in or forward access tokens to `Service.Api`.
- Architectural objective: Make `DevelopmentToken` strictly Development-only and lower precedence than an authenticated session, and wire working OIDC Authorization Code + PKCE sign-in, sign-out, and circuit-safe token forwarding.
- Target pattern: ASP.NET Core OIDC Cookie + `DefaultChallengeScheme = OpenIdConnect` + circuit-scoped token store (`Proposed: CircuitTokenProvider` populated during initial HTTP request / cookie authentication events, with refresh-token support) + `AuthorizeRouteView`.
- Implementation strategy:
  1. Inject `IHostEnvironment` into `BearerTokenHandler` and `LoginDisplay.razor`; ignore `Authentication:DevelopmentToken` unless `environment.IsDevelopment()`, and prefer authenticated user tokens over `DevelopmentToken`.
  2. In `UI.Web/Program.cs`, set `DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme` when OIDC is configured, map `/auth/login` and `/auth/logout` challenge/sign-out endpoints, and switch `Routes.razor` to `AuthorizeRouteView` with `[Authorize]` on portal pages when OIDC is enabled.
  3. Capture `access_token` (and `refresh_token`/`expires_at`) from `HttpContext.GetTokenAsync(...)` into a circuit-scoped service (or Blazor `PersistentComponentState`/cookie-backed token store) rather than reading `ClaimsPrincipal` via `IHttpContextAccessor` inside interactive circuits.
  4. Add Sign In / Sign Out controls in `LoginDisplay.razor`.
- Alternatives considered: Reading `HttpContext.GetTokenAsync` inside `BearerTokenHandler` via `IHttpContextAccessor`. Rejected because `HttpContext` is null or detached during Blazor Interactive Server WebSocket callbacks.
- Trade-offs: Requires careful circuit token lifecycle management and testing with a stub OIDC/cookie auth handler.
- Expected benefit: Restores secure, per-user OIDC authentication in `UI.Web` and removes the Production `DevelopmentToken` bypass.
- Effort estimate: M
- Estimate assumptions: ~200 LOC across `UI.Web/Program.cs`, `BearerTokenHandler`, `Proposed: CircuitTokenProvider`, `Routes.razor`, `LoginDisplay.razor`, and `UI.Web.Tests`.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-005] Enforce ACL authorization on SignalR `WorkflowHub` subscriptions/broadcasts and add WebSocket query-string JWT extraction
- Status: Planned
- Resolves Findings: `[F-007]`
- Priority and rationale: **P1 (High).** Currently any authenticated user in a tenant receives all workflow/approval/executive-alert events regardless of ACL Deny rules, and browser WebSocket clients cannot authenticate via `?access_token=`.
- Architectural objective: Authorize hub subscriptions against the Application ACL evaluator, route user-specific events to `user:{userId}` where appropriate, and enable standard SignalR WebSocket JWT authentication.
- Target pattern: Hub-level `IAclEvaluator` check in `WorkflowHub.SubscribeAsync` + `JwtBearerEvents.OnMessageReceived` for `/hubs/workflow`.
- Implementation strategy:
  1. Add `OnMessageReceived` in `AddJwtBearer` to extract `access_token` from `context.Request.Query["access_token"]` only when `context.HttpContext.Request.Path.StartsWithSegments(WorkflowHubContract.Path)`.
  2. In `WorkflowHub.SubscribeAsync`, evaluate `Workflow.Instance.Read` (at `Tenant` scope) via `IAclEvaluator` before joining `tenant:{tenantId}`; if denied, only join `user:{userId}` (or reject subscription with `HubException`).
  3. In `HubOutboxPublisher`, route assignee-targeted `ApprovalRequestedEvent` notifications to `user:{AssigneeUserId}` when a specific user is assigned, while retaining authorized tenant-group delivery for tenant-wide events.
  4. Apply rate limiting to the hub endpoint.
- Alternatives considered: Evaluating per-instance ACLs for every connected client on every broadcast. Rejected for initial remediation due to O(connections × DB) fan-out cost; tenant-read authorization at subscribe time plus user-targeted approval routing addresses the immediate ACL bypass cleanly.
- Trade-offs: Users without tenant-level `Workflow.Instance.Read` will not receive tenant-wide broadcasts (only user-targeted events); requires documenting the required permission for hub subscribers.
- Expected benefit: Prevents unauthorized tenant members from eavesdropping on real-time workflow events and enables standard browser/mobile WebSocket connections.
- Effort estimate: M
- Estimate assumptions: ~150 LOC across `WorkflowHub.cs`, `HubOutboxPublisher.cs`, `ApiServiceCollectionExtensions.cs`, and `HubSubscriptionTests.cs`.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-006] Fix `PermissionEvaluator` inheritance/tenant rules and replace tenant-wide ACL scan with true parent-scope chain traversal in `AclRepository`
- Status: Planned
- Resolves Findings: `[F-009, F-038]`
- Priority and rationale: **P1 (High).** Fixes both correctness/security flaws (empty `TenantId` bypass, broken `domainChain` `Explicit` inheritance, foreign-tenant child halting walk, skipped intermediate parent scopes) and the most severe per-request performance risk (full tenant ACL scan on every API call).
- Architectural objective: Fail closed on empty `TenantId`, evaluate inheritance per `(Scope, ResourceType, ResourceId)` level, walk the full `ParentAclId` / platform scope hierarchy in SQL, allow updating `Inheritance`/`ParentAclId`, and validate permission keys against `PermissionRegistry`.
- Target pattern: Level-keyed inheritance walk in `PermissionEvaluator` + targeted SQL/recursive-CTE or bounded parent-chain query in `AclRepository` + `PermissionRegistry` validation in `SaveAccessControlListHandler`.
- Implementation strategy:
  1. In `PermissionEvaluator`, fail closed (`PermissionDecision.Deny`) if `string.IsNullOrWhiteSpace(request.TenantId)`, validate `request.PermissionKey` is non-null, group `ApplyInheritance` by `(acl.Scope, acl.ResourceType, acl.ResourceId)`, and distinguish "no matching-tenant ACL at this level" (continue) from "matching-tenant ACL with `Explicit` inheritance" (stop).
  2. In `AclRepository.GetScopeChainAsync`, query only the target `(TenantId, ResourceType, ResourceId)` ACL, follow `ParentAclId` (with cycle guard / max depth) or resolve known parent scopes (`ApprovalTask` -> `WorkflowInstance` -> `WorkflowDefinition` -> `Tenant`), and fetch only those matching ACLs + Entries in SQL rather than loading the entire tenant's ACL table.
  3. Add `UpdateInheritance(InheritanceMode, Guid?)` on `AccessControlList`, call it in `SaveAccessControlListHandler`, guard `ReplaceEntries` against null elements and self-passing, and validate entry `PermissionKey` values against `PermissionRegistry`.
- Alternatives considered: Keeping in-memory tenant-wide caching of all ACLs. Rejected because cache invalidation across multi-node replicas adds complexity while a targeted indexed SQL lookup (typically 1–4 rows) is fast and strongly consistent.
- Trade-offs: Existing callers saving custom unregistered permission keys must register them via `IPermissionProvider` first (matching spec §5).
- Expected benefit: Restores spec §4.3 hierarchical ACL enforcement, closes empty-tenant/domain-chain bypasses, and eliminates per-request full-tenant ACL scans.
- Effort estimate: L
- Estimate assumptions: ~250–300 LOC across `Core/Security`, `Application/Security`, `Infrastructure/Persistence/Repositories/AclRepository.cs`, and unit/integration tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-007] Tenant-scope Elsa workflow definition lookup/identity and replace node-local filesystem lock with PostgreSQL distributed locks
- Status: Planned
- Resolves Findings: `[F-011, F-012]`
- Priority and rationale: **P1 (High).** Prevents cross-tenant workflow execution collisions in Elsa and enables safe horizontal scaling across multiple API replicas.
- Architectural objective: Isolate Elsa definitions per `(TenantId, Key, Version)` with deterministic server-owned `Identity` fields, and back Elsa's `DistributedLockProvider` with PostgreSQL advisory locks.
- Target pattern: Composite tenant-scoped Elsa `DefinitionId` (e.g., `"{TenantId}:{Key}"`) + `DistributedLock.Postgres` (`PostgresDistributedSynchronizationProvider`, `Proposed` package addition).
- Implementation strategy:
  1. In `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync`, derive Elsa `DefinitionId` deterministically from `definition.TenantId` and `definition.Key`, set `Identity.Id = $"{definition.TenantId}:{definition.Key}:v{definition.Version}"`, and overwrite `Identity.TenantId = definition.TenantId` (never trusting payload `Identity`). Query Elsa using the tenant-scoped `DefinitionId` and `Version`.
  2. Replace `DistributedLock.Filesystem` (`FileDistributedSynchronizationProvider`) in `EngineServiceCollectionExtensions` with a PostgreSQL-backed distributed lock provider (`Proposed: DistributedLock.Postgres` using `connectionString`) with a configurable fallback only for non-Postgres tests if needed.
- Alternatives considered: Enabling Elsa's built-in multi-tenancy module. Rejected as higher risk on Elsa 3.5.3 because `Service.Api` resolves tenants per-request via custom JWT claims rather than Elsa's tenant pipeline; deterministic tenant-prefixed `DefinitionId` + `Identity.TenantId` guarantees isolation with minimal Elsa coupling.
- Trade-offs: Adding `DistributedLock.Postgres` introduces one new NuGet package (requires explicit approval/restore during implementation); existing unprefixed Elsa definitions in dev databases would need re-publishing or migration.
- Expected benefit: Eliminates cross-tenant Elsa definition collisions, fixes v2 `Identity.Id` PK collisions, and enables safe multi-replica Elsa execution.
- Effort estimate: M
- Estimate assumptions: ~120 LOC plus `Directory.Packages.props` pin and multi-tenant Elsa integration tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-008] Implement explicit transaction management in `UnitOfWork`, clear `RequestCompensation` on commit, and add concurrency/saga safeguards
- Status: Planned
- Resolves Findings: `[F-013, F-025, F-027]`
- Priority and rationale: **P1 (High).** Fixes silent partial commits on `FlushAsync`, stale compensation cancelling committed workflows, missing optimistic concurrency on `ApprovalTask`, `.AsNoTracking()` overwrite races, and Elsa definition materialization races.
- Architectural objective: Ensure `FlushAsync` runs inside an explicit rollbackable `IDbContextTransaction`, clear `RequestCompensation` after commit (executing in LIFO order on failure), enforce optimistic concurrency on `ApprovalTaskEntity` and detached `WorkflowInstance` updates, and avoid holding DB locks across external AI calls.
- Target pattern: Explicit `IDbContextTransaction` in `UnitOfWork` + LIFO `RequestCompensation.Clear()` + `RowVersion` on `ApprovalTaskEntity` & `WorkflowInstance` + idempotent duplicate-key handling in `EnsureDefinitionAsync`.
- Implementation strategy:
  1. Update `UnitOfWork` to begin an `IDbContextTransaction` on `FlushAsync` (if none active), commit it in `CommitAsync`, and roll back on dispose/failure.
  2. In `UnitOfWorkBehavior`, call `compensation.Clear()` immediately after `CommitAsync` succeeds; in `RequestCompensation.RunAsync`, iterate compensations in reverse (LIFO) order.
  3. Move `aiManager.EvaluateAsync` in `AdvanceWorkflowStepHandler` before `FlushAsync` (or validate preconditions first without opening a DB transaction across the HTTP call), and add pre-engine flush/concurrency checks in `ApproveTaskHandler` and `ResumeWorkflowHandler`.
  4. Add `RowVersion` (`IsRowVersion()`) to `ApprovalTaskEntity` (with EF migration) and carry `RowVersion` on `WorkflowInstance` so `SaveInstanceAsync` sets `OriginalValue` even when loaded via `.AsNoTracking()`.
  5. Handle concurrent duplicate-insert conflicts in `ElsaWorkflowEngineAdapter.EnsureDefinitionAsync` by re-querying on unique constraint violation.
- Alternatives considered: Moving all Elsa + Postgres operations into a full 2PC/XA distributed transaction. Rejected as unsupported across Npgsql/Elsa internals; explicit Postgres transaction + LIFO compensation + concurrency tokens is the pragmatic, maintainable pattern.
- Trade-offs: Adds an EF Core migration for `approval_tasks.row_version`; requires testing concurrency conflicts on `ApprovalTask` and `ListOverdueAsync`.
- Expected benefit: Eliminates partial-commit corruption, accidental cancellation of committed workflows, and concurrent approval/SLA overwrites.
- Effort estimate: M
- Estimate assumptions: ~220 LOC across `UnitOfWork`, `UnitOfWorkBehavior`, `RequestCompensation`, `AdvanceWorkflowStep`, `ApproveTask`, `ResumeWorkflow`, `WorkflowConfigurations`, `ApprovalRepository`, `WorkflowRepository`, `ElsaWorkflowEngineAdapter`, plus migration and tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-009] Harden `OutboxDispatcher` with row locking, dead-lettering, error truncation, and per-item batch job isolation
- Status: Planned
- Resolves Findings: `[F-014, F-015]`
- Priority and rationale: **P1 (High).** Prevents duplicate event broadcasts across workers, permanent outbox head-of-line starvation, batch rollback on >2048-char error messages, and engine/DB split-brain in `ApprovalExpiryJobHandler`.
- Architectural objective: Make outbox dispatch concurrency-safe, poison-message-resilient, and cancellation-aware; commit `ApprovalExpiryJobHandler` and `SlaCheckJobHandler` items independently with bounded `batchSize`.
- Target pattern: PostgreSQL `FOR UPDATE SKIP LOCKED` claim inside a transaction + `MaxAttempts` dead-letter transition (`Status = "Failed"`) + per-item transaction boundary in batch job handlers.
- Implementation strategy:
  1. In `OutboxDispatcher.DispatchPendingAsync`, claim a bounded batch inside a transaction using raw SQL `SELECT ... FROM workflow_mgr.outbox_messages WHERE status = 'Pending' ORDER BY occurred_at_utc LIMIT @batch FOR UPDATE SKIP LOCKED` (or atomic lease column).
  2. Cap `batchSize` (e.g., max `500`) in `OutboxDispatchJobHandler`, `ApprovalExpiryJobHandler`, and `SlaCheckJobHandler`.
  3. On publish failure, rethrow `OperationCanceledException`, truncate `LastError` to `<= 2048` chars, and transition to `Status = "Failed"` once `Attempts >= maxAttempts` (e.g., `5`).
  4. In `ApprovalExpiryJobHandler` and `SlaCheckJobHandler`, commit (and isolate failures) per item—persisting the platform expiration/alert before cancelling Elsa, or isolating each item's `try/catch` + `CommitAsync` so one failure does not roll back earlier items.
- Alternatives considered: Using Hangfire `[DisableConcurrentExecution]` alone. Rejected because `PlatformJobFilterProvider` strips filters and SQL `FOR UPDATE SKIP LOCKED` protects against manual/direct invocations as well as multi-node workers.
- Trade-offs: Per-item commits in batch jobs issue more small DB transactions than one bulk commit, trading minor throughput for strict failure isolation and eliminating split-brain.
- Expected benefit: Eliminates duplicate outbox delivery, head-of-line blocking, and batch-level split-brain between Elsa and PostgreSQL.
- Effort estimate: M
- Estimate assumptions: ~180 LOC across `OutboxDispatcher`, `OutboxDispatchJobHandler`, `ApprovalExpiryJobHandler`, `SlaCheckJobHandler`, and tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-010] Complete `SyncUserIdentityHandler` and fix `AuditEvent` identity restoration and `AuditBehavior` denial fault-isolation
- Status: Planned
- Resolves Findings: `[F-016, F-026]`
- Priority and rationale: **P1 (High).** Currently `SubjectType.SystemRole` ACLs never work for synced users, stale group memberships are never revoked, audit reads fabricate new `EventId`s, and audit DB outages convert 403 denials into 500s.
- Architectural objective: Persist `RoleIds` and reconcile group/role memberships atomically in `SyncUserIdentityHandler` (with single group fetch and auditing), restore persisted `AuditEvent.EventId`, and isolate audit write failures on `AuthorizationDeniedException`.
- Target pattern: Complete aggregate/repository reconciliation + `AuditEvent.Restore(...)` factory + fault-tolerant audit logging.
- Implementation strategy:
  1. Extend `IUserGroupRepository` with role assignment persistence and membership replacement (`ReplaceUserGroupsAsync` / `ReplaceUserRolesAsync`), fetch `ListGroupsAsync(request.TenantId)` once outside the loop, persist `RoleIds`, prune removed groups/roles, and implement `IAuditableRequest` on `SyncUserIdentityRequest`.
  2. Add `AuditEvent.Restore(Guid eventId, ...)` in `Core` and call it in `AuditMappings.ToDomain`.
  3. Wrap `WriteAsync` inside `catch (AuthorizationDeniedException)` in `AuditBehavior` with a `try/catch` (logging a warning on audit failure) so the original `AuthorizationDeniedException` is always rethrown, and correct `UnitOfWorkBehavior`'s misleading XML doc comment.
- Alternatives considered: Keeping additive-only group sync. Rejected because revoked IdP groups must lose permissions promptly.
- Trade-offs: Syncing a user with an empty `GroupIds`/`RoleIds` list will remove prior memberships; callers must send the authoritative IdP claim set (already how `UserGroupEndpoints.Sync` works).
- Expected benefit: Activates role-based ACLs, enforces group revocation, preserves audit record identity, and stops audit outages from masking 403s.
- Effort estimate: M
- Estimate assumptions: ~180 LOC across `Core/Auditing`, `Application/Security`, `Application/Behaviors`, `Infrastructure/Persistence`, and tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-011] Replace `LogRedaction` with recursive Serilog `IDestructuringPolicy` + scalar masking, and tighten `ExceptionHandlingMiddleware`
- Status: Planned
- Resolves Findings: `[F-017, F-030]`
- Priority and rationale: **P1 (High).** Closes plaintext secret leakage in structured logs and internal diagnostic leakage via `InvalidOperationException` -> 409 responses.
- Architectural objective: Redact sensitive keys recursively across POCOs, records, string/object dictionaries, and scalar log properties; map only explicit domain exceptions to client-visible 4xx messages and guard `Response.HasStarted`.
- Target pattern: Serilog `IDestructuringPolicy` + `ILogEventEnricher` (`Proposed: SensitiveDataRedactionPolicy`, `Proposed: SensitivePropertyEnricher`) + explicit domain exception hierarchy (`Proposed: ResourceNotFoundException`, `Proposed: DomainConflictException`).
- Implementation strategy:
  1. Implement a recursive Serilog `IDestructuringPolicy` and scalar property `ILogEventEnricher` covering an expanded sensitive-key set (including `client_secret`, `api_key`, `bearer`, `connectionstring`, `authorization`, `password`, `token`, `secret`, `signingkey`), and add end-to-end Serilog pipeline tests.
  2. In `ExceptionHandlingMiddleware`, check `if (context.Response.HasStarted) throw;` before writing; map explicit domain not-found/conflict exceptions to 404/409 while mapping unexpected `InvalidOperationException` to generic 500 `ApiError` without leaking `exception.Message`.
- Alternatives considered: Regex-redacting formatted log strings at the sink. Rejected as brittle and insufficient for structured JSON properties written to PostgreSQL.
- Trade-offs: Handlers currently throwing raw `InvalidOperationException` for not-found/conflict conditions must be updated to throw explicit domain exceptions (coordinated with `R-019`).
- Expected benefit: Prevents credential leakage in PostgreSQL/console logs and stops internal EF/DI messages from leaking to API clients.
- Effort estimate: M
- Estimate assumptions: ~200 LOC across `Observability`, `ExceptionHandlingMiddleware`, domain exceptions, and tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-012] Configure `AiManagerClient` base URL, authentication, timeouts, HTTP resilience, and `JsonException` handling
- Status: Planned
- Resolves Findings: `[F-018]`
- Priority and rationale: **P1 (High).** Currently AI Manager integration cannot target a configured URL or authenticate in containerized/production deployments and lacks resilience against timeouts or malformed responses.
- Architectural objective: Bind AI Manager endpoint, timeout, and bearer/service-key auth from configuration (`AiManager:*`), add bounded retry/timeout policy, and handle non-JSON/malformed responses safely.
- Target pattern: Options-bound typed `HttpClient` (`Proposed: AiManagerOptions`) + auth `DelegatingHandler` + bounded timeout/retry.
- Implementation strategy:
  1. Bind `AiManager:BaseAddress`, `AiManager:TimeoutSeconds` (default 15–30s), and `AiManager:ApiKey` (or bearer token provider) in `ApiServiceCollectionExtensions` and pass to `AddWorkflowManagerInfrastructure`; expose `AI_MANAGER_BASE_URL` in `.env.example` and `docker-compose.yml`.
  2. Configure `HttpClient.Timeout` and attach an auth handler when configured.
  3. In `AiManagerClient.EvaluateAsync`, catch `JsonException` and `NotSupportedException`, return sanitized `AiEvaluationResult.Failed(...)` without exposing internal hostnames/stack details, and log full diagnostics server-side.
- Alternatives considered: Adding Polly/`Microsoft.Extensions.Http.Resilience` immediately vs built-in bounded timeout + simple idempotent retry. Use bounded `HttpClient.Timeout` and safe error handling first without requiring new packages; add standard resilience package if approved.
- Trade-offs: Needs configuration values in deployment environments that enable AI steps.
- Expected benefit: Makes Platform 1 -> Platform 2 integration deployable, authenticated, and resilient.
- Effort estimate: M
- Estimate assumptions: ~130 LOC across `AiManagerClient`, `InfrastructureServiceCollectionExtensions`, `ApiServiceCollectionExtensions`, `.env.example`, and `AiManagerClientTests`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-013] Harden `UI.Web` `WorkflowHubConnection`, `Admin.razor` ACL editor, `WorkflowManagerClient` error parsing, and Blazor circuit error boundaries
- Status: Planned
- Resolves Findings: `[F-019, F-020, F-035]`
- Priority and rationale: **P1 (High).** Fixes real-time update loss/crashes, silent ACL inheritance corruption, bulk deletion of unsaved ACL entries, and Blazor circuit crashes on network/gateway errors.
- Architectural objective: Make `WorkflowHubConnection` reconnect-safe, thread-safe, and layout-initialized; preserve/expose `InheritanceMode` and fix `Remove()` in `Admin.razor`; handle non-JSON responses in `WorkflowManagerClient` and non-`ApiException` errors in UI pages.
- Target pattern: Reconnect handler + lock/immutable snapshot for `Events` + `MainLayout` hub lifecycle + resilient error boundary helper.
- Implementation strategy:
  1. In `WorkflowHubConnection`, wire `connection.Reconnected += _ => SubscribeAsync(...)`, only assign `_connection` after `StartAsync` succeeds (disposing on failure), guard `Events` access via lock + immutable snapshot (`IReadOnlyList<WorkflowEvent>`), wrap `WorkflowEventReader.Read` in `try/catch`, and start the hub from `MainLayout.razor` (or a shared circuit initializer).
  2. In `Admin.razor`, bind an `InheritanceMode` toggle initialized from `_list?.InheritFromParent`, assign a client-side tracking reference or `Guid` to unsaved entries so `Remove(entry)` deletes only the clicked item, and surface `ApiException` on ACL chain load instead of swallowing it.
  3. In `WorkflowManagerClient.BuildExceptionAsync`, catch `NotSupportedException` alongside `JsonException` (and check JSON media type) so non-JSON errors always throw `ApiException`.
  4. In `Definitions.razor`, `Instances.razor`, `Approvals.razor`, and `Admin.razor`, catch `HttpRequestException`, `TaskCanceledException`, and invalid `Guid.TryParse`, remove the duplicate `_message` `MudAlert` in `Instances.razor`, and trim/check whitespace in `Definitions.razor`.
- Alternatives considered: Leaving hub startup on `Home.razor` only. Rejected because deep links to `/approvals` or `/instances` are primary user entry points.
- Trade-offs: None significant.
- Expected benefit: Reliable live updates across reconnects/subpages, safe ACL editing, and resilient Blazor circuits.
- Effort estimate: M
- Estimate assumptions: ~220 LOC across `WorkflowHubConnection`, `Admin.razor`, `Instances.razor`, `Definitions.razor`, `Approvals.razor`, `WorkflowManagerClient`, plus bUnit and contract tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-014] Repair `ArchitectureTests.cs` NetArchTest assertions, reset mutable `FakeAiManagerClient`, and harden integration/API test isolation
- Status: Planned
- Resolves Findings: `[F-021, F-022, F-036, F-042]`
- Priority and rationale: **P1 (High).** Restores real Clean Architecture enforcement, eliminates order-dependent API test failures, and improves reliability and honesty of the test suites.
- Architectural objective: Make all NetArchTest rules actually assert `.IsSuccessful`, ensure every test is order-independent and isolated, skip API tests cleanly when Postgres is unavailable, and remove dead test scaffolding.
- Target pattern: Explicit `Assert.True(result.IsSuccessful, ...)` + per-test fixture reset + `[PostgresFact]` in `Service.Api.Tests` + deterministic job invocation.
- Implementation strategy:
  1. In `ArchitectureTests.cs`, call `.GetResult()` and assert `.IsSuccessful` (with failing type names) on every NetArchTest rule, and add `"Microsoft.AspNetCore"` to `AssertNoAssemblyReference` for `Core` and `Application`.
  2. Reset `FakeAiManagerClient.Answer` and `Requests` in `AiEvaluationStepTests.InitializeAsync` (or `ApiFactory.ResetStateAsync`).
  3. Add `[PostgresFact]` (matching `Infrastructure.Tests`) to `Service.Api.Tests`, fix `EngineHost` to avoid disposing DI-scoped DbContexts and call `TestDatabase.EnsureReady()`, restore `JobActivator.Current` in `try/finally` (or pass `BackgroundJobServerOptions.Activator`), truncate Elsa/Hangfire tables or isolate recurring jobs cleanly, replace wall-clock Hangfire waits in `CancelWorkflowTests` with direct `outbox.dispatch` invocation, seed `tenant-other` data in `ApiSmokeTests` tenant-isolation test, and fix `PermissionEvaluatorTests.Parent_scope_is_ignored_when_the_child_does_not_inherit` to test leaf-Allow + parent-Deny.
  4. Restrict `TestDatabase.EnsureReady()` catch to SQLSTATE `42P04`, delete `UnitTest1.cs` and unused `Hangfire.MemoryStorage`/`TestLogProvider`, fix the misnamed test, and dispose `HubConnection`/`HttpClient` in tests.
- Alternatives considered: Keeping `[Fact]` in `Service.Api.Tests`. Rejected because `Infrastructure.Tests` already establishes the `[PostgresFact]` convention and `AGENTS.md` documents skipping when Postgres is unreachable.
- Trade-offs: None.
- Expected benefit: Restores architectural safety net, eliminates flaky/order-dependent failures, and removes false-positive security tests.
- Effort estimate: M
- Estimate assumptions: ~250 LOC across test projects only; zero production code risk.
- Implementation risk: Low
- Deferral reason: N/A

### [R-015] Tighten `WorkflowInstance` and `ApprovalTask` domain state-machine invariants and metadata propagation
- Status: Planned
- Resolves Findings: `[F-023]`
- Priority and rationale: **P2 (Medium).** Prevents out-of-order lifecycle transitions, whitespace engine-reason crashes, missing approval event metadata, and delegation of expired tasks.
- Architectural objective: Enforce strict operation-specific source states, deadline checks, terminal timestamps, and non-empty `TenantId`/`CorrelationId` on `ApprovalDecidedEvent`.
- Target pattern: Rich domain invariants in `WorkflowInstance`, `ApprovalTask`, and `WorkflowDefinition`.
- Implementation strategy:
  1. Require `Status == WorkflowStatus.Draft` in `Start()`, `Status is Suspended or WaitingForApproval` in `Resume()`, and `Status == WorkflowStatus.Running` in `AdvanceTo()` and `RecordCheckpoint()`.
  2. In `ApplyEngineOutcome`, check `string.IsNullOrWhiteSpace(outcome.Reason)` before falling back to the default failure message.
  3. Set `CompletedAtUtc` in `Cancel()`, verify `definition.IsActive` in `WorkflowInstance.Create`, verify `approvalTask.Status == ApprovalStatus.Pending` in `RequestApproval`, and reject `serviceLevel <= TimeSpan.Zero` in `WorkflowDefinition.Create`.
  4. Pass/store `TenantId` and `CorrelationId` on `ApprovalTask` (or pass to `Approve`/`Reject`/`Expire`) so `ApprovalDecidedEvent` carries non-empty metadata; enforce expiry check in `Delegate()` and deadline check in `Expire()`.
- Alternatives considered: Validating these invariants only in Application handlers. Rejected because Core aggregates own lifecycle invariants and must remain valid regardless of caller.
- Trade-offs: May require updating existing unit tests that call `AdvanceTo` or `Delegate` in invalid states.
- Expected benefit: Stronger domain correctness and complete metadata on approval domain events.
- Effort estimate: M
- Estimate assumptions: ~180 LOC across `Core/Workflows` and `Core.Tests` / `Application.Tests`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-016] Fix Hangfire scheduler validation, recurring job cancellation, and graceful shutdown `CancellationToken` propagation
- Status: Planned
- Resolves Findings: `[F-028]`
- Priority and rationale: **P2 (Medium).** Restores immediate one-off job scheduling, recurring job cancellation, and cooperative cancellation during host shutdown.
- Architectural objective: Align `ScheduleJobRequest` validation with its handler, support recurring job IDs in `CancelAsync`, and propagate Hangfire's `CancellationToken` into `WorkflowJob.Execute`.
- Target pattern: Consistent whitespace checks + ID-type dispatch in `CancelAsync` + Hangfire `CancellationToken` injection.
- Implementation strategy:
  1. In `ScheduleJobRequest.Validate()`, allow both `Delay == null` and `CronExpression == null/whitespace` (enqueuing immediately), reject negative `Delay` and empty `TenantId`, and in `ScheduleJobHandler` check `!string.IsNullOrWhiteSpace(request.CronExpression)`.
  2. In `HangfireBackgroundJobScheduler.CancelAsync`, branch on `!long.TryParse(jobId, out _)` to call `recurringJobManager.RemoveIfExists(jobId)` (matching `GetStatusAsync`).
  3. Add `CancellationToken cancellationToken` parameter to `WorkflowJob.Execute` (passing `CancellationToken.None` in `CreateJob` so Hangfire substitutes its shutdown token at runtime) and forward it to `dispatcher.ExecuteAsync`.
- Alternatives considered: Separating `EnqueueJobRequest` from `ScheduleJobRequest`. Rejected to preserve existing API contract.
- Trade-offs: None.
- Expected benefit: Reliable job scheduling, cancellation, and graceful worker shutdown.
- Effort estimate: S
- Estimate assumptions: ~80 LOC across 3 files plus tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-017] Add DB-side pagination, bounds validation, query-parameter defaults, and missing composite indexes
- Status: Planned
- Resolves Findings: `[F-029]`
- Priority and rationale: **P2 (Medium).** Eliminates unbounded memory/DB scans, integer overflow in pagination, negative `OFFSET` errors, and empty-body 400 responses.
- Architectural objective: Push pagination and bounds validation (`pageNumber >= 1`, `1 <= pageSize <= 200`) to PostgreSQL across all list queries, add missing composite indexes, and default required Minimal API query parameters.
- Target pattern: Repository-level `PageRequest` / SQL `OFFSET`/`LIMIT` + EF composite indexes + `PageRequest` normalization.
- Implementation strategy:
  1. Push `ListWorkflowDefinitionsAsync` pagination into EF SQL (selecting/ordering before `.Skip().Take()` using `long`-safe arithmetic), and add pagination parameters + DB-side paging to `ListPendingApprovals`, `ListGroups`, `ListWorkflowInstances`, `GetWorkflowHistory`, and mobile approval endpoints (replacing the N+1 group loop in `ListPendingApprovalsHandler` with a single SQL `Contains` query).
  2. Clamp/validate `pageNumber >= 1` and `pageSize` (1..200) in `AuditReader`, `AiInvocationReader`, and API endpoints; add defaults for `AclEndpoints` (`scope`) and `WorkflowInstanceEndpoints` (`correlationId`) so validation returns structured `ApiError`.
  3. Add EF Core composite indexes on `outbox_messages(TenantId, MessageType, OccurredAtUtc)` and `approval_tasks(Status, ExpiresAtUtc)` with a migration.
- Alternatives considered: Keeping unpaginated endpoints for backwards compatibility. Adding optional `pageNumber`/`pageSize` query parameters with sensible defaults preserves backwards compatibility for existing callers while bounding maximum payload size.
- Trade-offs: Adds an EF migration for the two composite indexes.
- Expected benefit: Predictable latency and memory usage as workflow/audit volume scales, and consistent `ApiError` responses.
- Effort estimate: L
- Estimate assumptions: ~280 LOC across Core ports, Application queries, Infrastructure repositories/configurations, API endpoints, EF migration, and tests.
- Implementation risk: Medium
- Deferral reason: N/A

### [R-018] Coordinate startup migrations with advisory locks, retry recurring job registration, fix container healthchecks/hardening, OTel/Serilog setup, and CI pipeline
- Status: Planned
- Resolves Findings: `[F-032, F-033, F-034, F-041]`
- Priority and rationale: **P2 (Medium).** Hardens production deployment, multi-replica rollouts, container health probing, observability, and pre-merge CI verification.
- Architectural objective: Make startup migrations multi-replica safe, retry recurring job registration via an `IHostedService`, fix container healthchecks and `.dockerignore`, configure OTel `service.name` + Serilog flush, and expand CI.
- Target pattern: PostgreSQL advisory lock around `DatabaseMigrator` + `Proposed: PlatformJobsRegistrationHostedService` + HTTP health probe + OTel `ConfigureResource`.
- Implementation strategy:
  1. Acquire a PostgreSQL advisory lock (`pg_advisory_lock`) in `DatabaseMigrator` around EF + Elsa migrations.
  2. Move recurring job scheduling from `Program.cs` into a `BackgroundService` (`Proposed: PlatformJobsRegistrationHostedService`) with bounded exponential backoff retry.
  3. Fix `Service.Api/Dockerfile` `HEALTHCHECK` to probe `http://localhost:8080/health/ready` (or `/health`), pin base image tags/digests, add `.env` to `.dockerignore`, remove unused `WorkflowManager__BaseAddress` from `api` in `docker-compose.yml`, and set `depends_on: api: condition: service_healthy` for `ui`.
  4. In `ObservabilitySetup`, call `.ConfigureResource(r => r.AddService(serviceName))`, avoid doubling `/v1/traces` or `/v1/metrics` if already present in `OtlpEndpoint`, and flush Serilog on host shutdown (`Log.CloseAndFlush()`).
  5. Update `.github/workflows/ci.yml` to pin action SHAs, trigger `pull_request` on `master`/`main` as well as `develop`, and add Docker build + Postgres init-script verification jobs.
- Alternatives considered: Removing `Database:ApplyMigrations` entirely in favor of external migration jobs. Keeping it opt-in (default `false`) with a PostgreSQL advisory lock supports both local Compose stacks and multi-replica deployments safely.
- Trade-offs: `aspnet:10.0` runtime images may not include `curl`; healthcheck can use a tiny built-in `--healthcheck` CLI mode in `Service.Api` or `wget`/chiseled-compatible probe.
- Expected benefit: Safe multi-replica rollouts, accurate container health signaling, proper OTel service naming, and stronger CI gating.
- Effort estimate: M
- Estimate assumptions: ~200 LOC across `DatabaseMigrator`, `Service.Api/Program.cs`, `ObservabilitySetup`, Dockerfiles, `.dockerignore`, `docker-compose.yml`, and `ci.yml`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-019] Align documentation and clean up dead code, unused packages, and repository/API hygiene
- Status: Planned
- Resolves Findings: `[F-037, F-039, F-040]`
- Priority and rationale: **P3 (Low).** Removes dead code, fixes misleading mobile/spec docs, eliminates subtle repo/scheduler bugs (`ProcessingState`, `.Local` lookups, `SELECT 1` health probe), and tightens API/contract hygiene.
- Architectural objective: Remove leftover scaffolding, align `docs/mobile-integration.md` and route references with implemented contracts, and apply consistent repository/endpoint/UI hygiene.
- Target pattern: Incremental cleanup and documentation alignment.
- Implementation strategy:
  1. Update `docs/mobile-integration.md` to document `POST /hubs/workflow/negotiate?negotiateVersion=1` and SignalR `SubscribeAsync`; note implemented `/api/v1/workflow-definitions` and `/api/v1/workflow-instances` routes in spec §3.
  2. Delete stray root `Program.cs`, empty `WorkflowJobEntryPoint.cs`, dead `NavMenu.razor*`, and unused `OpenIdConnect`/`OpenApi` refs from `Service.Api.csproj`; remove duplicate `JobStorage` registration and redundant `WorkflowJobPayload.Serialize` call; map `ProcessingState` in `HangfireBackgroundJobScheduler.MapState`.
  3. Add `SELECT 1` to `PostgresHealthCheck`; add `.Local` lookup to `ApprovalRepository`/`AclRepository`/`UserGroupRepository`; inject `IClock` in `OutboxDispatcher`; remove unused `using System.Text.Json;` in `OutboxWriter`; check duplicate key in `CreateWorkflowDefinitionHandler`; introduce `ICommandRequest` marker so `UnitOfWorkBehavior` skips `CommitAsync` on read queries; guard `context["stepKey"]` in `ElsaWorkflowEngineAdapter`; add `ExecutiveAlertRaisedEvent` to `Home.razor` and `ValueKind` checks to `WorkflowEventReader`; remove hardcoded fallback password from `DesignTimeDbContextFactory` (require env var).
- Alternatives considered: Rewriting all endpoints to add duplicate wrapper DTOs for every single request. Keep endpoint DTO alignment scoped to removing direct `Application` type exposure on the 4 affected endpoints (`ApprovalEndpoints`, `JobEndpoints`, `WorkflowDefinitionEndpoints`) without breaking wire JSON shapes.
- Trade-offs: `DesignTimeDbContextFactory` will require `ConnectionStrings__WorkflowManager` env var when running `dotnet ef` locally (documented in `AGENTS.md`).
- Expected benefit: Cleaner, more maintainable codebase and accurate integration documentation.
- Effort estimate: M
- Estimate assumptions: ~200 LOC of small, localized edits and deletions.
- Implementation risk: Low
- Deferral reason: N/A

### [R-020] Implement unbuilt specification §3 management features (`StepExecution`, `CancelJob` API, and User/Group CRUD APIs)
- Status: Deferred
- Resolves Findings: `[F-037]`
- Priority and rationale: **Deferred.** These are missing feature capabilities from the original technical specification rather than defects in existing implemented behavior.
- Architectural objective: Expose `CancelJob` REST endpoint, full User/Group/Membership CRUD endpoints, and `StepExecution` persistence if required by upper domain systems.
- Target pattern: Standard Application request/handler + Minimal API endpoint + `Client.Contracts` DTOs.
- Implementation strategy: Defer until P0/P1 security and reliability remediations (`R-001`–`R-014`) are complete and product stakeholders confirm which of `StepExecution`, `CancelJob`, and group CRUD are still required.
- Alternatives considered: Implementing all three immediately during hardening. Rejected to avoid expanding attack surface and schema complexity before closing critical multi-tenant and transactional defects.
- Trade-offs: Upper domain systems cannot manage groups or cancel jobs via REST until scheduled in a future feature sprint.
- Expected benefit: Preserves focus on production readiness and security hardening.
- Effort estimate: L
- Estimate assumptions: Multi-day feature work spanning `Core`, `Application`, `Infrastructure`, `Service.Api`, `Client.Contracts`, and `UI.Web`.
- Implementation risk: Medium
- Deferral reason: New feature scope from spec §3; should be prioritized by product stakeholders after P0/P1 security and reliability hardening is complete.

---

## 2. Quick Wins

Recommendations deliverable in under 0.5–1 engineering day with high immediate risk reduction:
- **`R-002` (S):** Shared assignee authorization across `ApproveTaskHandler`, `RejectTaskHandler`, and `DelegateApprovalHandler` (`[F-003]`).
- **`R-016` (S):** Fix `ScheduleJobRequest` validation, recurring job `CancelAsync`, and `WorkflowJob.Execute` `CancellationToken` propagation (`[F-028]`).
- **`R-014` (targeted slice of M):** Fix `ArchitectureTests.cs` NetArchTest `.GetResult()` assertions (`[F-021]`) and reset `FakeAiManagerClient` (`[F-022]`) — under 2 hours.
- **`R-013` (targeted slice of M):** Fix `Admin.razor` `InheritanceMode` hardcoding and `Remove()` `Guid.Empty` bug (`[F-020]`) — under 2 hours.

---

## 3. Foundational / Architectural Changes

Recommendations requiring cross-layer coordination or schema/contract changes:
- **`R-001` (L):** End-to-end multi-tenant ownership enforcement across Core repository ports, Application handlers, and Infrastructure queries (`[F-001, F-002, F-010, F-024]`).
- **`R-006` (L):** `PermissionEvaluator` level-based inheritance + SQL parent-scope chain resolution in `AclRepository` (`[F-009, F-038]`).
- **`R-007` (M):** Tenant-scoped Elsa definition identity + PostgreSQL distributed lock provider (`[F-011, F-012]`).
- **`R-008` (M):** Explicit `IDbContextTransaction` in `UnitOfWork`, LIFO `RequestCompensation`, and `ApprovalTaskEntity` `RowVersion` migration (`[F-013, F-025, F-027]`).
- **`R-017` (L):** DB-side pagination across list queries + composite PostgreSQL indexes (`[F-029]`).

---

## 4. Explicit Non-Goals and Rejected Alternatives

- **No workflow engine replacement (Elsa 3.5.3 -> Elsa 3.11 or custom engine):** Rejected. Elsa 3.5.3 is cleanly encapsulated behind `IWorkflowEngineAdapter`; fixing tenant-scoped definition identity (`R-007`) and distributed locking (`R-007`) resolves the multi-tenant and multi-node risks without a high-risk engine rewrite.
- **No blanket EF Core global query filter as the sole tenant-isolation mechanism:** Rejected. Background Hangfire jobs legitimately scan across all tenants; explicit `tenantId` port parameters + handler ownership checks (`R-001`) are unambiguous and safer.
- **No 2PC / XA distributed transactions across PostgreSQL and Elsa:** Rejected. Explicit Postgres transactions, concurrency tokens, and LIFO compensation (`R-008`) provide practical consistency without distributed-coordinator complexity.
- **No external REST API breaking changes:** All planned fixes preserve existing `/api/v1/*` routes and JSON contract shapes (adding only optional pagination parameters with defaults where needed).

---

## 5. Deferred / Accepted Findings

| Finding ID | Disposition | Linked Recommendation | Rationale |
|---|---|---|---|
| `F-037` (missing spec §3 features: `StepExecution`, `CancelJob` API, User/Group CRUD) | Partially Deferred | `R-020` (Deferred); doc alignment in `R-019` (Planned) | Doc/contract inaccuracies (`mobile-integration.md`, route names) are fixed in `R-019`. Unbuilt spec §3 management features are deferred until P0/P1 security and reliability hardening is complete and product scope is confirmed. |

All other 41 Confirmed findings (`F-001`–`F-036`, `F-038`–`F-042`) are fully addressed by Planned recommendations `R-001`–`R-019`.
