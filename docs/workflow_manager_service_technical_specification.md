# Workflow Manager Service (Platform 1\)

## Comprehensive Technical Specification

**Document Version:** 1.0  
**Architecture Style:** Service-Oriented Architecture (SOA) \+ Clean Architecture  
**Primary Runtime Stack:** C\# / .NET, Elsa Workflows 3.x, Hangfire (`Hangfire.PostgreSql`), ASP.NET Core, SignalR, Blazor (Desktop Web), Flutter (Mobile Companion), Serilog (PostgreSQL Sink), OpenID Connect (OIDC), PostgreSQL (`workflow_mgr` schema)

---

## 1\. Executive Summary & Architectural Vision

The **Workflow Manager Service** is a self-contained, reusable foundation platform designed to manage business workflows, execution checkpoints, human-in-the-loop approval gates, scheduled/background jobs, core identity/access control (Users, Groups, Roles, ACLs, ACEs), real-time notifications, and immutable audit trails.

It is engineered to be consumed by higher-level domain applications (such as a Task Management System, CRM, or ERP) and paired with a separate **AI Manager Service** (Platform 2\) over explicit contracts—without leaking workflow engine internals, job scheduler types, or database tables into calling applications.

### 1.1 Key Design Principles

* **Clean Architecture (Strict Inward Dependencies):** `WorkflowManager.Core` has zero dependencies on frameworks, ORMs, workflow engines, schedulers, or external services.  
* **SOA Service Boundary:** Exposes versioned APIs, real-time SignalR streams, and shared client contracts so consumers can interact with it as an isolated service (and optionally host/wire components cleanly when needed) with its own `workflow_mgr` PostgreSQL schema.  
* **Foundation Security with Domain Extensibility:** Base identity (`User`, `Group`, `Role`) and access control (`AccessControlList` / `AccessControlEntry`) reside inside the foundation core and can be inherited and extended by upper systems via domain permissions and ACL providers.  
* **Decoupled AI Boundary:** The Workflow Manager orchestrates workflow state and calls the AI Manager via explicit contracts when an AI/agent evaluation or routing step is needed; it does not manage model weights, complexity routing, or internal agent graphs.  
* **Purpose-Built Client Surfaces:** **Blazor** serves desktop organization users for heavy workflow management, approvals, and administration, while **Flutter** serves executives and focused mobile users for high-value, mobile-first actions over the same backend APIs and SignalR hub.

---

## 2\. System Context & Integration Boundaries

### 2.1 Upstream Consumers (Upper Domain Systems & Clients)

* **Domain Applications (e.g., Task Management System):** Own domain entities (e.g., `Task`, `Project`, `Sprint`) and pass correlation/entity references (`ExternalEntityType`, `ExternalEntityId`) when starting or advancing workflows. Register domain-specific permission keys and ACL rules on top of the foundation.  
* **Blazor Desktop Web Portal:** Provides workflow definitions, live instance monitoring, checkpoint inspection, approval inbox, user/group management, and ACL/ACE administration for organizational office staff.  
* **Flutter Mobile Companion App:** Provides focused mobile capabilities—primarily executive approvals, SLA alerts, status snapshots, and concise user actions—using the same REST endpoints, SignalR stream, and OIDC authentication.

### 2.2 Downstream & Peer Integrations

* **PostgreSQL (`workflow_mgr` schema):** Primary persistence store for workflow metadata, instances, checkpoints, approvals, users/groups/ACLs/ACEs, audit events, outbox messages, and Hangfire tables/schema as configured.  
* **AI Manager Service (Platform 2):** Invoked over authenticated API/contract calls when a workflow step requires AI analysis, decision support, or complexity-routed model execution.

---

## 3\. Solution Structure (Clean Architecture \+ SOA)

