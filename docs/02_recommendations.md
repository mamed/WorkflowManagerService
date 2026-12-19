# 02 — Recommendations (Revision 3)

Derived only from Confirmed findings F-001, F-002, F-003 in `docs/01_assessment.md`. Hypotheses F-004 and F-005 got verification tasks only, not recommendations. The audit is partial (see the coverage ledger), so these recommendations cover only the job-scheduling slice and the image references. All file names marked `Proposed` do not exist yet.

> Revision 3: the verification tasks T-006 and T-007 confirmed both hypotheses, so both findings are now Confirmed and both are covered by a recommendation (R-003). The statuses of R-001 and R-002 are updated to the state of the implementation.

Constraints: no audit context was supplied (all placeholders = none). Public API compatibility is treated as a soft goal: the changes below keep the REST contract unchanged.

## 1. Prioritized recommendations

### [R-001] Make background jobs tenant-owned
- Status: **Closed** (T-003, T-004, T-005)
- Resolves Findings: [F-001, F-002]
- Priority and rationale: 1. Both findings share one root cause (jobs carry no tenant) and they affect tenant isolation.
- Architectural objective: Every job knows its tenant, so recurring ids cannot collide across tenants and status/cancel are answered only for the owning tenant.
- Target pattern: N/A — a data-attribute change at the existing `IBackgroundJobScheduler` port, no new pattern.
- Implementation strategy: (Proposed) pass the tenant id to the scheduler methods; include it in the recurring job id and in the stored job arguments or a Hangfire job parameter; on status and cancel, compare the stored tenant with the caller's tenant and answer "unknown" on mismatch. Decide how jobs created by the platform itself (`PlatformJobs`) are represented (for example a reserved platform tenant). Existing queued or recurring jobs have the old id format; decide whether to migrate or let them expire (open question).
- Alternatives considered: (a) Prefix the job name with the tenant only — rejected, it still leaves status/cancel unchecked and leaks the format into the contract. (b) Reject duplicate recurring ids — rejected, it would let one tenant block another.
- Trade-offs: Changes the stored format of recurring job ids, so existing recurring jobs need a migration or re-registration; the port signature changes (internal, not the public REST contract).
- Expected benefit: A tenant can neither replace nor observe another tenant's jobs; observable through tests with two tenants.
- Effort estimate: M
- Estimate assumptions: Touches the port in Core, the Hangfire adapter, two Application handlers and tests; excludes migration of live recurring jobs, whose volume is unknown.
- Implementation risk: Medium
- Deferral reason: N/A
- As implemented: the tenant travels on every method of `IBackgroundJobScheduler`. A one-off job keeps it as a job parameter (`Owner`), a recurring job keeps it in a hash of the storage beside the job, and the id of a recurring job carries the hash of the tenant, so two tenants that schedule the same job on the same cron get two jobs. The platform's own jobs use the reserved tenant `BackgroundJobTenants.Platform`. A job that carries no owner belongs to nobody: its status is `Unknown` and it cannot be cancelled. The recurring jobs of the old id format are removed when the host starts, so the platform's jobs do not run twice.

## 2. Quick wins

### [R-002] Pin container images by digest
- Status: **Closed** (T-008)
- Resolves Findings: [F-003]
- Priority and rationale: 2. Low severity, small effort, aligns images with the SHA-pinned actions.
- Architectural objective: Reproducible image builds.
- Target pattern: N/A — configuration change.
- Implementation strategy: (Proposed) pin `FROM` lines in the API and UI Dockerfiles and the Postgres image in `docker-compose.yml` as `tag@sha256:<digest>`, keeping the tag for readability. Digests must be resolved at implementation time from the registry; the audit did not retrieve them.
- Alternatives considered: Leave tags and rely on a scheduled rebuild — rejected as it keeps the reproducibility gap; automated digest updates (for example Dependabot) are a possible follow-up, not recommended here without evidence the repo uses it.
- Trade-offs: Digest bumps become a manual or automated chore.
- Expected benefit: Identical base layers across rebuilds.
- Effort estimate: S
- Estimate assumptions: Three or four files; requires network access to resolve digests.
- Implementation risk: Low
- Deferral reason: N/A
- As implemented: the digest of the multi-architecture manifest is pinned in both Dockerfiles and in `docker-compose.yml`, and the PostgreSQL image of the CI workflow is pinned as well. Both images build with the pinned digests and the compose file parses.

### [R-003] Refuse a job the platform cannot run, and a cron expression the scheduler cannot read
- Status: **Closed** (T-009, T-010)
- Resolves Findings: [F-004, F-005]
- Priority and rationale: 3. Both findings were confirmed by experiment: a job nobody can run is accepted and retried ten times by the scheduler, and an invalid cron expression is answered with a 500 that hides the reason.
- Architectural objective: The request is refused where it is wrong, with the field that is wrong, and not with a failure of the platform.
- Target pattern: N/A — a catalogue of the known jobs and a validation failure.
- Implementation strategy: (Proposed) refuse a job name that no handler is registered for before the job is scheduled, and let the scheduler refuse a cron expression it cannot read — it owns the dialect — and raise that refusal as a fact about the request.
- Alternatives considered: (a) Keep accepting the job and let the worker fail — rejected, that is the defect. (b) Validate the cron expression in the Application layer with a parser of its own — rejected, the dialect belongs to the scheduler and a second parser would drift from it. (c) Map the scheduler's exception to a 400 in the middleware — rejected, the middleware would then know about the scheduler; the Application layer turns the refusal into a validation failure instead.
- Trade-offs: An upper system that adds a job handler in the process gets its jobs accepted as well; an upper system that only speaks the contract of the platform cannot add a job of its own.
- Expected benefit: A caller learns at once that the job does not exist or that the cron expression is wrong, and the scheduler stops retrying a job that can never run.
- Effort estimate: S
- Estimate assumptions: One port in Core, one catalogue in the Application layer, one exception in Core, the scheduler and the handler.
- Implementation risk: Low
- Deferral reason: N/A
- As implemented: `IWorkflowJobCatalog` (Core) is implemented in the Application layer over the registered handlers, and the scheduling handler refuses a name the catalogue does not know. The scheduler turns Hangfire's refusal of a cron expression into `InvalidCronExpressionException` (Core), and the scheduling handler turns that into a validation failure. Both are answered with a 400 and the field that was wrong.

## 3. Foundational / architectural changes
R-001 is the only one; it changes a port in Core.

## 4. Non-goals and rejected alternatives
- No rewrite or replacement of Hangfire or the request pipeline; there is no evidence supporting it.
- No work on F-004/F-005 beyond verification until confirmed — they are confirmed now, and the work that follows from them is R-003.
- No recommendations for modules the audit did not read (Core, UI.Web, persistence, tests, docs).

## 5. Deferred / accepted findings
None. All Confirmed findings (F-001, F-002, F-003, F-004, F-005) are addressed by a recommendation, and every recommendation is closed. Because the audit coverage is partial, the absence of further recommendations does not mean other areas are sound.

One question of the audit is still open and is not a recommendation: may a tenant schedule the jobs of the platform? The experiment of T-006 showed that it may, and the change did not close it. It is a policy question, and the answer belongs to the owner of the platform.

## Coverage check
| Finding | Recommendation | Status |
|---|---|---|
| F-001 | R-001 | Closed (T-003, T-004) |
| F-002 | R-001 | Closed (T-005) |
| F-003 | R-002 | Closed (T-008) |
| F-004 | R-003 | Closed (T-009) |
| F-005 | R-003 | Closed (T-010) |
