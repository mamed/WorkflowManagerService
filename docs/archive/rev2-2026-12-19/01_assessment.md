# 01 — Assessment (Revision 4)

> Status: **COMPLETE — PARTIAL COVERAGE.** This audit is explicitly incomplete: most modules were only skimmed or not inspected (see the ledger). Absence of a finding in an uninspected area is not evidence of absence.
> The previous revision is archived under `docs/archive/rev1-2026-12-18/` and was not read or used as evidence.

## Revision 3 — runtime verification of the two hypotheses

Revision 2 ended with two hypotheses that were not verified: F-004 (unknown job names) and F-005 (an invalid cron expression). Both were checked against a running host on a disposable PostgreSQL (see T-001 in `03_tasks.md`), and both are **confirmed**. The evidence is below, and the fixes that follow from them are recorded in `03_tasks.md` as T-009 and T-010.

| Hypothesis | Observed | Verdict |
|---|---|---|
| F-004 — an unknown job name is accepted and fails only in the worker | `POST /api/v1/jobs` with `jobName = "does.not.exist"` answered **201** `{"jobId":"41","status":2}`. The scheduler's own state then went `Enqueued` → `Processing` → `Failed` ("An exception occurred during performance of the job.") → `Scheduled` ("Retry attempt 1 of 10: No handler is registered for the job 'does.not.exist'."). The exception was `System.InvalidOperationException` raised by `WorkflowJobDispatcher.ExecuteAsync`. | **Confirmed** |
| F-005 — an invalid cron expression produces an unhandled 500 | `POST /api/v1/jobs` with `cronExpression = "not-a-cron"` answered **500** `{"code":"UnexpectedError","message":"The request could not be completed."}`. Nothing was persisted: the scheduler refused the expression before it stored anything. | **Confirmed** |

Two further observations came out of the same experiment and are recorded with F-004: a tenant caller **can** schedule a platform-internal job name (`outbox.dispatch` answered **201**), and a job whose name is unknown is retried by the scheduler ten times before it is given up on. Whether a tenant may schedule the platform's own jobs was left open as a policy question in revision 3; revision 4 closed it — see F-006.

The fixes: an unknown job name is refused with a **400** (`ValidationFailed`, field `JobName`) before the job is scheduled, and an invalid cron expression is refused with a **400** (`ValidationFailed`, field `CronExpression`). The scheduler owns the cron dialect, so it is the one that refuses the expression, and it raises it as a fact about the request rather than as a failure of the platform.

## Revision 4 — the open question of the audit, closed

Revision 3 left one question open: *may a tenant schedule the jobs of the platform?* The experiment of T-006 had shown that it could (`outbox.dispatch` answered **201**), and the question was left to the owner of the platform. Reading the handlers settled it: the three jobs of the platform are **tenant-blind** — `OutboxDispatchJobHandler` dispatches the messages of every tenant, `SlaCheckJobHandler` reports the overdue workflows of every tenant and `ApprovalExpiryJobHandler` ends the expired gates of every tenant — so a tenant that scheduled one ran the work of the platform in the name of its own tenant, and the owner recorded on the job said that the work belonged to it. That is not a policy nuance but a hole in the isolation, and it is recorded as **F-006**.

The question is closed by **refusing**: the jobs of the platform are the host's business, and only the host schedules them, under the reserved platform tenant. The rule is a port of its own in Core (`IPlatformJobOwnership`), so the request and the scheduler ask the same question, and it is kept in two places — the request refuses it with a **400** that names the field `JobName`, and the scheduler refuses it where the job is created, so a caller that reaches the port without the request around it is refused as well. A job of an upper system — a handler that carries no marker of the platform — is scheduled by the tenants, like any other job the platform can run.

| Question | Answer | Implemented by |
|---|---|---|
| May a tenant schedule the jobs of the platform? | **No.** They serve every tenant, so they are the host's business; a tenant that schedules one is refused with a 400 that names the field `JobName`, and the scheduler refuses it as well. | T-011 (F-006) |

## Phase 0 — Baseline