```
WorkflowManager/
├── src/
│   ├── WorkflowManager.Core/               # Pure C#, ZERO external dependencies
│   │   ├── Workflows/                      # WorkflowDefinition, WorkflowInstance, StepExecution,
│   │   │                                   # Checkpoint, ApprovalTask, WorkflowStatus, Domain Events
│   │   ├── Security/                       # User, Group, GroupMember, Role, AccessControlList (ACL),
│   │   │                                   # AccessControlEntry (ACE), PermissionKey, SubjectType,
│   │   │                                   # ResourceScope, AclEffect, InheritanceMode
│   │   ├── Auditing/                       # AuditEvent (Actor, Group, Action, Resource, Metadata)
│   │   └── Abstractions/                   # IWorkflowRepository, ICheckpointRepository, IApprovalRepository,
│   │                                       # IAclRepository, IAclEvaluator, IWorkflowEngineAdapter,
│   │                                       # IBackgroundJobScheduler, IAuditWriter, IAiManagerClient
│   │
│   ├── WorkflowManager.Application/        # Depends ONLY on WorkflowManager.Core
│   │   ├── Workflows/                      # Commands & Queries: CreateDefinition, StartWorkflow,
│   │   │                                   # AdvanceStep, RecordCheckpoint, CompleteWorkflow,
│   │   │                                   # GetInstanceStatus, GetCheckpoints
│   │   ├── Approvals/                      # RequestApproval, ApproveTask, RejectTask, DelegateApproval
│   │   ├── Jobs/                           # ScheduleRecurringJob, EnqueueJob, CancelJob, GetJobStatus
│   │   ├── Security/                       # AclAuthorizationService, PermissionRegistry,
│   │   │                                   # IPermissionProvider, IAclExtensionProvider,
│   │   │                                   # UserGroupService
│   │   └── Behaviors/                      # ValidationBehavior, AuthorizationBehavior, AuditBehavior,
│   │                                       # CorrelationIdBehavior
│   │
│   ├── WorkflowManager.Infrastructure/     # Depends on Application + Core
│   │   ├── Persistence/                    # EF Core / Npgsql targeting `workflow_mgr` schema,
│   │   │                                   # repositories, migrations, transactional outbox
│   │   ├── Engines/
│   │   │   ├── Elsa/                       # Elsa Workflows 3.x adapter (definitions, bookmarks,
│   │   │                                   # checkpoints, workflow execution mapping)
│   │   │   └── Hangfire/                   # Hangfire + Hangfire.PostgreSql adapter (recurring/delayed
│   │   │                                   # jobs, retries, dashboard auth configuration)
│   │   ├── Security/                       # ASP.NET Core Identity / OIDC claim & token integration,
│   │   │                                   # identity sync into Core User/Group
│   │   ├── Integrations/                   # Authenticated HTTP/gRPC client for AI Manager Service
│   │   └── Observability/                  # Serilog (PostgreSQL sink) + OpenTelemetry tracing/metrics
│   │
│   ├── WorkflowManager.Service.Api/        # SOA Service Host (ASP.NET Core + SignalR + OIDC)
│   │   ├── ControllersOrEndpoints/         # /api/v1/workflow-definitions, /api/v1/workflow-instances,
│   │   │                                   # /api/v1/approvals, /api/v1/acl, /api/v1/jobs,
│   │   │                                   # /api/v1/users-groups, /api/v1/audit,
│   │   │                                   # /api/v1/ai-invocations, /api/v1/mobile
│   │   ├── Hubs/                           # WorkflowHub (SignalR) for real-time state, checkpoints,
│   │   │                                   # approvals, and SLA/alert events
│   │   └── Hosting/                        # DI registration, auth/CORS/rate-limiting, health probes,
│   │                                       # secured Hangfire Dashboard mounting
│   │
│   ├── WorkflowManager.Client.Contracts/   # Public SOA DTOs, Permission Constants, Event Contracts,
│   │                                       # & Typed Client SDK (no Elsa/Hangfire/EF types)
│   │
│   └── WorkflowManager.UI.Web/             # Blazor Desktop Web App (MudBlazor / Fluent UI)
│                                           # Workflow Designer/Definitions, Instance & Checkpoint
│                                           # Inspector, Approval Inbox, Users/Groups & ACL Editor
│
└── tests/
    ├── WorkflowManager.Core.Tests/         # State machine & ACL/ACE inheritance unit tests
    ├── WorkflowManager.Application.Tests/  # Command/query, approval, & policy tests
    └── WorkflowManager.ArchTests/          # NetArchTest architectural dependency enforcement
```

---

## 4\. Core Domain Model & Security Architecture (ACL / ACE)

### 4.1 Workflow & Checkpoint Primitives (`WorkflowManager.Core.Workflows`)

