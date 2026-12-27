# WorkflowManagerService — Engineering Recommendations (rev4)

Synthesizes the Confirmed findings (`F-001`–`F-010`) from [01_assessment.md](file:///home/fekry/Projects/WorkflowManagerService/docs/01_assessment.md) at commit `e1cffa36e596a8582247b8b0a7aedbfce1dc3c16` (`develop`). Hypothesis `F-011` was verified by the task `T-006` of [03_tasks.md](file:///home/fekry/Projects/WorkflowManagerService/docs/03_tasks.md): the walk that builds the access control chain is now scoped to the tenant of the caller, and the finding is closed.

---

## 1. Prioritized Recommendations

### [R-001] Route `ApprovalExpiryJobHandler` cancellations through `EngineDriveCoordinator`
- Status: Planned
- Resolves Findings: [F-001]
- Priority and rationale: P0 (High). Closes the single remaining post-commit Elsa cancellation path that cannot be retried by `engine.sync`, preventing orphaned Elsa workflows after approval expiration.
- Architectural objective: Unify all post-commit engine drives (`Approve`, `Reject`, `Cancel`, `Advance`, `Resume`, and `ApprovalExpiry`) behind `EngineDriveCoordinator`.
- Target pattern: Reuse existing `EngineDriveCoordinator.DriveAsync` with `PendingEngineDrive.Stop(reason, now)` (no new abstraction required).
- Implementation strategy:
  1. Resolve `EngineDriveCoordinator` instead of raw `IWorkflowEngineAdapter` inside `ApprovalExpiryJobHandler.ExpireAsync`.
  2. Call `drives.DriveAsync(instance, PendingEngineDrive.Stop(reason, now), cancellationToken)` after setting `task.Expire(...)`, `instance.Fail(...)`, and publishing outbox events.
  3. Add unit tests verifying that a failed or throwing `CancelAsync` leaves `PendingDrive` open without throwing out of `ExpireAsync`.
- Alternatives considered:
  - *Wrapping `engine.CancelAsync` in a `try/catch` inside `ApprovalExpiryJobHandler`*: Rejected because catching without persisting `PendingEngineDrive.Stop` still orphans the Elsa workflow permanently.
- Trade-offs: Adds one extra `engine.GetStateAsync` call and commit per expired gate (same cost already accepted by `ApproveTask`/`RejectTask`/`CancelWorkflow`).
- Expected benefit: Failed Elsa cancellations during approval expiry remain durable in `PendingDrive` and are retried by `engine.sync`; `ExecuteAsync` no longer reports already-committed expirations as failed items.
- Effort estimate: S
- Estimate assumptions: Single handler + unit tests; `EngineDriveCoordinator` already exists and supports `EngineDriveAction.Stop`.
- Implementation risk: Low
- Deferral reason: N/A

### [R-002] Guard open `PendingDrive` overwrites and log corrupted `PendingDrive` JSON
- Status: Planned
- Resolves Findings: [F-002, F-003]
- Priority and rationale: P1 (Medium). Protects the integrity and observability of the `PendingDrive` reconciliation queue introduced in `T-028`.
- Architectural objective: Never silently drop an un-reconciled `PendingEngineDrive` either in domain code or during JSON deserialization.
- Target pattern: Explicit guard in `WorkflowInstance.RecordPendingDrive` plus explicit error/warning reporting (or surfacing) in `PendingDriveJson.FromColumn`.
- Implementation strategy:
  1. In `WorkflowInstance.RecordPendingDrive`, decide and enforce explicit handling when `PendingDrive` is already non-null (throw `WorkflowTransitionException` for conflicting `Advance`/`Resume` while allowing `Stop` to supersede or allowing explicit replacement only when `RepairAsync` refreshes `EngineUpdatedAtUtc`).
  2. In `PendingDriveJson.FromColumn`, stop silently returning `null` on `JsonException`: either throw a dedicated exception containing the deserialization context (so `EngineSyncJobHandler` logs and reports it) or log via an injected/structured warning and fix the inaccurate doc comment.
- Alternatives considered:
  - *Replacing single `PendingDrive` with a JSON array queue of drives*: Rejected for now (YAGNI) until multi-drive backlog pressure is observed in production.
- Trade-offs: Callers issuing a conflicting step while a prior drive is stuck receive a `409 Conflict` instead of silently overwriting the prior drive.
- Expected benefit: Zero silent loss of pending engine drives from concurrent requests or corrupted JSON columns.
- Effort estimate: S
- Estimate assumptions: Small changes in `WorkflowInstance`, `EngineDriveCoordinator`, `PendingDriveJson`, and unit tests.
- Implementation risk: Medium (requires verifying `RepairAsync` refresh semantics does not trip the new guard).
- Deferral reason: N/A

### [R-003] Fix `DictionaryValue` key redaction and recursion depth tracking in `LogRedaction`
- Status: Planned
- Resolves Findings: [F-004, F-005]
- Priority and rationale: P1 (Medium, Security). Prevents potential secret leakage via logged dictionaries and eliminates a `StackOverflowException` vector on cyclic/deeply nested collections.
- Architectural objective: Make `SensitiveDataRedactionPolicy` and `SensitivePropertyEnricher` handle dictionaries, sequences, and objects uniformly and safely.
- Target pattern: Shared depth guard (`try { _depth++; ... } finally { _depth--; }`) across all three recursive destructuring helpers, plus key sensitivity check in `SensitivePropertyEnricher.Mask`'s `DictionaryValue` arm.
- Implementation strategy:
  1. In `SensitivePropertyEnricher.Mask`, check `LogRedaction.IsSensitive(element.Key.Value?.ToString() ?? string.Empty)` inside the `DictionaryValue` arm and replace matching values with `new ScalarValue(LogRedaction.Masked)`.
  2. In `SensitiveDataRedactionPolicy`, extract a single `_depth` guard around the `switch` in `TryDestructure` (or wrap `RedactDictionary` and `RedactSequence` with `_depth++`/`finally _depth--`) so `MaxDepth = 8` applies to all container types.
  3. Add unit tests covering `DictionaryValue` with sensitive keys and cyclic/deeply nested `Dictionary` and `List` structures.
- Alternatives considered:
  - *Replacing custom redaction with a third-party Serilog destructuring package*: Rejected because the existing code is small, zero-dependency, and already has `LogRedactionTests`.
- Trade-offs: None; fixes clear bugs in existing security code.
- Expected benefit: Sensitive dictionary entries are masked consistently and cyclic collections cannot crash the host during logging.
- Effort estimate: S
- Estimate assumptions: Single file (`LogRedaction.cs`) plus unit tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-004] Add partial index on `PendingDrive` and order `engine.sync` by drive request time
- Status: Planned
- Resolves Findings: [F-006]
- Priority and rationale: P2 (Medium, Scalability). Eliminates 30-second sequential table scans on `workflow_instances` and prevents starvation of newer stuck drives behind older in-flight ones.
- Architectural objective: Keep `ListWithPendingDriveAsync` O(open drives) and FIFO by drive age rather than instance creation time.
- Target pattern: Dedicated indexed nullable column `PendingDriveRequestedAtUtc` (`Proposed`) populated alongside `PendingDrive`, plus a partial index `WHERE "PendingDrive" IS NOT NULL`.
- Implementation strategy:
  1. Add nullable `PendingDriveRequestedAtUtc` (`DateTimeOffset?`) to `WorkflowInstanceEntity`, keep it synced in `WorkflowMappings`, and add a partial EF Core index (`HasFilter("\"PendingDrive\" IS NOT NULL")`) via a new migration (`Proposed`).
  2. Update `WorkflowRepository.ListWithPendingDriveAsync` to order by `PendingDriveRequestedAtUtc` then `Id` (and optionally filter `PendingDriveRequestedAtUtc <= cutoff` so in-flight drives do not consume the `batchSize` window).
  3. Add repository/migration unit tests.