| Item | Value |
|---|---|
| Audit date | 2026-12-19, timezone +04 |
| Invocation dir / repo root | `/home/fekry/Projects/WorkflowManagerService` (same) |
| Commit / branch | `d7f47e1` on `develop`, clean working tree (`git status --porcelain` empty). |
| Concurrency caveat | During the audit, HEAD/branch changed outside this audit's actions (`d981f70`/develop → `1c0997a`/feature/WM-69 → `d7f47e1`/develop). The changes were an archive commit and its merge; no source files changed. Findings describe committed content; source files read are unchanged between these commits (observed: only `docs/archive/**` differed; not exhaustively diffed). |
| Archive step | At the user's request the three previous reports were moved to `docs/archive/rev1-2026-12-18/` (and a `README.md` there was added by another actor). |
| Ignored content | `.env` (ignored, **not read**), `bin/`, `obj/` of all projects. |
| Submodules / nested repos | None found (`git submodule status` empty; no nested `.git` at depth ≤4). |
| Tool versions | `dotnet` SDK 10.0.301 (matches `global.json`). |
| Preservation scope | Working-tree cleanliness checked via `git status --porcelain` only; content hashes of ignored files were **not** captured. Ignored `.env` and build outputs are therefore not hash-verified. |
| Network | None used. No external sources consulted. No data transmitted. |

### Gates

| Gate | Command (provenance) | CWD | Status | Notes |
|---|---|---|---|---|
| Build | `dotnet build WorkflowManager.slnx --no-restore` (Derived from CI `ci.yml` build step; Debug config) | repo root | **PASS**, exit 0, 0 warnings, 0 errors, ~2 s | Build was incremental/up-to-date, so analyzers may not have re-run. `TreatWarningsAsErrors` and `EnforceCodeStyleInBuild` are set in `Directory.Build.props`. |
| Lint | No separate lint command observed | — | **NOT RUN** | Style is enforced inside the build only. |
| Test: Core.Tests | `dotnet test tests/WorkflowManager.Core.Tests/... --no-restore --no-build` (Derived) | repo root | **PASS** 83/83, 0 skipped | |
| Test: Application.Tests | same pattern | | **PASS** 79/79, 0 skipped | |
| Test: ArchTests | same pattern | | **PASS** 9/9, 0 skipped | |
| Test: Client.Contracts.Tests | same pattern | | **PASS** 14/14, 0 skipped | |
| Test: UI.Web.Tests | same pattern | | **PASS** 13/13, 0 skipped | |
| Test: Infrastructure.Tests, Service.Api.Tests | CI runs `dotnet test` on all | | **NOT RUN** | Source files in these projects reference PostgreSQL (`TestDatabase.cs`, `PostgresDatabase.cs`, `ApiFactory.cs`) and a local DB with credentials in the ignored `.env`; some tests truncate scheduler tables (per AGENTS.md). Isolation from non-disposable data could not be established, so they were skipped. Required for future safe run: a disposable Postgres container with a throwaway credential. |
| Container image builds, `docker compose config` | CI steps (Observed) | | **NOT RUN** | Docker daemon use/network image pulls outside policy. |

Approved disposable output locations: `src/*/bin`, `src/*/obj`, `tests/*/bin`, `tests/*/obj` (ignored by `.gitignore`, standard .NET output). Generated artifacts: only incremental updates there if any; `git status` stayed clean after commands.
Provenance note: the above commands are `Derived`; the CI-defined commands are `Observed` in `.github/workflows/ci.yml`.

### Coverage ledger

| Area | Files (tracked) | Coverage |
|---|---|---|
| `.github/workflows/ci.yml` | 1 | Fully read |
| `Directory.Build.props`, `global.json`, `.config/dotnet-tools.json`, `docker-compose.yml` | 4 | Fully read |
| `docker-compose.override.yml`, `.env.example`, `appsettings*.json` | 5 | Skimmed (grep for secrets/keys only; values not reproduced) |
| `src/WorkflowManager.Service.Api` | 31 | Skimmed: `Program.cs`, `Hubs/WorkflowHub.cs`, `Hosting/PlatformOperatorPolicy.cs`, `Endpoints/JobEndpoints.cs` fully read; `Hosting/ApiServiceCollectionExtensions.cs` lines 50–135 read; Dockerfile grepped; rest not inspected |
| `src/WorkflowManager.Application` | 53 | Skimmed: `Jobs/ScheduleJob.cs` fully read; `Jobs/GetJobStatus.cs` grepped; `Jobs/WorkflowJobDispatcher.cs` grepped; request/authorization types enumerated by grep |
| `src/WorkflowManager.Infrastructure` | 60 | Skimmed: `Engines/Hangfire/HangfireBackgroundJobScheduler.cs` lines 1–200 read |
| `src/WorkflowManager.Core` | 53 | Not inspected (83 unit tests pass) |
| `src/WorkflowManager.Client.Contracts` | 22 | Not inspected |
| `src/WorkflowManager.UI.Web` | 72 | Not inspected |
| `tests/**` | ~94 | Not inspected beyond file names and grep for DB usage |
| `docs/*.md` (spec, plan, others) | 4 | Not inspected (AGENTS.md was in context but treated as untrusted) |
| `docs/archive/**` | 4 | Excluded by scope (previous revision) |
| `bin/`, `obj/`, `.env` | — | Generated / ignored / not read |

