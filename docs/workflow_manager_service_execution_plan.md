# Workflow Manager Service (Platform 1)
## Coding Agent Execution Plan

**Target Solution:** `WorkflowManager` (Clean Architecture + SOA)  
**Stack:** C# / .NET, Elsa Workflows 3.x, Hangfire (`Hangfire.PostgreSql`), ASP.NET Core, SignalR, Blazor (Desktop Web), Flutter (Mobile Companion), Serilog (PostgreSQL Sink), OIDC, PostgreSQL (`workflow_mgr` schema)

---

## Instructions for the Coding Agent

1. **Follow phases strictly in order (Phase 0 -> Phase 8).** Do not skip ahead or introduce external dependencies into `WorkflowManager.Core`.
2. **Enforce Clean Architecture boundaries at all times:**
   * `WorkflowManager.Core`: Zero NuGet dependencies on EF Core, Elsa, Hangfire, ASP.NET Core, Serilog, or HTTP clients.
   * `WorkflowManager.Application`: Depends **only** on `WorkflowManager.Core` (and lightweight abstractions/validation as needed, without leaking infrastructure or engine types).
   * `WorkflowManager.Infrastructure`: Implements `Core` & `Application` interfaces using PostgreSQL (`workflow_mgr` schema), Elsa Workflows 3.x, Hangfire + `Hangfire.PostgreSql`, OIDC/Identity mapping, Serilog, OpenTelemetry, and AI Manager client calls.
   * `WorkflowManager.Service.Api`: Hosts REST endpoints, SignalR hub, OIDC auth, secured Hangfire Dashboard, and health checks.
   * `WorkflowManager.Client.Contracts`: Contains public DTOs, permission constants, event models, and typed client SDKs with **zero** Elsa, Hangfire, or EF Core references.
3. **Keep AI Manager decoupled:** Call the AI Manager strictly through an explicit interface (`IAiManagerClient`) and contract DTOs; do not embed model routing or agent graph logic inside the Workflow Manager.
4. **Verify every phase** with `dotnet build` and `dotnet test` (including `WorkflowManager.ArchTests`) before moving to the next phase.

---

## Phase 0: Repository, Solution & Architecture Guardrails

### Tasks
1. Initialize the solution structure:
   * `src/WorkflowManager.Core`
   * `src/WorkflowManager.Application`
   * `src/WorkflowManager.Infrastructure`
   * `src/WorkflowManager.Service.Api`
   * `src/WorkflowManager.Client.Contracts`
   * `src/WorkflowManager.UI.Web`
   * `tests/WorkflowManager.Core.Tests`
   * `tests/WorkflowManager.Application.Tests`
   * `tests/WorkflowManager.ArchTests`
2. Configure `Directory.Build.props` with consistent .NET target framework, nullable reference types enabled (`<Nullable>enable</Nullable>`), implicit usings, and pinned package versions.
3. Set up `WorkflowManager.ArchTests` using `NetArchTest` to enforce:
   * `Core` has no dependencies on `Application`, `Infrastructure`, `Service.Api`, `UI.Web`, Elsa, Hangfire, or EF Core.
   * `Application` has no dependencies on `Infrastructure`, `Service.Api`, `UI.Web`, Elsa, Hangfire, or EF Core.
   * `Client.Contracts` has no dependencies on Elsa, Hangfire, or EF Core.
4. Add local `docker-compose.yml` providing PostgreSQL (initialized with the `workflow_mgr` schema) for local development and integration testing.

### Exit Criteria
* Solution compiles cleanly and `WorkflowManager.ArchTests` passes.

---

## Phase 1: `WorkflowManager.Core` — Domain Entities, ACL/ACE & Ports

### Tasks
1. Create **Workflow & Checkpoint** models in `WorkflowManager.Core/Workflows`:
   * `WorkflowDefinition`, `WorkflowInstance`, `Checkpoint`, `ApprovalTask`, `WorkflowStatus`, `ApprovalStatus`.
   * State transition rules and domain events (`WorkflowStartedEvent`, `CheckpointRecordedEvent`, `ApprovalRequestedEvent`, `ApprovalDecidedEvent`, `WorkflowCompletedEvent`, `WorkflowFailedEvent`).