- Alternatives considered:
  - *Functional JSONB expression index on `((PendingDrive->>'RequestedAtUtc')::timestamptz)`*: Rejected because a typed nullable column is simpler, portable across EF Core LINQ, and avoids JSON parsing casts during index maintenance.
- Trade-offs: Requires one additive EF Core migration (nullable column + partial index).
- Expected benefit: Constant-cost empty polls for `engine.sync`, accurate oldest-drive-first ordering, and no starvation by in-flight drives.
- Effort estimate: M
- Estimate assumptions: Entity, mapping, repository, EF Core migration, and tests.
- Implementation risk: Medium (EF migration requires isolated PostgreSQL verification).
- Deferral reason: N/A

### [R-005] Batch diagnostic log retention deletes and clamp `retentionDays` upper bound
- Status: Planned
- Resolves Findings: [F-007, F-008]
- Priority and rationale: P2 (Low, Reliability/Scalability). Prevents retention job crashes from extreme `retentionDays` values and prevents massive single-transaction deletes during log spikes.
- Architectural objective: Make `logs.retention` safe under both misconfiguration and large backlogs.
- Target pattern: `MaxRetentionDays` constant (e.g., `3650`) in `LogRetentionJobHandler` and bounded batch loop (`DELETE ... WHERE id IN (SELECT id ... LIMIT @batchSize)`) in `PostgresDiagnosticLogStore`.
- Implementation strategy:
  1. Clamp `days` in `LogRetentionJobHandler.ReadRetentionDays` to `[MinimumRetentionDays, MaxRetentionDays]`.
  2. Add an optional `batchSize` loop in `PostgresDiagnosticLogStore.RemoveOlderThanAsync` (checking the actual PK column name in `DiagnosticLogTable.CreateTableSql` during implementation) until fewer than `batchSize` rows are deleted or `cancellationToken` is cancelled.
  3. Add unit tests for upper-bound clamping.