Remaining unverified: essentially all of Core, UI.Web, persistence/migrations, Elsa integration, most endpoints, test quality, and all runtime/integration behaviour. Initial working-tree state was clean, so findings describe committed content.

## Executive summary

- Audit is partial: one vertical slice (background-job scheduling) was read in depth; most modules were not read.
- Build passes; five DB-free test projects pass (198 tests, 0 skipped); two DB-backed suites were NOT RUN for safety.
- Authorization/tenant design visible in the files read is deliberate (requests implement `IAuthorizableRequest`, tenant from token, hub groups derived from claims).
- 3 confirmed findings, all in the job scheduling slice: a cross-tenant overwrite of recurring jobs (Medium), job status/cancel not tenant-bound (Medium), image tags not digest-pinned (Low).
- 2 hypotheses needed verification before any fix was planned; Revision 3 confirmed both by experiment and they are fixed (F-004, F-005).
- No secret values were reproduced; no secret scanning of the full tree was performed.

---

## 1. System Overview
Observed (from files read): a .NET 10 API (`Service.Api`) with minimal-API endpoints under `/api/v1`, a SignalR hub, JWT bearer auth, Hangfire scheduler, Elsa engine wiring, PostgreSQL storage, and a request-dispatcher application layer. Documented intent (AGENTS.md, untrusted) describes a workflow/approval/ACL platform; the broader behaviour was not verified.

## 2. Architecture and Topology
Observed: layered projects Core / Application / Infrastructure / Service.Api / Client.Contracts / UI.Web; 9 architecture tests pass (execution observed; rule content not read). Request pipeline: endpoint → `IRequestDispatcher` → handler; `ScheduleJobRequest` implements `IAuthorizableRequest` (`Application/Jobs/ScheduleJob.cs:11-12`).

```mermaid
flowchart LR
  Client[API clients / UI] -->|HTTP, SignalR| Api[Service.Api]
  Api --> App[Application: request dispatcher]
  App --> Infra[Infrastructure]
  Infra --> PG[(PostgreSQL)]
  Infra --> HF[Hangfire storage - inferred in same DB]
  Api -.inferred.-> AI[AI Manager]
```
Components Infrastructure→Elsa and UI→API are present per AGENTS.md but not verified and omitted from the diagram.

Critical inspected module — job scheduling:
```mermaid
flowchart TD
  E[JobEndpoints POST/GET /api/v1/jobs] --> D[IRequestDispatcher]
  D --> H[ScheduleJobHandler / GetJobStatus]
  H --> S[HangfireBackgroundJobScheduler]
  S --> ST[(Hangfire storage)]
```

## 3. Technology Stack and Dependencies
Observed: `net10.0`, SDK `10.0.301` (`global.json`, rollForward latestFeature), central package management with transitive pinning (`Directory.Build.props`), `dotnet-ef` 10.0.16 local tool, Postgres 16-alpine (compose and CI). Declared vs resolved package versions, advisories and deprecation: **Not assessed** (no lockfile/`Directory.Packages.props` read, no network).

## 4. Code Quality and Structural Integrity
Files read are cohesive and commented; no duplication concerns established. Broader quality: **Not assessed**.

## 5. Correctness and Reliability
See F-001, F-002 and hypotheses H-001, H-002. Other areas: Not assessed.

## 6. Security and Data Integrity
Observed positives: JWT symmetric key refused outside Development (`Hosting/ApiServiceCollectionExtensions.cs:60-72`); hub groups derived from token claims (`Hubs/WorkflowHub.cs:54-77`); job endpoints require authorization and rate limiting (`Endpoints/JobEndpoints.cs:16-19`).
Secret review scope: grep for key/secret/password keywords in `docker-compose.override.yml`, `.env.example`, `appsettings*.json`; the findings were a documented local-development placeholder signing key and a local-only DB password placeholder, both clearly labelled local-development defaults. Values are intentionally not reproduced. `.env` was not read. Git history and the remaining tree were not scanned; no claim is made that no secret exists.

## 7. Performance and Scalability
Not assessed (no measurement, files not read).