2. Create **Identity & ACL/ACE** models in `WorkflowManager.Core/Security`:
   * `User`, `Group`, `GroupMember`, `Role`.
   * `AccessControlList` (`Acl`), `AccessControlEntry` (`Ace`), `SubjectType` (`User`, `Group`, `SystemRole`), `AclEffect` (`Allow`, `Deny`), `PermissionKey`.
   * Pure domain permission evaluation logic supporting group membership and hierarchical scope inheritance (explicit `Deny` taking precedence over `Allow`).
3. Create **Audit** models in `WorkflowManager.Core/Auditing`:
   * `AuditEvent` capturing actor, tenant, correlation ID, action, target resource, outcome, and structured metadata.
4. Define **Core Interfaces (Ports)** in `WorkflowManager.Core/Abstractions`:
   * `IWorkflowRepository`, `ICheckpointRepository`, `IApprovalRepository`, `IAclRepository`, `IUserGroupRepository`, `IAclEvaluator`, `IWorkflowEngineAdapter`, `IBackgroundJobScheduler`, `IAuditWriter`, `IAiManagerClient`, `IClock`.

### Exit Criteria
* Unit tests in `WorkflowManager.Core.Tests` verify workflow state transitions and ACL/ACE allow/deny/inheritance rules with zero external dependencies.

---

## Phase 2: `WorkflowManager.Application` — Use Cases, Policies & Extension Hooks

### Tasks
1. Implement **Workflow & Checkpoint Use Cases** (`WorkflowManager.Application/Workflows`):
   * Create/update workflow definitions, start workflow instances (accepting `CorrelationId`, `ExternalEntityType`, `ExternalEntityId`, initial context), advance steps, record checkpoints, resume from checkpoints, and query status/history.
2. Implement **Approval Use Cases** (`WorkflowManager.Application/Approvals`):
   * Create approval tasks assigned to users or groups, approve/reject/delegate decisions, and resume or fail the parent workflow instance accordingly.
3. Implement **Security & Extension Hooks** (`WorkflowManager.Application/Security`):
   * `AclAuthorizationService` enforcing tenant isolation and permission checks across commands/queries.
   * `PermissionRegistry`, `IPermissionProvider`, and `IAclExtensionProvider` so upper domain systems (e.g., Task Management System) can register domain permissions and extend ACL resolution without modifying `Core`.
4. Implement **Job Scheduling Use Cases** (`WorkflowManager.Application/Jobs`):
   * Schedule recurring/delayed jobs and query job status through `IBackgroundJobScheduler`.
5. Add **Pipeline Behaviors** (`WorkflowManager.Application/Behaviors`):
   * Input validation, ACL/tenant authorization, correlation ID propagation, and audit event recording.

### Exit Criteria
* Unit tests in `WorkflowManager.Application.Tests` cover workflows, checkpoints, approvals, domain ACL extension hooks, and authorization failures.

---

## Phase 3: `WorkflowManager.Infrastructure` — PostgreSQL (`workflow_mgr`), Elsa & Hangfire

### Tasks
1. Implement **PostgreSQL Persistence** (`WorkflowManager.Infrastructure/Persistence`):
   * Configure EF Core / Npgsql with default schema **`workflow_mgr`**.
   * Create entity configurations, indexes, and migrations for `users`, `groups`, `group_members`, `acls`, `aces`, `workflow_definitions`, `workflow_instances`, `checkpoints`, `approval_tasks`, `audit_events`, and `outbox_messages`.
   * Implement repositories and transactional outbox persistence.
2. Implement **Elsa Workflows 3.x Adapter** (`WorkflowManager.Infrastructure/Engines/Elsa`):
   * Wire Elsa with PostgreSQL persistence and map Elsa definitions, bookmarks/checkpoints, and step signals to `IWorkflowEngineAdapter` and `WorkflowManager.Core` domain models.
3. Implement **Hangfire Adapter** (`WorkflowManager.Infrastructure/Engines/Hangfire`):
   * Configure Hangfire with `Hangfire.PostgreSql` and implement `IBackgroundJobScheduler` for recurring/delayed background jobs and retries.