* **`WorkflowDefinition`**: Unique key, version, name, description, schema/definition payload reference, active flag, tenant scope.  
* **`WorkflowInstance`**: Unique ID, `DefinitionId`, `Version`, `CorrelationId`, optional `ExternalEntityType` and `ExternalEntityId` (e.g., `"Task"`, `"1042"`), current state/step, status (`Draft`, `Running`, `WaitingForApproval`, `Suspended`, `Completed`, `Failed`, `Cancelled`), `InitiatedByUserId`, timestamps.  
* **`Checkpoint`**: Snapshot or bookmark record capturing `InstanceId`, `StepKey`, sequence number, state payload/reference, engine bookmark metadata, created timestamp, and resumability status.  
* **`ApprovalTask`**: Represents a human-in-the-loop gate tied to an `InstanceId` and `StepKey`, with assigned `UserId` and/or `GroupId`, status (`Pending`, `Approved`, `Rejected`, `Cancelled`, `Expired`), decision notes, and acted-by actor/timestamp.

### 4.2 Core Identity & Access Control (`WorkflowManager.Core.Security`)

Workflow operations require actor identity and permission checks:

* **`User`**: Internal/synced user record (`UserId`, `ExternalSubjectId`, `Username`, `Email`, `DisplayName`, `TenantId`, `IsActive`). The key of the row is the **tenant and the user**: the same `UserId` may exist in more than one tenant, and the user of another tenant is not this one.  
* **`Group` & `GroupMember`**: Organizational teams/departments/roles (`GroupId`, `TenantId`, `Name`, `ParentGroupId`, membership links to `UserId`). The key of a group is the tenant and the group, the key of a membership is the tenant, the group and the user, and the key of a role is the tenant, the user and the role — so a membership or a role of one tenant can never name a user of another one.  
* **`AccessControlList` (`ACL`)**: Scoped to a target resource (`ResourceType`, `ResourceId`, `TenantId`), supporting parent/hierarchical inheritance (`InheritFromParent = true/false`).  
* **`AccessControlEntry` (`ACE`)**: Individual rule inside an ACL:  
  * `SubjectType`: `User`, `Group`, or `SystemRole`  
  * `SubjectId`: Target user, group, or role identifier  
  * `PermissionKey`: Action identifier (e.g., `Workflow.Definition.Read`, `Workflow.Instance.Start`, `Workflow.Instance.Read`, `Workflow.Approval.Decide`, `Workflow.Acl.Manage`)  
  * `Effect`: `Allow` or `Deny`  
  * `Precedence`: Explicit deny overrides allow within effective evaluation rules

### 4.3 Inheritance & Extension for Upper Systems

1. **Hierarchical Scope Resolution:** Permissions resolve across scopes (e.g., `Tenant` \-\> `WorkflowDefinition` \-\> `WorkflowInstance` \-\> `Step/ApprovalTask`, or domain scope `Project` \-\> `Task`) when `InheritFromParent` is enabled.  
2. **Domain Permission Extension:** Upper systems implement `IPermissionProvider` to register domain-specific permission keys (such as `Task.Assign`, `Task.Transition`, `Board.Configure`) and `IAclExtensionProvider` to supply domain-level ACL context without altering `WorkflowManager.Core`. The list of an upper system belongs to the resource's own level, so it is read **before** the persisted lists of that level; when a persisted list shares that level, the level keeps its own rule of inheritance and a list that opts out of its parent ends the walk only after the entries of the upper system have been read.  

---

## 5\. Engine, Job Scheduler, & Real-Time Design

### 5.1 Elsa Workflows 3.x Adapter (`WorkflowManager.Infrastructure.Engines.Elsa`)

* Encapsulates Elsa workflow definitions, execution journals/bookmarks, pause/resume signals, and step execution inside the Infrastructure adapter behind `IWorkflowEngineAdapter`.  
* Maps Elsa execution progress into `WorkflowInstance` states, `Checkpoint` records, and `ApprovalTask` gates.  
* Prevents Elsa framework types from leaking into `WorkflowManager.Core`, `WorkflowManager.Application`, or `WorkflowManager.Client.Contracts`.
* **The engine is never driven inside the transaction of the platform.** The engine keeps its own tables and writes them with its own transaction, so a drive inside the transaction of the platform could leave the two apart: a commit that was refused after the engine ran left the engine's workflow over while the platform still waited for a decision that was never written. The order is therefore: the request writes its decision and **commits it**, the engine is driven afterwards, and the outcome of the engine is written and committed on its own. The five handlers that drive the engine (approve, reject, advance, resume, cancel) ask the coordinator (`EngineDriveCoordinator`), which owns that order.
* **A drive that fails does not undo the decision.** The decision of the platform is a fact; the engine is behind, and the workflow of the engine waits for a step that is not coming. The drive that is pending is recorded on the instance (`PendingDrive`) with the decision, so a job finds it even when the request that asked for it is gone, and it carries the moment the engine's workflow was last written before the drive — so the job tells a drive that never happened from a drive whose outcome was never written.
* **The job `engine.sync` closes the gap** (`EngineSyncJobHandler`, a job of the platform that the tenants may not schedule): it finds the workflows whose drive is pending, drives the engine again when the engine did not move, writes the outcome of the engine when it did, and closes the drive when the engine has no workflow for the instance. Every workflow of the batch is repaired in a scope of its own.
* The adapter reports the state of the engine's workflow (`GetStateAsync`) and whether a workflow was stopped (`CancelAsync`): a workflow of the engine that could not be stopped is a drive that did not happen, and the platform drives the engine again.