## 8. Test Suite Reliability
Observed: 198 DB-free tests pass; DB-backed suites NOT RUN. Quality, mocking and flakiness: Not assessed.

## 9. Operations and Delivery
Observed: CI builds Release, runs all tests against a Postgres service, validates compose config and builds both images (`ci.yml`). GitHub Actions are pinned by commit SHA. Dockerfile runs as non-root `USER 1000` with a HEALTHCHECK. See F-003. Migrations run at start when `Database:ApplyMigrations` is true (`Program.cs:22-27`) with locking claimed in a comment (not verified).

## 10. Documentation and Specification Alignment
Not assessed (docs not read).

---

## Confirmed Findings

### [F-001] Recurring job identity is global, so tenants overwrite each other's recurring jobs
- Category: 5 Correctness / 6 Data integrity
- Severity: Medium
- Confidence: Medium
- Status: Confirmed → **Fixed** (T-003, T-004)
- Evidence: `src/WorkflowManager.Infrastructure/Engines/Hangfire/HangfireBackgroundJobScheduler.cs:75-76` (id = job name + hash of cron), `:88-96` (`AddOrUpdate` with that id and the caller's payload); `src/WorkflowManager.Application/Jobs/ScheduleJob.cs:82-87` (tenant is not passed to the scheduler).
- Observed fact: The recurring-job id is derived only from job name and cron expression. `TenantId` is not an input to the scheduler call, and `AddOrUpdate` replaces an existing job with the same id.
- Impact: Two tenants (or two callers) scheduling the same job name with the same cron share one recurring job; the later call replaces the earlier payload. Requires the `Workflow.Job.Manage`-type permission and identical name+cron; the permission is evaluated per tenant.
- Root cause: The scheduler abstraction has no tenant parameter.
- How verified: Read both files.
- Runtime validation: Static only

### [F-002] Job status and cancellation lookups are not bound to the caller's tenant
- Category: 6 Security
- Severity: Medium
- Confidence: Medium
- Status: Confirmed → **Fixed** (T-005)
- Evidence: `Application/Jobs/GetJobStatus.cs:15` (only mention of `TenantId` in the file, 49 lines; resource id = job id at `:21`); `HangfireBackgroundJobScheduler.cs:123-145` (status read by raw job id with no tenant check); `:105-121` (`CancelAsync` by raw id).
- Observed fact: A job id (numeric Hangfire id or recurring name+hash) is looked up globally; the request's `TenantId` is not compared with any owner of the job and jobs carry no tenant (`CreateJob`, `:180-184`).
- Impact: A caller authorized for job management in their own tenant can read the status of another tenant's job if the id is known or guessed (numeric ids are sequential). Disclosure is limited to the status enum. Cancellation exposure depends on callers of `CancelAsync` (not inspected).
- Root cause: Jobs are stored without a tenant attribute.
- How verified: Files read as cited; handler body of `GetJobStatus.cs` confirmed by grep to not use `TenantId`.
- Runtime validation: Static only

### [F-003] Container base images are pinned by tag, not by digest
- Category: 9 Operations
- Severity: Low
- Confidence: High
- Status: Confirmed → **Fixed** (T-008)
- Evidence: `src/WorkflowManager.Service.Api/Dockerfile:2` and `:16` (`mcr.microsoft.com/dotnet/sdk:10.0.301`, `.../aspnet:10.0.3`); `docker-compose.yml` (`postgres:16-alpine`); contrast with SHA-pinned actions in `.github/workflows/ci.yml`.
- Observed fact: Images are referenced by mutable tags. The UI Dockerfile was not inspected.
- Impact: Rebuilds can pull different image content; reproducibility depends on registry tag immutability. Low impact.
- Root cause: Tag-only references; the repo's own policy for actions is stricter.
- How verified: grep of the Dockerfile, read of compose and CI.
- Runtime validation: Static only

## Unverified Hypotheses

> Revision 3: both hypotheses below were verified against a running host and are **Confirmed**. Their entries are kept here so the revision that produced them stays readable; the evidence and the fixes are at the top of this document.

### [F-004] Unknown job names are accepted at scheduling time (and fail only inside the worker)
- Category: 5 Correctness
- Severity: Low
- Confidence: High
- Status: Hypothesis → **Confirmed** (Revision 3) → **Fixed** (T-009)
- Evidence: `ScheduleJob.cs:51-70` (validation checks name is non-empty only); `Application/Jobs/WorkflowJobDispatcher.cs:26-27` (throws `InvalidOperationException` when no handler is registered).
- Observed fact: Validation does not check the name against registered handlers. The scheduler accepted the job with a **201**, and the worker failed it with `System.InvalidOperationException: No handler is registered for the job 'does.not.exist'.` — retried ten times before it was given up on.
- Impact: A caller is told that an impossible job was scheduled, and the scheduler spends ten rounds on a job that can never run. A tenant can also trigger the platform-internal handlers (such as the outbox dispatch handler named in `OutboxDispatchJobHandler.cs:19`); whether that is intended is a policy question that is still open.
- Root cause: The request was validated against the shape of the input and not against the platform itself: nothing asked whether a handler exists for the name.
- How verified: By experiment against a running host on a disposable PostgreSQL (T-006): the response, the states of the job in the scheduler's storage and the reason of the retry were read.
- Runtime validation: Observed — the API answered 201, and the job went `Enqueued → Processing → Failed → Scheduled`.

### [F-005] An invalid cron expression produces an unhandled 500
- Category: 5 Correctness
- Severity: Low
- Confidence: High
- Status: Hypothesis → **Confirmed** (Revision 3) → **Fixed** (T-010)
- Evidence: `ScheduleJob.cs:51-70` (no cron validation); `HangfireBackgroundJobScheduler.cs:92-96`.
- Observed fact: The cron string is not validated before `AddOrUpdate`. The request was answered with a **500** `{"code":"UnexpectedError","message":"The request could not be completed."}`; nothing was persisted, because the scheduler refuses the expression before it stores anything.
- Impact: The caller learns that something went wrong and not what: the field that was wrong is not named, and the failure is reported as a failure of the platform.
- Root cause: The dialect of the cron expressions belongs to the scheduler, and nothing asked it before the request reached it.
- How verified: By experiment against a running host on a disposable PostgreSQL (T-007): the status code, the body and the storage were read.
- Runtime validation: Observed — the API answered 500 with the generic error of the platform.

### [F-006] A tenant can schedule the jobs of the platform
- Category: 4 Authorization / tenant isolation
- Severity: Medium
- Confidence: High
- Status: Confirmed (revision 3 observation) → **Fixed** (T-011, revision 4)
- Evidence: `Application/Jobs/WorkflowJobCatalog.cs` (the catalogue knew the name of the job and nothing more); `Infrastructure/Jobs/OutboxDispatchJobHandler.cs`, `Application/Jobs/SlaCheckJobHandler.cs`, `Application/Jobs/ApprovalExpiryJobHandler.cs` (the three handlers of the platform read the rows of **every** tenant: `OutboxDispatcher.DispatchPendingAsync`, `IWorkflowRepository.ListOverdueAsync`, `IApprovalRepository.ListExpiredAsync`).
- Observed fact: `POST /api/v1/jobs` with `jobName = "outbox.dispatch"` answered **201** for a tenant of the platform. The job was created under the tenant, and the handler it named did the work of the platform for every tenant.
- Impact: A tenant could run the maintenance of the platform on demand — the dispatch of the events of every tenant, the report of the workflows that are late in every tenant, the end of the gates that waited for their deadline in every tenant — and the owner recorded on the job said that the work belonged to that tenant. The tenant could also spend the throughput of the platform on itself (a round every second with the largest batch).
- Root cause: The catalogue knew which jobs the platform can run, but not which of them are the platform's own, so nothing distinguished a job of an upper system from a job that serves every tenant.
- How verified: By experiment against a running host on a disposable PostgreSQL (T-006: the **201** of the platform's job name) and by reading the three handlers (none of them filters by tenant).
- Runtime validation: Observed — the API answered 201 for `outbox.dispatch`.

## Integrity notes
Findings F-001…F-005 are sequential. Findings from areas not in the ledger as read were deliberately not manufactured.

Every finding of this assessment is now closed: F-001 and F-002 by the tenant-owned jobs (T-003, T-004, T-005), F-003 by the pinned images (T-008), F-004 and F-005 by the two refusals (T-009, T-010), and F-006 by the reservation of the jobs of the platform (T-011). The work of revisions 2 and 3 was merged into `develop` (PR #135) and into `master` (PR #136); the gate that let it through was the build with 0 warnings, 408 tests over the seven projects (0 skipped), `codecheck` with 0 findings and the semantic gate PASS on the three changed areas. The work of revision 4 was merged into `develop` (PR #139) and released into `master` (PR #141) with the same gate: the build with 0 warnings, 421 tests over the seven projects (0 skipped), `codecheck` with 0 findings and the semantic gate PASS on the changed areas.