4. Implement **Identity, Logging, Telemetry & AI Client** (`WorkflowManager.Infrastructure/Security`, `Observability`, `Integrations`):
   * Map OIDC/JWT claims and sync users/groups into `Core` security entities.
   * Configure **Serilog** (PostgreSQL sink) and **OpenTelemetry** tracing/metrics with correlation IDs.
   * Implement a typed `IAiManagerClient` calling the external AI Manager Service over authenticated HTTP/gRPC.

### Exit Criteria
* Integration tests against PostgreSQL verify migrations, repository CRUD, ACL queries, checkpoint persistence, and Hangfire job execution.

---

## Phase 4: `WorkflowManager.Client.Contracts` — Public SOA Contracts & Client SDK

### Tasks
1. Define public request/response DTOs, pagination models, status enums, permission key constants, and real-time event payloads.
2. Provide a clean typed HTTP/SignalR client wrapper (`WorkflowManagerClient`) that consuming services, Blazor, and Flutter clients can use without referencing `Infrastructure`, Elsa, or Hangfire.

### Exit Criteria
* `WorkflowManager.Client.Contracts` builds cleanly with zero internal engine or ORM references.

---

## Phase 5: `WorkflowManager.Service.Api` — REST API, SignalR Hub & Secured Hosting

### Tasks
1. Expose versioned REST endpoints (`/api/v1/...`) for workflow definitions, workflow instances, checkpoints, approvals, users/groups, ACL/ACE management, and background jobs.
2. Implement `WorkflowHub` (`SignalR`) with authenticated group/user subscriptions for real-time workflow status updates, checkpoints, approval requests, and high-priority alerts.
3. Configure OIDC/JWT bearer authentication, authorization policies, CORS, rate limiting, health/readiness endpoints, and a **secured Hangfire Dashboard** restricted to authorized administrators.

### Exit Criteria
* API endpoints and SignalR hub authenticate requests, enforce ACL/ACE permissions, emit audit events, and pass smoke/integration tests.

---

## Phase 6: `WorkflowManager.UI.Web` — Blazor Desktop Portal

### Tasks
1. Build Blazor views for office users and administrators:
   * Workflow definitions list/viewer and instance execution monitor with checkpoint timeline.
   * Approval inbox with approve/reject/comment actions and real-time SignalR updates.
   * User, group, and ACL/ACE management console.
2. Connect cleanly to `WorkflowManager.Service.Api` via `WorkflowManager.Client.Contracts` and OIDC authentication.

### Exit Criteria
* End-to-end desktop workflow flow works in browser: start workflow -> record/view checkpoint -> approve/reject task -> observe live SignalR update and audit log entry.

---

## Phase 7: Flutter Mobile Companion Integration Contract

### Tasks
1. Document and verify mobile-focused API & SignalR flows against `WorkflowManager.Service.Api`:
   * OIDC mobile login/token refresh
   * Executive approval queue & one-tap approve/reject actions
   * Key workflow/SLA status snapshots and real-time alert notifications
2. Keep mobile payloads lean and focused on high-value mobile interactions rather than full desktop admin screens.

### Exit Criteria
* Mobile client contract and authentication/approval/SignalR flow are verified end-to-end against `WorkflowManager.Service.Api`.

---

## Phase 8: Containerization, Security Hardening & Release Readiness

### Tasks
1. Create multi-stage `Dockerfile`s for `WorkflowManager.Service.Api` and `WorkflowManager.UI.Web`, and update `docker-compose.yml` for full local/containerized startup with PostgreSQL.
2. Audit secrets management (no hardcoded secrets), HTTPS/TLS enforcement, log redaction, ACL/ACE default-deny behavior, and outbox retry resilience.
3. Run full test suite (`Core.Tests`, `Application.Tests`, `ArchTests`, and integration tests) and verify clean build with zero warnings.

### Exit Criteria
* Containerized stack starts reliably, passes all tests and architecture checks, and is ready for consumption by upper domain systems (e.g., Task Management System) and pairing with Platform 2 (AI Manager).