- Alternatives considered:
  - *PostgreSQL table partitioning by day*: Rejected for now (over-engineering for current single-table schema).
- Trade-offs: Slightly more round trips during large backlogs in exchange for short lock duration and bounded WAL growth.
- Expected benefit: Predictable retention behavior with no `ArgumentOutOfRangeException` or monolithic lock spikes.
- Effort estimate: S
- Estimate assumptions: Two files + unit tests.
- Implementation risk: Low
- Deferral reason: N/A

### [R-006] Align reverse-proxy configuration keys, guard `UI.Web` HTTPS redirection, and add `UI.Web` container `HEALTHCHECK`
- Status: Planned
- Resolves Findings: [F-009]
- Priority and rationale: P2 (Medium, Operations). Ensures `docker-compose.yml` reverse-proxy settings actually reach `Service.Api`, avoids redirect noise on HTTP-only `UI.Web` containers, and adds container health supervision.
- Architectural objective: Consistent proxy, TLS redirection, and container health configuration across `Service.Api` and `UI.Web`.
- Target pattern: Match `Service.Api`'s `ForwardedHeaders:KnownProxies` (or pass `ForwardedHeaders__KnownProxies__0` in `docker-compose.yml`), add a config flag or environment guard for `UseHttpsRedirection` in `UI.Web`, and add a `HEALTHCHECK` (plus minimal `/health` endpoint) to `UI.Web`.
- Implementation strategy:
  1. Pass `ForwardedHeaders__KnownProxies__0: ${FORWARDED_KNOWN_PROXY:-}` to the `api` service in `docker-compose.yml`.
  2. Guard `app.UseHttpsRedirection()` in `UI.Web/Program.cs` using an explicit `HttpsRedirection:Enabled` setting (defaulting appropriately for TLS-terminated vs HTTP-only container stacks).
  3. Add a lightweight `/health` endpoint in `UI.Web/Program.cs` and a `HEALTHCHECK` in `UI.Web/Dockerfile`.