### 5.2 Hangfire \+ `Hangfire.PostgreSql` Adapter (`WorkflowManager.Infrastructure.Engines.Hangfire`)

* Handles recurring cron jobs, delayed reminders, SLA timeout checks, outbox dispatch/retry helpers, and maintenance tasks behind `IBackgroundJobScheduler`.  
* Mounts the Hangfire Dashboard under `WorkflowManager.Service.Api` protected by strict authentication and authorization policies (`Workflow.Admin` / authorized role).  
* Maintains a clear split: Hangfire schedules/executes background/recurring jobs; the workflow engine & `WorkflowInstance` state machine own workflow instance progression and checkpoints.
* Every job carries the **tenant** that scheduled it, and the tenant travels on every method of the scheduler's port: a one-off job keeps it as a parameter of the job, a recurring job keeps it beside the job in the storage of the scheduler, and the id of a recurring job carries the hash of the tenant — so two tenants that schedule the same job on the same cron get two jobs. The status of the job of another tenant is `Unknown`, and it cannot be cancelled. The jobs of the platform use the reserved tenant `__platform__`, which no caller holds.
* A job of a tenant is cancelled through `DELETE /api/v1/jobs/{jobId}` (behind the permission `WorkflowJobManage`); a job of another tenant is answered with a `404` and not with a `403`, so the caller learns nothing about a job it may not see.
* A batch that writes many items gives **every item a scope of its own** (`IJobItemScopeFactory` in `WorkflowManager.Core.Abstractions`), so a write that fails leaves that item behind it and not the items behind it.

### 5.3 Real-Time Streaming (`SignalR`)

* The hub lives at `/hubs/workflow`. Its handshake is a **POST** to
  `/hubs/workflow/negotiate?negotiateVersion=1`; the client subscribes with the hub
  method `SubscribeAsync`, and it receives the events with the client method
  `ReceiveWorkflowEvent`. The path and the names of the methods are in
  `WorkflowHubContract`, so the service and the clients cannot drift apart.
* `WorkflowHub` broadcasts scoped real-time events to authorized subscribers:  
  * `WorkflowStatusChangedEvent`  
  * `CheckpointRecordedEvent`  
  * `ApprovalRequestedEvent` / `ApprovalResolvedEvent`  
  * `ExecutiveAlertRaisedEvent` (used by Flutter mobile for high-priority escalations/approvals)
* The subscription joins the group of the tenant (`tenant:{tenantId}`) and the group of the user **of that tenant** (`tenant:{tenantId}:user:{userId}`), so two tenants that happen to call their user the same way do not hear each other's gates. Joining the group of a user asks for the permission to decide a gate (the permission to read the workflows of the tenant is enough as well); leaving asks no permission, because a caller whose permission was taken away must still be able to leave the groups it was in.

---

## 6\. Database Schema (`workflow_mgr` in PostgreSQL)

All service tables reside in the **`workflow_mgr`** PostgreSQL schema (isolated from other services and upper application schemas):

* `users` — Core user records and tenant/status metadata  
* `groups` — Organizational groups/teams and optional hierarchy  
* `group_members` — User-to-group memberships  
* `acls` — Access control lists tied to resource types/IDs and parent scope links  
* `aces` — Access control entries (`SubjectType`, `SubjectId`, `PermissionKey`, `Effect`)  
* `workflow_definitions` — Versioned workflow definitions and metadata  
* `workflow_instances` — Active and historical workflow runs, correlation IDs, external entity links, current status/step, and the drive of the engine that is still open (`PendingDrive`, a `jsonb`: the action, the target, the moment it was asked for and the state the engine was in before)
* `checkpoints` — Step checkpoints and engine resume/bookmark data  
* `approval_tasks` — Approval gates, assignees (user/group), decisions, and timestamps  
* `audit_events` — Append-only record of workflow transitions, approvals, ACL changes, and security/auth events  
* `outbox_messages` — Transactional outbox for reliable event publication and AI Manager invocation tracking  
* Diagnostic logs written via **Serilog (PostgreSQL sink)** (configured in a dedicated log table/schema per operational policy). The table belongs to the **platform**, not to the sink: the platform creates `workflow_mgr.logs` (its own migration, and a provisioner on the connection of the logs at the start of the host), the sink writes into it with `needAutoCreateTable: false`, and a table that is already there is left alone. The role of the logs therefore needs `USAGE` on the schema and `INSERT` on the table — nothing more — and a least-privilege deployment loses no log. A failure of the sink is not silent: Serilog's own `SelfLog` writes on the error stream of the process. The table grows with the traffic of the platform and is kept in shape by a **retention**: the platform's job `logs.retention` removes the rows older than a configured window (`Observability:LogRetentionDays`, fourteen days by default, a minimum of one) every day (`Jobs:LogRetentionCron`).  

---

## 7\. Security, Authentication, & Audit Requirements

* **Authentication:** OpenID Connect (OIDC) / JWT bearer validation in `WorkflowManager.Service.Api`, supporting interactive user sessions (Blazor/Flutter) and confidential service credentials (upper systems / AI Manager).  
* **Authorization:** Every use case in `WorkflowManager.Application` enforces permission checks via `IAclEvaluator` and tenant isolation (`TenantId` must match on all queries and mutations unless explicitly cross-tenant authorized).  
* **Auditability:** Every state change, approval decision, failed authorization attempt, and ACL/ACE modification emits a structured `AuditEvent` containing `EventId`, `TimestampUtc`, `TenantId`, `CorrelationId`, `ActorUserId`, `Action`, `ResourceType`, `ResourceId`, `Outcome`, and sanitized payload/diff details. The record of a request that went through is written **after** the transaction of the request is committed, so a record that cannot be written does not undo committed work; the failure of the record is reported and the answer of the request stands. A request that failed or was refused writes its record with the reason, and a record that cannot be written travels with the failure of the request instead of replacing it. A caller without a tenant still leaves a record, under the tenant `__unassigned__`.  
* **Transport & Secrets Security:** Enforce HTTPS/TLS everywhere, store secrets/connection strings in environment variables or a secret manager (never in source code), and sanitize sensitive fields from logs.

---

## 8\. Client Applications (Blazor Desktop & Flutter Mobile)

* **Blazor Desktop Web (`WorkflowManager.UI.Web`):** Designed for office staff, workflow designers, and administrators—supporting workflow creation/management, instance/checkpoint timelines, approval queues, and user/group/ACL management.  
* **Flutter Mobile App:** Designed for executives and focused mobile users—prioritizing fast approval actions, executive status/SLA views, push/SignalR alerts, and lightweight mobile-specific actions against the same `WorkflowManager.Service.Api` endpoints.

---

## 9\. Non-Functional Requirements & Deployment

* **Containerization:** Multi-stage Dockerfiles for `WorkflowManager.Service.Api` and `WorkflowManager.UI.Web` (or hosted deployment), orchestrated via Docker Compose for local/single-host setups and container orchestrators/Kubernetes for scaled environments.  
* **Observability:** OpenTelemetry traces, metrics, and correlation ID propagation across API requests, SignalR, Hangfire jobs, Elsa execution, and AI Manager calls. Every trace and every metric carries the name of the service as a resource attribute (`service.name`), so a collector that watches several services tells them apart. The OTLP endpoint is named by the deployment; the path of the signal (`/v1/traces`, `/v1/metrics`) is part of the endpoint, and an endpoint that already carries it is not given it twice.  
* **Testing & Governance:** Unit tests for Core and Application, integration tests against PostgreSQL, and `NetArchTest` rules enforcing Clean Architecture boundaries in CI. The formatting of the code is a gate of the pipeline as well (`dotnet format --verify-no-changes`), so a change that drifts from it fails there and not in the review of the next one.
* **Concurrency & Throttling:** The row of a workflow instance carries a concurrency token (`RowVersion`); a write that lost the race against another request changes no row and is refused with a conflict, and a write that breaks a uniqueness rule of the database is a conflict as well and not a failure. The rate limit of the platform is a number of permits per tenant and per minute, and it is read once when the host starts: a limit that is not a positive number stops the host with a clear message instead of throwing at the first request that is limited.