- Alternatives considered:
  - *Renaming `ForwardedHeaders:KnownProxies` in `Service.Api` to `Forwarded:KnownProxies`*: Rejected to avoid breaking existing deployments that already use `ForwardedHeaders:KnownProxies`.
- Trade-offs: Adds a tiny unauthenticated `/health` endpoint on `UI.Web` (matching `Service.Api`).
- Expected benefit: Working forwarded-header trust in Compose deployments and container health reporting for `UI.Web`.
- Effort estimate: S
- Estimate assumptions: `docker-compose.yml`, `UI.Web/Program.cs`, `UI.Web/Dockerfile`, and config/smoke test check.
- Implementation risk: Low
- Deferral reason: N/A

### [R-007] Minor API, code, and documentation hygiene cleanup
- Status: Planned
- Resolves Findings: [F-010]
- Priority and rationale: P3 (Low). Removes misleading comments, dead duplication, and direct clock access in `MobileEndpoints`.
- Architectural objective: Keep comments accurate, endpoint mappings DRY, and clock reads injectable.
- Target pattern: Reuse existing `ToDto` helper, inject `IClock`, update stale comments, and add a `ListDefinitionsAsync(PageRequest? page = null, CancellationToken cancellationToken = default)` overload (`Proposed`) while keeping the existing overload `[Obsolete]` if needed for compatibility.
- Implementation strategy:
  1. Update stale Elsa comment in `InfrastructureServiceCollectionExtensions.cs:76-80`.
  2. Reuse `ToDto` in `WorkflowDefinitionEndpoints.cs:102-113`.
  3. Inject `IClock` in `MobileEndpoints.cs:43`.
  4. Add tenant-less `ListDefinitionsAsync` overload in `WorkflowManagerClient.cs` without breaking existing callers.
- Alternatives considered:
  - *Removing the existing `ListDefinitionsAsync(string tenantId, ...)` overload immediately*: Rejected to avoid a breaking change to `Client.Contracts` consumers.
- Trade-offs: Keeps a deprecated overload temporarily for backward compatibility.
- Expected benefit: Clearer docs, less duplication, and deterministic time handling in mobile endpoints.
- Effort estimate: S
- Estimate assumptions: Four small, independent edits with existing test coverage.
- Implementation risk: Low
- Deferral reason: N/A

---

## 2. Quick Wins

`R-001` (`ApprovalExpiryJobHandler` -> `EngineDriveCoordinator`), `R-003` (`LogRedaction.cs` fixes), `R-005` (`retentionDays` clamp + batched delete), `R-006` (Compose proxy key + `UI.Web` health check), and `R-007` (hygiene cleanup) are all `S`-sized, low-risk changes.

## 3. Foundational / Architectural Changes

`R-002` (guarding `PendingDrive` overwrite + surfacing corrupt JSON) and `R-004` (`PendingDriveRequestedAtUtc` column + partial index migration) harden the post-commit engine-drive architecture introduced in `T-028` for production scale.

## 4. Explicit Non-Goals and Rejected Alternatives

- No full rewrite of the redaction pipeline, log storage (no daily partitioning yet), or `PendingDrive` (no multi-item queue array yet).
- No breaking removal of `WorkflowManagerClient.ListDefinitionsAsync(string tenantId, ...)`.
- No changes to `F-011` before it was verified by a dedicated test — it was verified by `T-006`, and the scoping it called for is applied.

## 5. Deferred / Accepted Findings

None. All 10 Confirmed findings (`F-001`–`F-010`) are mapped to `Planned` recommendations (`R-001`–`R-007`). Hypothesis `F-011` was verified by `T-006` and closed there; no finding of the rev4 backlog is open.
