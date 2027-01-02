# WorkflowManagerService

Platform 1: a standalone workflow / approval / ACL platform that upper domain
systems (Task Management System, CRM, ERP) consume as a service, and that pairs
with Platform 2 (AI Manager) over explicit contracts.

**Authoritative design docs are in `docs/` — read them before changing architecture:**
- `docs/workflow_manager_service_technical_specification.md` — domain model, ACL/ACE resolution, `workflow_mgr` schema, integrations
- `docs/workflow_manager_service_execution_plan.md` — the phase plan (Phase 0 → 8). Follow it in order; do not skip ahead.

## Stack (verified — change the pins deliberately, don't drift)

| Concern | Choice |
|---|---|
| TFM | `net10.0`, SDK pinned to `10.0.301` by `global.json` (only SDKs 8/9/10 are installed — no .NET 11 SDK, so `net11.0` is impossible here) |
| Engine | Elsa Workflows **3.5.3** across the board (`Core`, `Runtime`, `Management`, `EntityFrameworkCore.PostgreSql`) — the EF-persistence line stops at 3.5.3, and Elsa 3.11 is the rewritten runtime that is *not* compatible with it |
| Jobs | Hangfire + `Hangfire.PostgreSql` `1.21.1` |
| Persistence | EF Core `10.0.16` + `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4`, schema `workflow_mgr` |
| API | ASP.NET Core + SignalR + OIDC/JWT bearer |
| UI | Blazor (`UI.Web`) + MudBlazor `9.16.0`. The Flutter mobile companion is a separate repo — only its API/SignalR contract lives here |
| Observability | Serilog (PostgreSQL sink) + OpenTelemetry |

## Commands

```bash
dotnet build                                   # whole solution
dotnet test                                    # all tests
dotnet test tests/WorkflowManager.ArchTests/WorkflowManager.ArchTests.csproj
dotnet test --filter "FullyQualifiedName~Core_must_not"    # one rule
docker compose up -d postgres                  # local PostgreSQL 16
docker compose exec -T postgres psql -U workflow_manager -d workflow_manager
```

- The solution file is **`WorkflowManager.slnx`** (new .NET 10 XML format), not `.sln` — `dotnet sln` commands need the `.slnx` name.
- `dotnet add package` accepts **one** package per call; several packages in one call are silently dropped.
- Versions live in `Directory.Packages.props` (Central Package Management), never in a `.csproj`.
- `TreatWarningsAsErrors=true`: warnings fail the build, and NuGet audit findings (NU1903) fail it too. Fix the version — do not suppress the warning.
  - `Serilog.AspNetCore` is pinned to `10.0.0`, not `11.x`: the 11.x line pulls `Microsoft.Extensions.* 11.0.0` (a `net11.0` build) and with it the vulnerable `System.Text.Json 11.0.0`.
  - `Microsoft.Bcl.Cryptography`, `Microsoft.Extensions.Validation`, `System.Text.Json` are pinned as transitive fixes for GHSA-jhxf-6qff-p2jg / GHSA-rqwp-67g9-2w53.

## Clean Architecture — enforced by tests, not by convention

`tests/WorkflowManager.ArchTests` (6 rules) fails the build if any of these break:

- `Core` → no `Application` / `Infrastructure` / `Service.Api` / `UI.Web` / `Client.Contracts`, and no Elsa, Hangfire, EF Core, Npgsql, Serilog, ASP.NET Core
- `Application` → no `Infrastructure` / `Service.Api` / `UI.Web`, and no engine or ORM types
- `Client.Contracts` → no Elsa, Hangfire, EF Core, and no internal layers
- `UI.Web` → no direct `Infrastructure` reference

The rules assert on raw assembly references, so a leak fails even when no type consumes it yet. `Core` carries **zero** package references — keep it that way.

Layer map: `Core` = domain + ports · `Application` = use cases + policies · `Infrastructure` = EF/Elsa/Hangfire/OIDC/Serilog/OTel · `Service.Api` = REST + SignalR + hosting · `Client.Contracts` = public DTOs and events only.

## Local PostgreSQL

- `cp .env.example .env`, then `docker compose up -d postgres`. The `workflow_mgr` schema is created by `docker/postgres/init/01-create-workflow-mgr-schema.sql`.
- Init scripts run **only on a fresh volume** — use `docker compose down -v` to re-trigger them.
- `POSTGRES_PASSWORD` deliberately has no default: compose fails fast when `.env` is missing rather than starting with a guessable credential.
- The roles of the split (`docker/postgres/init/02-create-runtime-roles.sql`) are created by the same initialisation, with the passwords of `.env` (`WM_RUNTIME_PASSWORD`, `WM_LOGS_PASSWORD`). **A volume that was created before the split has no roles**: the stack needs a fresh volume (`docker compose down -v`) or the roles have to be created by hand, and a password that was changed is changed by the deployment itself (`ALTER ROLE`).

## Domain semantics that are easy to get wrong

The domain rules below are fixed by the spec and are covered by `Core.Tests`. Read them before touching the ACL evaluation or the state machine.

- **Deny overrides Allow, always** — an explicit `Deny` beats an `Allow` from *any* scope, including a more specific one. This is not the "most specific scope wins" rule; do not implement it that way.
- **Two hierarchies, evaluated separately** — the platform chain (Tenant → Definition → Instance → Step/ApprovalTask) and the domain chain (an upper system's Project → Task) are independent. Each is evaluated on its own and then combined: a deny in either one denies. A chain with no matching entry has no opinion — it does not veto the other chain.
- **Scope chains are ordered most-specific-first** and inheritance stops at the first scope that does not inherit from its parent. All lists of one scope belong together and are considered together.
- **Group membership expands to ancestor groups** — a member of "Junior Devs" is also treated as a member of its parent "Devs", so a group-level entry covers the whole subtree.
- **Default deny**: no matching entry anywhere denies the request. Lists belonging to another tenant are ignored.
- **Domain events are raised by aggregates** and drained by the Application layer after the unit of work. `WorkflowInstance` publishes `ApprovalRequestedEvent`; `ApprovalTask` publishes `ApprovalDecidedEvent` — neither publishes both.
- **A cancelled workflow ends its gates with it** (`ApprovalTask.Cancel(reason, cancelledAtUtc, tenantId, correlationId)`): the gates that are still pending are ended in the same unit of work as the workflow itself, and each end is published as an `ApprovalDecidedEvent` — a gate nobody may act on any more has to leave the queue of the clients. The gate carries no tenant of its own, so the caller passes the tenant and the correlation of the workflow it belongs to.
- **The AI Manager contract DTOs live in Core** (`IAiManagerClient`, `AiEvaluationRequest/Result`), because the port is defined in Core and `Client.Contracts` must not reference Core. Phase 4 exposes the public client-facing shape separately.
- `Core` layout: `Workflows/` (entities, state machine, events) · `Security/` (identity, ACL/ACE, pure evaluation) · `Auditing/` · `Jobs/` (the failures of the background jobs) · `Abstractions/` (ports).

## Application layer

- **Pipeline order** is set by each behavior's `Order` (lower runs first, outermost): `Audit` (5) → `CorrelationId` (10) → `Validation` (20) → `Authorization` (30) → `UnitOfWork` (40) → handler. The audit behavior wraps the others, so a denied or failed request is still recorded.
- **A request that does not go through undoes the work it did outside the transaction** ✓ (`RequestCompensation`): the engine keeps its own tables and writes them with its own transaction, so its workflow is alive while the platform's row is not. The start of a workflow registers a compensation that stops the engine's workflow, and the unit of work behavior runs it when the handler threw or the commit was refused. Without it the engine's workflow waits for a step that is never coming (`OrphanedEngineWorkflowTests` proves it through the real host: a correlation id that is too long for the column makes the database refuse the write, and the engine's workflow is stopped instead of waiting).
- **Authorization** applies to any request implementing `IAuthorizableRequest`: it checks the permission *and* the tenant (the actor's tenant must match the resource's tenant). A denial throws `AuthorizationDeniedException`.
- **A request that touches a resource must implement `IAuthorizableRequest`** — otherwise the behavior skips it and the request runs with no permission at all. The two requests that publish a definition (`CreateWorkflowDefinitionRequest`, `UpdateWorkflowDefinitionRequest`) did not, so any authenticated user could publish a workflow of any tenant; they now ask for `Workflow.Definition.Write`. The one request that asks for no permission is the one that writes the identity of the caller (`SyncUserIdentityRequest`), and the endpoint fills every field of it from the token, so a client cannot make it write somebody else's identity.
- **The scope of a request does not drive the evaluation** — the chain does. The repository builds it from the resource type and id of the request (the lists of that resource) plus the list of the tenant, most specific first; the evaluator applies the inheritance of the chain and stops at the first scope that does not inherit from its parent.
- **The walk that builds the chain never crosses the border of the tenant** ✓: the *parents* of a resource (the instance of a gate, the definition of an instance) are resolved through the rows of the tenant of the caller (`AclRepository.ResolveParentResourceAsync`), so the chain of a tenant cannot name the parents of a resource of another tenant — and a list of the tenant of the caller that names such a parent is therefore never consulted. The resource the caller names itself is its own business (the list of the caller for it is read), and the chain of the tenant that owns the resource is unchanged: the walk stops at the border and not before it.
- **Approval rules**: approving releases the instance (it resumes and the engine continues), rejecting fails the parent instance with the reason recorded, delegating reassigns the task and keeps it pending.
- **Extension hooks**: `IPermissionProvider` (register domain permission keys) and `IAclExtensionProvider` (contribute domain access control entries) live in `Application/Security` and are resolved from DI. An upper system that implements them in-process references the **Application** assembly; a system that only integrates over REST/SignalR uses `Client.Contracts` instead. The job handlers are the third hook: the port `IWorkflowJobHandler` lives in `Core/Abstractions` beside the port of the dispatcher, and a handler that carries no marker of the platform (`IPlatformInternalJobHandler`) is a job the tenants may schedule.
- **Domain events are not published to the clients yet** — the audit behavior writes one request-level audit record per request, and the outbox carries the events to the dispatcher. Broadcasting them over SignalR is Phase 5.
- **The audit record of a request that went through is written after the commit** ✓: the audit behavior is the outermost of the pipeline, so its record is written after the transaction of the request has been committed. A record that cannot be written then does not undo work that was committed — the failure is logged and the answer of the request stands. A request that failed or was refused writes its record with the reason, and a record that cannot be written travels with the failure of the request (`failure.Data["auditFailure"]`) instead of replacing it. A caller without a tenant still leaves a record: the tenant of the record is `AuditEvent.UnassignedTenant` (`__unassigned__`).
- **A request that names no resource of its own still leaves a record** ✓: the record names the resource the request touched, and a request that touches no resource of its own — a list, a sweep, a read of a whole collection — names an **empty** id. `AuditEvent.Create` used to refuse such an id, the record was never written, the audit behavior caught the failure of the write, the request succeeded and the trail said **nothing** about it. The rule is in the **domain** and in one place: `AuditEvent.NoResourceOfItsOwn` (`__no_resource__`) is substituted for an empty id, beside `AuditEvent.UnassignedTenant` (`__unassigned__`) — the two placeholders are the same kind of fact: something the record has to carry so that it can exist at all. The requests that touch no resource of their own name the **collection** they belong to (`ocr-jobs`, `ocr-index`, `ai-runs`), and a rule of the **architecture** (`AuditResourceTests`) says that every request of the application layer names a resource — the collection it belongs to, or the resource the caller hands it. The card is `WM-132` and it is **Verified**.
- **The entries of the domain of an upper system come first** ✓: the list that `IAclExtensionProvider` contributes belongs to the resource's own level, so it is placed **before** the persisted lists of that level. When a persisted list sits on that level as well, the level keeps its own rule of inheritance (`Explicit`), and a list that opts out of its parent ends the walk — but not before the entries of the upper system have been read. When the list of the upper system is alone on its level, it does not end the walk (`Hierarchical`) and the lists of the parents are still consulted.
- **A key that is published twice is a conflict**: `CreateWorkflowDefinitionHandler` refuses a key that the tenant has already published (`DomainConflictException`, a `409`) — the version of a definition is published by the update, which reads the definition that is there. A write that breaks a uniqueness rule of the database is translated by the unit of work into a `WorkflowConcurrencyException`, so two requests that publish the same key at the same time are a conflict and not a `500`.
- The Application layer may reference exactly two packages: `Microsoft.Extensions.DependencyInjection.Abstractions`, for the request dispatcher, and `Microsoft.Extensions.Logging.Abstractions`, for the audit behavior to report a record that could not be written. Everything else it needs lives in Core.

## Infrastructure layer

- **The repositories do not commit.** They track changes; the `IUnitOfWork` of the request commits them, so the state change, the outbox message and the audit record of one request share one transaction. `UnitOfWorkBehavior` is the **innermost** behavior (order 40 — the audit behavior at 5 is the outermost) and commits after the handler succeeded.
- **The state of an aggregate is copied into the row when it is saved** — mutate the aggregate *before* saving it, never after.
- **Saving an aggregate twice in one request has to work**: the row of an aggregate that was added in this unit of work is not in the database yet, so the save looks in the change tracker first (`context.WorkflowInstances.Local`) and only then in the database. The query alone would add the row a second time, and EF throws ("another instance with the same key value is already being tracked").
- **The audit trail is written on its own connection** (`AuditWriter` uses the DbContext factory), so a request that was rolled back still leaves an audit record. A request-level audit record is written by the audit behavior, one per request.
- **The outbox carries the domain events**: `DomainEventOutbox` writes one message per event and clears the aggregate's events. The payload is serialized with the **runtime** type of the event — serializing the declared type silently drops the event's own fields.
- **The outbox carries the invocations of the AI Manager** ✓ (the specification asks for it, §6): `AiManagerInvocationOutbox` writes a message of the type `AiManagerInvocationRecorded` next to the events, and it is written in the transaction of the request that asked. A message that is a **record** and not a delivery has the status `Recorded`: the dispatcher only carries the `Pending` messages, so a record is never broadcast to the clients and waits in the outbox to be read. The record says that the platform asked, what kind of work it was, which model answered and how it went — the prompt and the answer are the caller's data, so the record says how big the prompt was and not what it said. The records are read through `GET /api/v1/ai-invocations` (behind `Workflow.Audit.Read`) and through the typed client. The record is written in the transaction of the request, so a request that was rolled back leaves no record of the call — the audit trail still has the request itself.
- **Elsa is 3.5.3 across the board** (`Core`, `Runtime`, `Management`, `EntityFrameworkCore.PostgreSql`). The persistence package stops at 3.5.3, and Elsa 3.11 is the rewritten runtime that is *not* compatible with it.
- **Elsa 3.5's supported entry point is the client API** (`runtime.CreateClientAsync(...)` then `CreateAndRunInstanceAsync`/`RunInstanceAsync`). `IWorkflowRuntime.StartWorkflowAsync` and `ResumeWorkflowRuntimeParams` are marked obsolete, and obsolete members fail the build here.
- **Elsa's `WorkflowStatus` only has `Running` and `Finished`** — the finer state (`Suspended`, `Faulted`) lives in `WorkflowSubStatus`.
- **Hangfire jobs are built from type + method + arguments** (`new Job(typeof(WorkflowJob), method, args)`), not from an expression: an expression that captures an instance is stored with an *empty* invocation and the job never runs.
- **Hangfire recurring jobs are dispatched through a void method**; the job's `Execute` method is the work itself.
- **The scheduler's queue is shared** — a job left behind by an earlier run is executed first. The integration tests truncate the scheduler tables before the execution test.
- **The Elsa *hosting* package is not used**: `Elsa.Workflows.Hosting` pulls `Newtonsoft.Json 11.0.1`, which is vulnerable (GHSA-5crp-9r3c-p9vr) and needs a transitive pin. The engine is wired through Elsa's module system instead, which needs no hosting package.
- **The integration tests need the local PostgreSQL** and are *skipped*, not failed, when it is not reachable: `cp .env.example .env && docker compose up -d postgres`.
- **The rows of the identity belong to their tenant** ✓: `users`, `groups`, `group_members` and `user_roles` are keyed by the tenant and the id (`TenantId` + `UserId` / `GroupId` / `RoleId`), and the foreign keys of the membership and of the role carry the tenant as well. The migration `20261220141553_TenantScopeIdentityKeys` is a **greenfield** change: it creates the rows of the identity with their tenant and it does not backfill a populated table. Two tenants that happen to call their user `user-1` are two different users now, and the group of one is not the group of the other.
- **A write that lost the race is refused** ✓: the row of the instance carries a token (`RowVersion`), and the aggregate carries the token of the row it was loaded with. `SaveInstanceAsync` writes that token as the *original* value of the row, so the database compares the write against it: a request whose write lost the race against another one changes no row and is refused with a conflict. The token advances by one with every write, and the aggregate learns the new token (`AcceptRowVersion`), so a second write in the same request is not a write that lost the race. A row that was added in this unit of work has no token to be compared against and is written as it is.
- **A batch of a job gives every item a scope of its own** ✓: the port `IJobItemScopeFactory` (and the `IJobItemScope` it hands out) lives in `Core/Abstractions`, and the Application layer owns the rule while the container owns the way a scope is built (`JobItemScopeFactory`). The handlers of the batches (`SlaCheckJobHandler`, `ApprovalExpiryJobHandler`) take a scope per item and resolve the context of the store from it, so a write that fails leaves that item behind it and not the items behind it.
- **A unique violation is a conflict, not a failure**: the unit of work translates a `DbUpdateException` that carries a PostgreSQL unique violation (`23505`) into a `WorkflowConcurrencyException`, so the caller is told that the write was refused instead of receiving an opaque `500`.

## Contracts layer

- **`Client.Contracts` stands alone**: it may not reference `Core`, `Application`, `Infrastructure`, the API or the UI, and it never references Elsa, Hangfire or EF Core. Every shared type — the status enums, the permission keys, the scopes — is therefore **defined twice**: once in `Core` (the domain) and once here (the contract). The values must stay identical; `Client.Contracts.Tests` pins the permission key values.
- **The platform has one catalogue of its permissions** (`PermissionKey.All` in the domain and `PermissionKeys.All` in the contract): a surface that lets a caller choose a permission offers the catalogue and not a list of its own, so a permission that is not offered can never be granted through that surface. A client stores the value of the contract in its access control entries and the platform compares those entries with the value of the domain, so the two catalogues have to hold the same permissions — an architecture test pins them to each other (`The_catalogue_of_the_domain_and_the_catalogue_of_the_contract_agree`).
- **The contracts are transport neutral.** The event payloads (`Events/WorkflowEvents.cs`) are plain records, so a client that does not speak SignalR can read the same shape. The .NET SignalR hub client belongs to the UI project, not here.
- **The typed client** (`WorkflowManagerClient`) takes an `HttpClient` and talks to `/api/v1`. A failure becomes an `ApiException` that carries the parsed `ApiError` body, so a caller can tell a denied request from a broken one.
- **Every endpoint answers with the shape of the contract** ✓: publishing a definition answered with `{definitionId, version}` while the client reads a `WorkflowDefinitionDto` - so the caller of the client got a definition with an empty id, and every step that followed it was refused. The publish answers with the definition now, and the test drives the typed client against the real host: the whole life of a workflow, the access control, the trail and the jobs.
- **A url of the client carries its page the right way**: a url that already has a query continues it with an `&`, and one that does not starts it with a `?`. A url that starts with an `&` matches no route, and the service answers *not found*.
- **The client can cancel a job** ✓ (`CancelJobAsync`): the request carries the id of the job and the tenant of the caller, and the platform answers with the job and whether it was cancelled. The job of another tenant is not there for the caller, so the request is answered with a `404`.
- The contracts may reference exactly one package: `Microsoft.Extensions.Http` (for the client registration). Keep it on the 10.0.x line.

## API host

- **The tenant comes from the token, never from the request body.** The endpoints take the tenant from the actor context, so a client cannot reach another tenant's data by sending one.
- **The tenant of the platform is reserved** ✓: `ActorClaims.TenantOf` reads the tenant of the token as `null` when the token claims `BackgroundJobTenants.Platform` (`__platform__`), so the tenant of the jobs of the platform is never the tenant of a caller. A token that claims it is refused like a token without a tenant.
- **The token is validated against a list of audiences and a tight clock skew** ✓ (CMS-P1-TS-001 §3, P1-T5): the identity provider issues a token for more than one audience — the backend-for-frontend and the platform — so the platform validates it against `Authentication:ValidAudiences` and not against a single audience. The single `Authentication:Audience` is the fallback for a deployment that names one and no list, and an entry of the list that is empty is not an audience. The skew is `Authentication:ClockSkewSeconds` (60 by default, tight on purpose — the hosts are NTP-synced): a token that is a little early or a little late is still accepted, and one that is beyond the skew is refused. A token whose audience is outside the list is refused with a `401`.
- **A token that does not say who the caller is is refused with a `401`** ✓ (P1-T5): the actor context is filled only when the token carries a subject and a tenant claim. A token that carries neither cannot be served for — the platform refuses it with a `401` instead of answering for a caller it cannot place. The claims are read as they are written: the tenant of the platform is a claim that is *present*, and it is refused further down, where the tenant of a caller is resolved and not here, where the claim is only checked for its presence. The data of one tenant is not there for another: a read or a write that names an aggregate of another tenant is answered with a `404` (the aggregate is not there), and not with a `403` that would say it is hidden.
- **The deployment of the CMS enforces the matrix of the caller classes** ✓ (CMS-P1-TS-001 §3 Appendix A, P1-T6): in the deployment of the CMS the routes a caller class may not reach are refused even when a request arrives anyway — the defence in depth of the proxy in front of the platform. The jobs of a tenant, the mobile surface of the platform and the dashboard of the scheduler are refused for every caller; the definitions, the instances, the approvals, the users, the groups and the permissions are relayed to an administrator only, and a caller that is present and is not an administrator is refused with a `403`; and a path that is not in the matrix is refused with the posture of default-deny, so the platform does not tell which of its paths exist. The routes of an ordinary user and the routes of the service principal pass through to the authorization of the platform, which checks the permission of the caller. The matrix is enforced only in the deployment of the CMS: the platform on its own serves its own portal and its own mobile companion, and the routes of those are not the routes of the CMS.
- **The record of a signature is created under the path of the records** ✓ (OBS-1, P1-T6): the matrix of the caller classes names `POST /api/v1/signatures`, and the route the platform serves is `POST /api/v1/signature-records` — the record of a signature is created under the path of the records and not under the path of the signatures. The discovery is recorded here so the task that adds the signature routes skips the creation: the route is there, and it writes the record into `workflow_mgr.signature_records`.
- **Every endpoint goes through the Application layer**, so the permission is checked on reads as well as on writes. An endpoint that reads a repository directly bypasses the ACL — that was a bug in the first version of the definitions endpoint.
- **The whole life of a workflow is proved through the API** (`WorkflowLifecycleTests`): a definition is published with the payload of `docs/workflow-definition-payload.md`, an instance is started, a gate is raised on it, the gate is decided from the mobile surface, the engine runs the workflow and the engine's own table shows it **finished** — while the platform's own row says **completed**. The API test host runs the real host, so the engine is wired in it.
- **The engine's workflow waits; the platform drives it.** `IWorkflowEngineAdapter.StartAsync` creates the workflow of the engine **without running it** (`CreateInstanceAsync`, not `CreateAndRunInstanceAsync`), so the platform can park the instance on a gate while the engine is still alive. The platform's steps are the signals that run it: `AdvanceAsync` and `ResumeAsync` call `RunInstanceAsync` on the engine's instance. Running the workflow at the start would leave the platform with a workflow that is over before the first gate is raised, and a gate could never be raised at all.
- **The platform follows the engine, and the outcome of the engine is data and not an exception.** The engine's calls return an `EngineOutcome` (the status and the reason); the `EngineOutcomeReconciler` applies it to the instance (`WorkflowInstance.ApplyEngineOutcome`): the engine finished → the instance is **completed**, the engine faulted → the instance **failed** with the reason the engine reported, the engine suspended → the instance is **suspended**. A fault used to be thrown as an exception, which rolled the request back: the instance stayed running for ever and every later call failed the same way.
- **A suspended workflow may end.** The state machine allows `Suspended → Completed` as well as `Suspended → Failed`: the engine decides whether a workflow runs on or ends, so a workflow the engine finished while the platform waited for it has ended.
- **A rejected gate stops the workflow of the engine** (`IWorkflowEngineAdapter.CancelAsync`): the engine's workflow waits for the platform's steps, and those steps are not coming when the gate was rejected. Without it the engine's workflow waited for ever. The failure of the workflow is published as an event of its own, not only kept in the platform's own tables.
- **The engine has no opinion when it has no workflow** for an instance (`InstanceExistsAsync`): the platform keeps its own state instead of failing the request with a 500 and rolling back a decision that had been made.
- **A workflow that has ended cannot be resumed**: the engine would not run it again, so the request answers with a conflict instead of pretending the workflow was continued.
- **The adapter addresses the engine's instance by its own id** (`instance.RequireEngineInstance()`), never by the platform's id of the instance: the two are different ids, and the engine refuses a workflow instance it does not know (`WorkflowInstanceNotFoundException`).
- **The middleware order matters**: the actor context is filled *after* the token has been validated, otherwise `HttpContext.User` is still empty and the request has no actor.
- **Minimal API parameters need a default** (`int pageNumber = 1`): a required parameter that the query does not carry is a binding failure, and a binding failure is a 400 with an *empty* body.
- **The traces and the metrics leave the process only when a collector is named** (`Observability:OtlpEndpoint` ✓, the protocol in `Observability:OtlpProtocol` ✓): without an exporter they were collected and dropped, which is the same as not collecting them at all. The stack names the collector in its environment (`OBSERVABILITY_OTLP_ENDPOINT` ✓).
- **The operator's guide lists the variables of the stack** (`.env.example` ✓): the ports, the origin the API lets a browser call it from, the identity provider and the collector were not in it.
- **The path of the signal is part of the endpoint**: an exporter whose endpoint is set by hand does not add it, so the endpoint of the traces ends in `/v1/traces` and the endpoint of the metrics in `/v1/metrics`. An exporter that posts to the root of the collector is heard by nobody.
- **The telemetry carries the eleven fields of the specification and nothing else** ✓ (§5, `TelemetryFieldAllowList` + `TelemetryScrubProcessor`): the collector of a deployment exports only `correlation_id`, `trace_id`, `span_id`, `http.method`, `http.route`, `http.status_code`, `service.name`, `tenant_id`, `reservation_id`, `error.code` and `duration_ms` - every other attribute of a span is dropped **before the export**, by a processor that runs on the end of the span and before the exporter reads it. A payload - a prompt, a body, a subject, a recipient, an email, a file name, the text of an OCR, a PIN - is never on the allow-list, so it never reaches the telemetry; the attributes of the HTTP instrumentation that the specification does not name (`url.path`, `net.peer.ip`, `http.scheme`) are dropped with it. `TelemetryScrubTests` drives the real pipeline into a fake collector and reads the export back.
- **The trace of the caller continues the trace of the platform** ✓ (§5, W3C `traceparent`): the platform extracts the `traceparent` of the incoming request, so a trace that starts at the backend-for-frontend is one trace across the whole chain and not a new trace at every hop. The propagation is the W3C Trace Context one the OTel SDK carries by default. `TraceParentTests` sends a `traceparent` and reads the trace of the served span back.
- **The correlation id the caller sends holds the shape of the specification** ✓ (§5, `^[A-Za-z0-9._:@-]{1,128}$`): a header that carries a character outside the shape - a newline, a space, a slash - is not carried, and the request keeps the id of its trace. The correlation id ends up in a log line and in a column of a row, so the shape is the one the specification names and not a looser one.
- **The rate limit belongs to a tenant** ✓ (`RateLimiting:PermitLimit` per tenant and per minute ✓): the limiter was configured but **no endpoint asked for it**, so the platform limited nothing at all - and the limit it had would have been one counter for the whole platform, so a tenant that asked a lot would have taken the room of the others. The limiter runs after the token has been validated, so the partition is the tenant of the caller; the health probes are not limited.
- **The rate limit is read once, when the host starts** ✓: a limit that is not a number of permits is a mistake of the deployment, and the host says so at once (`InvalidOperationException` while the container is built) instead of throwing at the first request that is limited. A limit of zero or less stops the host.
- **The scheduler's storage belongs to the host**: the API creates it and hands it to the scheduler and to Hangfire, so the dashboard, the worker and the adapter all use one storage.
- **A background job commits its own work.** The unit of work of the request commits the state change, the events and the report together - and a job has no request pipeline around it, so a job that only saves never writes anything.
- **Every job of the scheduler runs in a scope of its own** (`ServiceProviderJobActivator.BeginScope` ✓): the activator of the platform resolved the job from the root of the container, and every scoped dependency of a job - the database context above all - became one instance that the workers share. Two workers then used the same context at once, and the round failed.
- **The activator of the platform is named in the options of the server** (`options.Activator` ✓), and not in the static `JobActivator.Current`: Hangfire overwrites the static one when it builds its global configuration, which happens when the server starts - after `Program.cs` runs. The server prefers the activator of its options over the static one. `JobStorage.Current` is the other way round: the host owns the storage and Hangfire reads it from there.
- **Two jobs that run at the same time never share the database context** ✓: the test runs them through the real Hangfire server and they work with the database at the same time. A job that shared a context fails with *"a second operation was started on this context instance"* - and Hangfire **retries** it, so the failure is only in the history of the job: the test reads the history as well as the state.
- **The rounds of the scheduler are a decision of the deployment**: the workers ask the storage for work every `Jobs:QueuePollInterval` (15 s), the scheduler moves the jobs whose time has come into the queue every `Jobs:SchedulePollingInterval` (15 s), and there are `Jobs:WorkerCount` (4) workers.
- **The scheduler keeps every recurring job in a hash of its own storage**, under the name `recurring-job:<id>`; the platform's own test reads that hash to prove the host scheduled its job.
- **The id of a recurring job is safe in a path**: the status of a job is read through a URL, and a cron expression is not safe in one - it carries a slash and spaces. The id is the name of the job and a hash of the expression it runs on.
- **The scheduler's job carries the events of the platform out** (`OutboxDispatchJobHandler`, the job `outbox.dispatch`): the events are written in the transaction of the request that raised them, and the job publishes the pending messages. The host schedules the job when it starts (`PlatformJobs`), and the technical specification puts the outbox dispatch among the things the scheduler handles. Without it the messages stayed in the table with the state `Pending` for ever and the hub never heard anything — the *completed* event was unreachable even after the platform learned to follow the engine. A message whose publisher fails stays pending and the next round tries it again; a host without a publisher leaves the messages alone instead of marking them as published and losing them.
- **The contract with the AI Manager is `POST api/v1/evaluations`** ✓: the platform asks for an evaluation with the prompt, the kind of work and the context, and reads the answer, the model and the metadata back. A failure is reported **in the result** and not thrown, so a workflow step can decide whether it is fatal.
- **A step of a workflow can ask the AI Manager for an evaluation** ✓: the advance of a step carries the instruction (the prompt, the kind of work, the context), and the platform asks the AI Manager over its contract. The platform never says which model is to answer - the routing of the models is the business of the AI Manager.
- **The answer of the AI Manager goes into the context of the step** (`aiEvaluation.output`, `aiEvaluation.modelId`), so the workflow can use it, and into the answer of the request. A failed evaluation **fails the step** by default (`fatalOnFailure`), and the workflow of the engine is stopped with it - it waits for a step that is not coming.
- **The instruction of the evaluation is defined twice** - once in the Application (the wire format of the service) and once in the contracts (the shape the client SDK sends) - and the test compares the properties of the two, so a property of the contract that the service does not read is caught.
- **The job of the platform is the first handler of the job mechanism**: a job scheduled through `/api/v1/jobs` used to fail with *no handler is registered*, because no `IWorkflowJobHandler` existed at all.
- **A job belongs to the tenant that scheduled it** ✓: the tenant travels on every method of the scheduler's port. A one-off job keeps it as a parameter of the job, a recurring job keeps it beside the job in the storage of the scheduler, and the id of a recurring job carries the hash of the tenant - so two tenants that schedule the same job on the same cron get two jobs. The status of the job of another tenant is `Unknown`, and it cannot be cancelled. The jobs of the platform use the reserved tenant `BackgroundJobTenants.Platform` (`__platform__`), which no caller holds. A job that carries no owner belongs to nobody: its status is `Unknown`, and the recurring jobs of the old id format are removed when the host starts, so the jobs of the platform do not run twice.
- **A job of a tenant can be cancelled** ✓ (`DELETE /api/v1/jobs/{jobId}`): the request asks for the permission `WorkflowJobManage` and carries the tenant of the caller, and the scheduler cancels the job. A job that belongs to another tenant is not there for the caller, so the request is answered with a `404` (`ResourceNotFoundException`) and not with a `403` - the caller learns nothing about a job it may not see. The job of the platform is cancelled by the host and not by a caller.
- **A job the platform cannot run is refused** ✓: a job name that no handler is registered for is refused with a `400` (`ValidationFailed`, the field `JobName`) before the job is scheduled - it used to be accepted and retried ten times by the scheduler. The catalogue of the known jobs (`IWorkflowJobCatalog`) is the list of the registered handlers, so an upper system that adds a handler in the process gets its jobs accepted as well.
- **A cron expression the scheduler cannot read is refused** ✓: the scheduler owns the dialect, so it is the one that refuses the expression - it raised a `500` that hid the reason. It raises the refusal as a fact about the request now (`InvalidCronExpressionException` in Core), and the request is answered with a `400` that names the field `CronExpression`.
- **The jobs of the platform are the host's business** ✓: `outbox.dispatch`, `sla.check`, `approval.expiry`, `logs.retention` and `engine.sync` serve *every* tenant - they carry the events out, report the workflows that are late, end the gates that waited for their deadline, remove the diagnostic logs that are too old to keep and drive the engine again for the workflows whose drive is pending - so a tenant may not schedule them. The rule is a port of its own in Core (`IPlatformJobOwnership`, implemented over the registered handlers), so the request and the scheduler ask the same question, and it is kept in two places: a tenant that asks for one is refused with a `400` that names the field `JobName`, and the scheduler refuses it as well (`PlatformInternalJobException` in Core, answered with the same `400`) - the rule is enforced in the one method that creates a job, so a path that creates one cannot step over it. The host schedules its own jobs under the reserved platform tenant, as before. A job of an upper system - a handler that carries no marker (`IPlatformInternalJobHandler`) - is scheduled by the tenants, like any other job the platform can run. The host checks the catalogue when it starts: two handlers that claim the same name stop the host.
- **The table of the diagnostic logs belongs to the platform** ✓ (`workflow_mgr.logs`): the sink created it on its own, and the statement that creates a table needs `CREATE` on the schema - a role that may only write to the logs could not write to them at all, and every log was lost without a word. The platform brings the table up instead - its own migration (`20261220161429_AddDiagnosticLogTable`) and a provisioner on the connection of the logs at the start of the host (`DiagnosticLogTableProvisioner`) - and the sink writes into a table that is there (`needAutoCreateTable: false`). A table that is already there is left alone, so a deployment that keeps its own shape keeps it. The role of the logs needs `USAGE` on the schema and `INSERT` on the table and nothing more, and the shape of the table is written down in one place (`DiagnosticLogTable`).
- **A failure of the sink is not silent** ✓: Serilog's own `SelfLog` writes on the error stream of the process, so a sink that cannot write is a line in the log of the container.
- **The trail of the platform has a database of its own, and the tests write theirs into their own** ✓: the deployment names it (`ConnectionStrings__WorkflowManagerLogs`), and a deployment that names none keeps the logs next to the data of the platform - an **empty name is no name**, so a host never fails to start over the empty value the configuration ships (`DiagnosticLogConnection.Resolve`). The host of the tests names the database of the tests: the configuration of the development names a database of its own, and a test that wrote its logs there would fill the trail of a stack the test does not own - and a deployment whose password does not authenticate (the CI) saw a host that could not start at all.
- **The diagnostic logs do not grow for ever** ✓ (`logs.retention`): the job removes the logs that are older than the window of the deployment (`Observability:LogRetentionDays`, fourteen days by default, a minimum of one) and the host schedules it every day (`Jobs:LogRetentionCron`). The store of the logs is a port of the core (`IDiagnosticLogStore`), so the job does not know how the table is written. The job is wired in the infrastructure and not in the application layer: the catalogue of the jobs resolves every handler, so a handler in the application layer would ask every host for the store.
- **The logs are removed in bounded batches** ✓ (`PostgresDiagnosticLogStore`): the removal is one statement per round (`LIMIT @batchSize` over `ctid`, five thousand rows), and the rounds are a loop of their own (`RemoveInBatchesAsync`) that reads the token **before** every round. A removal that is cancelled therefore stops between two rounds, and a round leaves no half-removed batch behind — it is one statement, and a statement either commits or does not. The whole backlog of a long outage is removed by more than one round, and the count the store returns is the count of the rows that are gone.
- **A gate that waited for its deadline is expired by a job of the scheduler** (`approval.expiry` ✓): the gate is expired, the workflow it held **fails** with the reason, and the workflow of the engine is stopped - it waits for a decision that will never come. The domain refuses to decide a gate that is past its deadline ✓, so the expiry and the decision cannot contradict each other.
- **The service level is checked by a job of the scheduler** (`sla.check`): a workflow that passed the service level of its definition and nobody moved it on is reported once, and the report goes to the clients of the tenant as an `ExecutiveAlertRaisedEvent`. The contracts have promised that alert since the beginning, and nothing raised it. A workflow without a service level has no due date, and a workflow that has ended is never reported.
- **The row of the instance carries a token** (`RowVersion`): it advances with every write, so a write that lost the race against another request changes no row and is refused with a conflict. Without it two requests could move the same workflow at the same time and the second one won — a gate on a workflow that had already ended.
- **A request that drives the engine writes its row first** ✓ (`IUnitOfWork.FlushAsync` ✓): the platform drove the engine before it wrote its own row, so two requests that raced drove the workflow two steps on while the row of the platform moved one. The write comes first now, so the request that lost the race never drives a workflow another request has already moved on.
- **The engine is never driven inside the transaction of the platform** ✓ (`EngineDriveCoordinator`): the engine keeps its own tables and writes them with its own transaction, so a drive inside the transaction of the platform could leave the two apart - a commit that was refused after the engine ran left the engine's workflow over while the platform still waited for a decision that was never written. The order is: the platform writes its decision and **commits it**, the engine is driven afterwards, and the outcome of the engine is written and committed on its own. All five handlers that drive the engine (approve, reject, advance, resume, cancel) ask the coordinator, so the order lives in one place.
- **A drive that fails does not undo the decision** ✓: the decision of the platform is a fact, and the engine is behind - the workflow of the engine waits for a step that is not coming. The request does not fail; it answers with the state the platform committed. The drive that is pending is recorded on the instance (`PendingDrive`, a `jsonb` column) with the decision, so a job finds it even when the request that asked for it is gone, and it carries the moment the engine's workflow was last written before the drive - the job tells a drive that never happened from a drive whose outcome was never written without asking a clock of two hosts.
- **The job `engine.sync` repairs the workflows whose drive is pending** ✓ (`EngineSyncJobHandler`): it is a job of the platform (a tenant may not schedule it), the host schedules it (`Jobs:EngineSyncCron`, `Jobs:EngineSyncBatchSize`), and it drives the engine again when the engine did not move, writes the outcome of the engine when it did, and closes the drive when the engine has no workflow for the instance. Every workflow of the batch is repaired in a scope of its own, like every other batch of the platform.
- **The round that drives the engine again leaves a drive that is still in flight alone** ✓: the platform commits the record of the open drive **before** it drives the engine, so the round sees a drive while the request that asked for it is still working on it. The round cannot tell such a drive from an abandoned one, so it leaves a drive that is younger than the window of the deployment (`Jobs:EngineSyncMinimumDriveAgeSeconds`, two minutes by default) to the request that asked for it - otherwise the engine runs the step twice and the request loses the race for its own workflow and answers with a `409` although its decision was committed. A deployment that wants the old behaviour sets the window to zero.
- **The engine is dispatched by a single active dispatcher** ✓ (CMS-P1-TS-001 §2, P1-T7): the timers and the dispatch of the engine run on **one** worker at a time, so two workers never dispatch the same workflow - the round of the platform (`engine.sync`) takes the lease of the dispatch (`dispatch_leases`, keyed `engine-dispatch`) before it works, and a round that finds the lease held by another worker leaves the dispatch to it and does nothing. The holder renews the lease with a heartbeat while the round dispatches, so a round that takes its time does not lose the lease; a worker that dies stops heartbeating and the lease expires after thirty seconds, so the dispatch is not lost with the worker that died. The lease is released when the round is done, so the next round takes it at once. The port is `IDispatcherLease` (Core/Abstractions) and the implementation is `PostgresDispatcherLease` (Infrastructure): the acquire is one statement (`INSERT … ON CONFLICT … WHERE expired OR holder = taker RETURNING`), so two workers that take the lease at the same moment get one holder and not two.
- **A write that lost the lease is refused** ✓ (`resource_fences`, CMS-P1-TS-001 §1.2, P1-T7): every protected write carries the fencing token of the lease it holds, and the row of the resource carries the fence (`resource_fences(resource_id text PK, fence bigint)`). The fence is incremented atomically when the lease is acquired, and a protected write is `UPDATE … SET …, fence = :token WHERE resource_id = :id AND fence <= :token` - a write whose token is behind the fence of the row changed no row and is refused, so a worker whose lease expired and whose fence moved on cannot write over the worker that holds the lease now. The port is `IResourceFenceStore` (Core/Abstractions) and the implementation is `ResourceFenceStore` (Infrastructure). The comparison is `<=` and not the literal `<` of the specification: the token the acquirer receives **is** the fence of the row after the acquire, so a write with the token of the current lease must go through and only a token that is behind the fence is refused. The failover is proved against the real database (`ResourceFenceTests`): a stale token is refused, the newer token goes through, and two acquires at the same moment get two distinct tokens.
- **The host of the tests does not run the jobs of the platform** ✓: every recurring job of the platform is scheduled with the cron that never fires (`ApiFactory.IdleCron`), the round that drives the engine included. A round that ran beside a test would read and write the tables of the tests in the middle of a test, and it took the row of a workflow away from the request that owns it.
- **The Hangfire dashboard is mapped with `MapHangfireDashboardWithAuthorizationPolicy(policy, pattern, options, storage)`** — the policy comes *before* the pattern, and the title is `DashboardTitle`, not `Title`.
- **The dashboard is only for the administrators** ✓ (`Roles.Administrator` in the contracts ✓): the dashboard shows the jobs of every tenant, so a caller without the role is refused. The role was in the code and in no contract, so an upper system could not know it.
- **The live channel is tenant-wide**: every client of a tenant hears the events of that tenant, and the finer access control of the platform is applied on the reads and not on the channel. The events carry an id, a state and a step - never the data of the workflow.
- **The Elsa runtime host is wired**: `AddWorkflowManagerEngine` builds Elsa's module (`services.CreateModule().UseWorkflowRuntime(...).UseWorkflowManagement(...)` and `feature.UseEntityFrameworkCore(persistence => persistence.UsePostgreSql(migrations, connectionString))`) and applies it to the container. The engine keeps its own schema (`Elsa`) with its own migrations, applied by the `DatabaseMigrator` beside the platform's.
- **The platform instance id is not the Elsa instance id.** Elsa generates its own id when a workflow starts, so the instance keeps it (`WorkflowInstance.EngineInstanceId`, set through `AttachEngineInstance` and read through `RequireEngineInstance`), and the adapter works on that id. `IWorkflowEngineAdapter.StartAsync` therefore returns the id the engine gave.
- **A definition's payload is a workflow of the engine, in the engine's own format** — the model the engine serializes a workflow to, with a **flat** identity (`id`, `definitionId`, `version` next to each other, *not* an `identity` object) and the workflow in `root`. The root activity names its type in a `"type"` property (not `"$type"`), and the name is what `ActivityTypeNameHelper` makes of the type — Elsa's own activities are shortened by their `[Activity]` attribute (`Elsa.Flowchart`, `Elsa.WriteLine`), not by the full .NET name. The format is written down in `docs/workflow-definition-payload.md`.
- **Only the engine can say whether a payload is a workflow it can run**, so the platform asks through a port (`IWorkflowPayloadValidator` in Core, `ElsaWorkflowPayloadValidator` in Infrastructure) and the rule lives in one place (`ElsaWorkflowPayload`): the payload is readable when the engine's own reader reads it **and** the workflow carries an activity.
- **A definition the engine cannot read is refused when it is published**: the request fails validation with a `400` that names the field (`DefinitionPayload`) and the reason. A definition that carries a broken payload anyway (one published before the platform asked) is refused when an instance of it is started, with a `409` (`UnreadableDefinitionPayload`) — the definition is the problem there, not the request.
- **The engine resolves an activity's type through its activity registry, and the registry is filled when the host starts** (a startup task describes the registered activity types). A container that is built but never started has an empty registry, and every activity of a payload becomes a `NotFoundActivity` — a placeholder, not an error, so a wrong payload fails quietly. The platform cannot tell an unknown activity type from a known one: that case is still quiet.
- **The engine does not register the activities of its own core assembly by default.** The module of the platform registers them (`AddActivitiesFrom<TMarker>()`, the marker type choosing the assembly that is scanned); without that, the flowchart of a payload cannot be read. `EngineWorkflowTests` proves both the read and the run.
- **The engine's tables live in the schema `Elsa`** — that is the engine's own default (`ElsaDbContextBase.ElsaSchema`) — while the tables of the platform live in `workflow_mgr`, so the two never collide. The engine's migrations are applied by the `DatabaseMigrator` beside the platform's.
- **The list of the tables of the platform is published** (`docs/platform-tables.json`): the services that write into the same database check their own table names against it, because a table of Platform 1 may not be reused — the table of the audit trail is the one exception, and it is extended in place. A test of the platform keeps the list in step with the model, so the list can never name fewer tables than there are. The **tables of the CMS are named apart** in the same file (`cmsTables`): the ones the platform stores and serves for the CMS — a table that the CMS creates for itself is named in neither list. A name that is in `tables` and **not** in `cmsTables` is a name of Platform 1 alone, and a table of the CMS may not take it. The list is the contract the other service checks against, so it has to be unambiguous — a name that is in both lists says nothing about who owns it (the card `WM-124`).
- **The engine's single-node tasks lock in a file, and the lock decides whether they run at all.** Elsa's own default puts the lock in `<working directory>/App_Data/locks`, and the image of the API runs as a user that may not write into `/app` — the lock then fails and the task that fills the activity registry **never runs**, which makes every published definition fail quietly. The platform points the lock at the temporary directory instead (`EngineServiceCollectionExtensions.LockDirectory`); `EngineLockTests` reproduces the failure with a working directory that cannot be written to.
- **Elsa's own migration creates the schema `Elsa`** (`CREATE SCHEMA "Elsa"`), so nothing has to create it before the migrations run.
- The API's own configuration lives in `appsettings.json` (no secrets) and `appsettings.Development.json` (local values); a deployment sets the connection string and the OIDC authority through the environment.

## Testing

- **The test projects run in parallel**, and two of them would truncate the same tables. Each assembly therefore has **its own database** (`workflow_manager_infrastructure_test`, `workflow_manager_api_test`), created and migrated by its own `TestDatabase` helper.
- **Reset the tables in `IAsyncLifetime.InitializeAsync`, never in the constructor** — xunit creates the instances of a test class *before* the tests run, so a reset in the constructor empties the tables of a test that is still running. A test that counts the rows of a table it did not fill resets it first: the tests of an assembly share one database, and the rows of another test are there.
- **The EF columns are PascalCase and quoted** (`"ResourceType"`, `"TenantId"`, `"Action"`). Hand-written SQL has to quote them.
- **The jobs of the scheduler are proved through the API**: a recurring job is scheduled and its status is read back. The status of a recurring job is looked up among the recurring ones - the storage reads the id of a job as a number, and the id of a recurring job is not one.
- **The scheduler of the host runs the jobs of the platform** ✓: the test schedules a job of the platform through the API and waits for the state of the job to change. The job is created by the activator of the platform, in a scope of its own.
- **The list of a scope is one list, and it holds exactly what was sent** ✓: publishing a list replaces its entries, so an entry that is not sent any more is gone and an entry that is sent again is not there twice. Publishing the same scope again publishes the same list, not a second one.
- **The editor of the access control is in the administration console** ✓: the console reads the chain of a resource, edits the list of the scope (an entry is added, an entry is taken away) and saves it. The typed client of the contracts can publish a list (`SaveAccessControlListAsync`) - it could only read them before. The console **names the resource before it saves the list of its scope**: the list is published at the path of the resource, and a list that names no resource is a list of no resource.
- **The editor offers every permission the platform knows** ✓: the dropdown of the permission is the catalogue of the contract, so a permission that the platform knows can always be granted here - it could not before, and two of them (`Workflow.Instance.Cancel` and `Workflow.Audit.Read`) could not be granted through the console at all.
- **The console shows the invocations of the AI Manager** ✓: the records of the calls the platform made are read next to the trail and are shown — the step that asked, the kind of work, the model that answered and the outcome. The prompt and the answer are the caller's data and are not shown: the record does not carry them.
- **The access control surface is proved through the API**: the list is saved, read back, and a deny beats an allow of the same chain ✓. A list that does not inherit stands alone: the scopes behind it are not consulted, not even for their denies - that is what the specification says, and it is a sharp edge of the editor.
- **The audit trail is read through the API** (`GET /api/v1/audit` ✓, behind the permission `Workflow.Audit.Read`): the trail was written by every request and **nobody could read it** - there was no read port, no endpoint and no contract. The records of the tenant are read on their own connection, so a record that belongs to a request that was rolled back is there too. The administration console shows the newest records.
- **The invocations of the AI Manager are read through the API** (`GET /api/v1/ai-invocations` ✓, behind the permission `Workflow.Audit.Read`): the platform asked the AI Manager and left no trace of the call. The record of a call says which model answered and how the call went, and it is read with the same permission as the trail.
- **The audit record says what was changed** ✓: a request that changes something says what it changed (`AuditDetails`), and a request that was refused or failed says why (`reason`). The details are a summary and never the payload itself: the payload of a definition is the source of the workflow, and the prompt of an AI evaluation is the caller's data.
- **The architecture tests hold the requests honest** (`tests/WorkflowManager.ArchTests/AuthorizationTests.cs`): every request of the application layer has to declare a permission (or be listed with the reason why it does not need one), and every permission it asks for has to be registered. Both rules name the offender when they break.
- The integration tests are skipped, not failed, when PostgreSQL is not reachable.

## Portal (Blazor)

- **The portal talks to the platform only through `Client.Contracts`.** It never references the Application or the Infrastructure layer, so every shape it uses has to exist in the contracts.
- **The hub's path and method names are part of the contract** (`WorkflowHubContract`): the service and the clients cannot drift apart.
- **A claim that the token does not carry stays `null`** (`ActorClaims` ✓): the endpoints refuse a caller without a tenant (`TenantOf()` ✓), and an empty string would slip past that refusal - the reads would filter on an empty tenant and the writes would store rows of an empty tenant. The authorization refuses a caller without a tenant as well ✓.
- **The hub reads the claims of its connection, not the actor of the request.** A hub invocation runs in the scope of the connection, and the actor of the request is filled in the scope of the request: the two are not the same. A hub that read the actor joined **no group at all**, and the client heard nothing. `ActorClaims` is where both the middleware and the hub read the tenant and the user, so they cannot drift apart.
- **The group of a user carries its tenant** ✓ (`tenant:{tenantId}:user:{userId}`): two tenants that happen to call their user `user-1` do not hear each other's gates. Joining the group of a user asks for the permission `WorkflowApprovalDecide` (the permission to read the workflows of the tenant is enough as well), so a caller with neither hears nothing. Leaving asks no permission: a caller whose permission was taken away must still be able to leave the groups it was in.
- **The payload of an event is parsed once** ✓: a message carries several properties, and parsing it again for each of them is work for nothing.
- **The payload of an event is read without caring about the case.** The payload is written in the conventions of the web (camelCase) and the name of the property of the event is the name of the property in the code: a lookup that wanted the code's spelling found nothing, and every event of the hub carried an empty id and a default status.
- **A page of the portal leaves the live channel when it goes.** The connection lives in the scope of the circuit, not of the page, so a page that subscribes and never unsubscribes adds a handler on every visit - and the inbox reloads once per handler.
- **Every state change of a workflow is reported** ✓: the domain raises an event for the start, the completion, the failure, the suspension, the resumption and the cancellation, and the publisher turns each of them into the event of the contract. A workflow that waits or that is cancelled used to change its state in silence: the clients kept showing the old one.
- **A workflow can be cancelled** (`POST /api/v1/workflow-instances/{id}/cancel` ✓, behind the permission `Workflow.Instance.Cancel`): the status `Cancelled` was in the domain and nothing could reach it. The cancellation ends the instance, stops the workflow of the engine - it waits for a step that is not coming - and says why.
- **The events of the contract share one method, so the payload says which event it carries** (`WorkflowEvent.EventType` ✓, read by `WorkflowEventReader` ✓). Without it a client that knows one shape reads every event as that one: the portal showed an alert as a change of state. And a client registers its handler for the payload, not for a shape: the base of the events is abstract, and a message cannot be read into an abstract type.
- **`AddWorkflowManagerClient` returns the `IHttpClientBuilder`**, so the host attaches its own handler: `AddWorkflowManagerClient(address).AddHttpMessageHandler<BearerTokenHandler>()`.
- **The token handler is a transient service**, not a typed client — `AddHttpClient<BearerTokenHandler>()` would demand an `HttpClient` in its constructor.
- **A `DelegatingHandler` built outside the pipeline needs its own `InnerHandler`** — otherwise the handshake fails with "The inner handler has not been assigned".
- **The portal has its own tests** ✓ (`tests/WorkflowManager.UI.Web.Tests` ✓, bUnit ✓): the administration console renders, it reads the groups and the trail of the tenant, and the editor of the access control adds an entry and saves the list with it. bUnit pulls AngleSharp 1.2.0, which has a known vulnerability - the version is pinned to the patched line (1.5.0 ✓), and the browser calls of the components are answered by the test (`JSRuntimeMode.Loose` ✓).
- **The console of a stack without an identity provider says who it is** ✓: it acts as the single user of the development token, so it says that user and not that nobody is signed in.
- **The identity provider is optional.** Without an authority and a client id the portal runs open; the platform still checks the permissions of the token that is sent.
- **The token of the user does not travel with the page** ✓: the prerendered page is delivered to the browser, so only an opaque handle is written into it and the token stays in the memory of the server (`CircuitTokenHandoff`: a handle is good once - it is taken away when it is read - and it is good for a minute). The state of the page itself is read through a port of the portal's own (`IComponentStateStore`, over the `PersistentComponentState` of the framework), so the values that travel with the page can be read in a test.
- **The editor of the definitions publishes and updates** ✓: the page posts a key that is new and puts a key that is there, and it carries the description and the service level of the definition. The payload it starts from is a workflow the engine can read (the `StarterPayload` of the page), so a definition published from the console is not refused by the engine.
- The approval inbox holds its own note field: the contract's records are read-only, so `@bind-Value` cannot write to them.

### Running it locally

```bash
# the platform (5052 is the port of its own launch profile)
cd src/WorkflowManager.Service.Api
Authentication__SigningKey="local-dev-signing-key-long-enough-for-hmac-sha256" \
  ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5052 dotnet run --no-launch-profile

# the portal (the token is signed with the same key; 5031 is the port of its own launch profile)
cd src/WorkflowManager.UI.Web
Authentication__DevelopmentToken="<a token signed with the key above>" \
  WorkflowManager__BaseAddress="http://localhost:5052" \
  ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5031 dotnet run --no-launch-profile
```

The API's redirect to HTTPS is **production only**: in development it would break every call of a service that listens on HTTP alone.

- **The ports of the local development agree**: the platform listens on `5052` and the portal on `5031` - the ports of their launch profiles. The portal's fallback address for the platform is the address of the platform's launch profile, and the CORS of the platform names the origin of the portal. The three places used to disagree, so the portal talked to a port nothing listened on.

## Mobile surface

- **The alert of the contract** (`ExecutiveAlertRaisedEvent`) is what the check of the service level sends: the severity is *warning* and the message names the step the workflow waits at.
- **The mobile payloads are their own shape** (`Client.Contracts/Mobile`): `MobileApprovalDto`, `MobileWorkflowSnapshotDto`, `MobileDecisionRequest`. They are deliberately smaller than the desktop ones — a phone shows a queue of decisions, not the console.
- **The mobile routes are in the contracts** (`MobileRoutes`), so a client never guesses a path.
- **The service level comes from the definition** (`WorkflowDefinition.ServiceLevel`); an instance of it carries a due date (`WorkflowInstance.DueAtUtc`). The service level is given when the definition is published (`serviceLevelMinutes` ✓), and the definition reads it back ✓ — without it the instances of the definition have no due date and are never late. The snapshot reports `OnTrack`, `AtRisk` (due within four hours), `Breached`, `Finished` or `Unknown`.
- The mobile surface is `/api/v1/mobile`: the executive queue, the one-tap decision and the status snapshot. The group tree and the definition publisher stay on the desktop. The access control lists can be read and written through the API (`/api/v1/acl` ✓), and the desktop console **edits** the list of a scope: the chain is read, an entry is added or taken away, and the list is saved.
- **The one-tap decision reports the state of the workflow, not a guess.** The decision answers with the instance's own status, so a phone that decides a gate that ended the workflow is told so at once; the old answer was a hard-coded *running*, and the snapshot said *running* for a workflow that was over. `MobileSurfaceTests` proves the whole surface against the real host: the queue holds the gate, the decision ends the workflow, and the snapshot agrees with the decision.
- The flow, the claims and the events are written down in `docs/mobile-integration.md`.

## The shape of the deployment (`Deployment:Profile`)

The platform runs in more than one shape, and the deployment says which one it is
(`Deployment:Profile`, `platform` by default, `cms` for the platform of the
Correspondence Management System). The host reads it once, at the start.

In the `cms` profile:

- **The AI Manager of the platform is gone.** `IAiManagerClient`, the client itself and
  the record of its calls (`AiManagerInvocationOutbox`) are not registered, and
  `GET /api/v1/ai-invocations` is not a route. The CMS asks the AI Manager for itself,
  over its own signed contract, and the legacy path out of the platform (`POST
  api/v1/evaluations` with a key of its own) must not exist. The host **refuses to
  start** when the configuration names an AI Manager anyway.
- **A step that asks for an evaluation is refused** with the field `AiEvaluation`: the
  handler takes the client and the record as they are (`IAiManagerClient?`,
  `AiManagerInvocationOutbox?`) and refuses the request instead of failing on a
  dependency that is not there.
- **The dashboard of the scheduler is not a route**, and `/hangfire` answers *not found*.
- **The runtime creates nothing**: `Database:ApplyMigrations` must be `false` (the host
  refuses to start otherwise), the tables of the scheduler are not prepared at runtime
  (`Jobs:PrepareSchemaIfNecessary`), and the schema is brought up by the run of the
  migrator.

## The database of a deployment is split in two

- **The owner of the database is the role of the migrator.** It brings the schema up and
  it hands the rights over to the roles of the deployment.
- **The run of the migrator** (`dotnet WorkflowManager.Service.Api.dll --migrate`, or
  `Migrate:Only=true`) applies the migrations of the platform, the migrations of the
  engine, brings the table of the diagnostic logs up and **grants the roles their
  rights**. It serves no request, so it needs no identity provider.
- **The role of the runtime** (`Database:RuntimeRole`) reads and writes the data of the
  platform and creates nothing. **The role of the sink of the logs**
  (`Database:LogsRole`) writes into the table of the logs and reads it, and nothing else:
  it may not read the data of the platform, and it may not remove a log — that is the
  work of the platform, which does it with the connection of the maintenance
  (`ConnectionStrings:WorkflowManagerLogsMaintenance`, the connection of the platform by
  default).
- **The roles of the CMS Phase 1 baseline** (CMS-P1-TS-001 v3.3.6) join the split:
  `workflow_manager_migrator` (`Database:MigratorRole`) is the DDL role of the platform
  and a runtime pod never runs with it; `workflow_manager_audit_maintainer`
  (`Database:AuditMaintainerRole`) is the bounded role that keeps the partitions of the
  audit trail in step with the calendar — it creates, attaches and detaches the monthly
  partitions and it writes no row of the trail — and its credential is managed by
  OpenBao in a deployment (a 30 d rotated secret). `cms_bff_migrator` and
  `cms_bff_runtime` are the two roles of the backend-for-frontend: they hold the
  `cms_bff` schema alone, and the rights on it are handed over by the migrator of the
  backend-for-frontend and not by the platform — the platform grants nothing on a schema
  it does not own, and `DatabaseRoleMatrixTests` proves that the two roles hold nothing
  in the schemas of the platform and of the other services.
- **The roles are created by the initialisation of the database**
  (`docker/postgres/init/02-create-runtime-roles.sql` for the roles of the split and
  `docker/postgres/init/03-create-cms-phase1-roles.sql` for the roles of the baseline)
  with the passwords of the environment (`WM_RUNTIME_PASSWORD`, `WM_LOGS_PASSWORD`, and
  the optional `WM_MIGRATOR_PASSWORD`, `WM_AUDIT_MAINTAINER_PASSWORD`,
  `CMS_BFF_MIGRATOR_PASSWORD`, `CMS_BFF_RUNTIME_PASSWORD`). The script of the split
  refuses to run without its two passwords; the script of the baseline creates a role
  that names no password without `LOGIN`, and the deployment that manages the credential
  sets it itself. Both scripts revoke `CREATE` on the schema `public` from `PUBLIC`, and
  the run of the migrator locks the schemas of the platform down (`REVOKE ALL ... FROM
  PUBLIC`) and gives the default privileges that carry the rights of the runtime to the
  tables that come later.
- The stack of `docker-compose.yml` runs the three of them: `postgres` (the owner), the
  `migrate` run (the owner) and the `api` (the runtime role and the role of the sink).

## The audit trail is appended and never changed

- **The trail is split into one partition per month.** The table `workflow_mgr.audit_events`
  is partitioned by a `RANGE` on `"TimestampUtc"`, and the key of a record is the record
  **and** the moment of it (`(EventId, TimestampUtc)`) — a partitioned table needs the
  partition key in its key. The migration `20261224174319_RebuildAuditEventsPartitioned`
  rebuilds the table, carries the records over, and leaves the ten columns of Platform 1
  as they were.
- **Nothing changes a record.** A `BEFORE UPDATE OR DELETE` row trigger and a
  `BEFORE TRUNCATE` statement trigger refuse it, and the role of the runtime has only
  `INSERT` and `SELECT` on the trail and on every partition of it. The trail is the
  record of what happened: a trail that can be changed is not a trail.
- **PostgreSQL copies a trigger that fires per row to a partition and does not copy the
  one that fires per statement.** The trigger that refuses the emptying of the table is
  therefore given to **every partition** by name — otherwise a partition could be
  emptied while the table around it could not. The same is true of the row trigger of a
  partition that is created later: it is copied, and the one that is not, is given.
- **The partitions are created by the run of the migrator** (`AuditPartitionEnsurer`),
  because the runtime of a deployment that splits its database may not create anything.
  The window is three months back and twelve months forward; the rest of the calendar
  lands in the partition that takes what no month takes (`audit_events_default`).
- **A record of the default partition is never moved into the partition of its month**:
  the trail is appended, and a record that was written may not be changed — not even by
  the platform itself. The window is wide enough for the months that come, and a
  deployment that brings the schema up is the one that keeps the partitions in step with
  the calendar.
- **A test empties the trail by deleting its rows with the triggers off**, and not by
  truncating it: the trigger of a partition fires on a truncation of the table as well.
- **A connection that was opened with a role that is dropped stays in the pool**: the
  next test that opens one with a role of the same name gets a connection of a role that
  is not there any more (`invalid role OID`). The tests that drop a role clear the pools.

## The audit appends of the CMS

- **The backend-for-frontend appends the audit records of the CMS to the trail of the
  platform** (`POST /api/v1/cms-audit/events`, P1-T4): the trail is the trail of the
  platform, and the CMS writes to it through this route. The wire shape of the route is
  the one of the CMS (`snake_case`: `action`, `resource_type`, `resource_id`, `outcome`),
  like the routes of the correspondences themselves.
- **The append is idempotent** (`workflow_mgr.cms_audit_append_replay`): the key of the
  write (`Idempotency-Key`, required — a write without one is refused with a `400`) is
  claimed in the same transaction as the record, so a retry of an append that already
  went through answers with the record that is there (`replayed: true`) and writes no
  second one. The claim and the record are one fact: a claim without its record would
  answer a retry with an id that names no record, and a record without its claim would be
  written twice by a retry.
- **The caller is the service principal of the backend-for-frontend**, and the permission
  is a new key — `Workflow.CmsAudit.Append` — in the domain and in the contract of the
  clients, and the two catalogues are pinned to each other by a test. When the service
  principal acts on behalf of a human user it names that user in `X-Actor-Id`, and the
  platform validates the actor against the tenant of the token (through the projection of
  the identity) before recording him; a pure system call records `system:cms-bff`. An
  actor of another tenant is refused with a `400`.
- **The record of the request carries no subject and no body**, like every other record of
  a correspondence (Annex E): the record says the action, the resource and the outcome.
- **The partitions of the trail are kept in step with the calendar by a job of the
  scheduler** (`audit.partition-maintenance`, daily at `02:00 UTC`): the round
  pre-creates the months that come (the window of the ensurer is three months back and
  twelve months forward) and it gives every partition its triggers. The round runs with
  the connection of the platform, which is the connection that owns the schema in a
  deployment that does not split it. A deployment that splits its database names the
  connection that may create the partitions with
  `ConnectionStrings:WorkflowManagerAuditMaintenance`; the role of that connection must
  own the trail, because PostgreSQL refuses a partition of a table a role does not own.
  The role the baseline names for this work is the audit maintainer
  (`workflow_manager_audit_maintainer`), and it creates the partitions only once the trail
  is its own. A deployment that names no key keeps the partitions on the platform's own
  connection.
- **A record that lands in the partition that takes what no month takes is reported**:
  the round counts the default partition and warns when it holds a record — a record there
  is a record of a month that had no partition of its own when it was written. The record
  is never moved (the trail is appended), so the round reports the fact and the deployment
  alerts on it.
- **A round that fails is reported**: the failure is written to the log of the round and
  the round is left to fail, so the scheduler records it and tries it again — the
  deployment alerts on the failure the way it alerts on the records that land in the
  partition of the unknown.

## The directory of the HR/AD projection

- **The projection is read-only for a caller.** Two routes serve it —
  `GET /api/v1/directory/users` and `GET /api/v1/directory/org-units` — and no route
  writes into it. The platform refreshes it itself, when the identity of a person comes
  in.
- **The tables are the tables of the CMS** (`directory_users`, `directory_org_units` in
  the schema `workflow_mgr`): the platform stores them and serves them, and the names of
  the tables of the CMS are written down in the CMS itself (`CmsTableNames`). The list
  of the tables of the platform holds them, so the check of the names stays true.
- **The projection is refreshed by the sync of the identity**
  (`POST /api/v1/users-groups/sync`): the claims the platform reads are `org_unit_id`,
  `org_unit_name`, `org_unit_name_ar`, `parent_org_unit_id`, `manager_of` and
  `job_title`. A token without them fills the projection as far as the provider fills it
  in — a person without a unit is a person the platform does not know the unit of.
- **The wire shape of these routes is the one of the CMS** (`snake_case`:
  `display_name`, `org_unit_id`, `manager_of`, `page_number`, `total_count`,
  `has_more`), while the API of the platform is `camelCase`: the payloads of the CMS
  carry `[JsonPropertyName]` and the parameters carry `[FromQuery(Name = …)]`.
- **A parameter of a query without a default is required.** ASP.NET refuses a request
  that leaves a `bool` or an `int` out, and the answer is a failure of the request — the
  parameters of the directory carry the defaults of the contract (`page_number` 1,
  `page_size` 50, `include_inactive` false).
- **The manager of a person is optional.** Its absence is the fact that blocks the
  operation that sends a correspondence to the manager of its recipient, and it is not
  an error of the projection: the route answers the page either way.
- The permission of the directory is `Workflow.Directory.Read`.

## The reference numbers of the correspondences

- **The number is allocated once, on submit** (`POST /api/v1/ref-numbers:allocate`): a
  draft carries a non-sequence UUID placeholder that never burned a number of the
  sequence, and this request turns it into the final `DGS/...` reference. The same
  placeholder always yields the same number, so a submit that is retried cannot burn a
  second one.
- **The tables are the tables of the CMS** (`ref_number_sequences`,
  `ref_number_allocations` in the schema `workflow_mgr`): the sequence lives in the
  schema of the CMS and not in the BFF, so two submissions that arrive at the same time
  cannot interleave into one sequence.
- **The allocation is three steps in one transaction**: the placeholder is claimed, the
  sequence hands out the next number, and the number is written on the claim. The row of
  the sequence is locked by the update until the transaction of the request ends, so two
  requests are given two different numbers.
- **A repeated submit burns no number**: the claim is found before the sequence is
  touched at all.
- **A retried allocation answers the identical number for seven days** ✓ (P1-T8): the
  `request_key` of the allocation is the `Idempotency-Key` of the request, and the
  `ref_number_idempotency` store remembers the allocation it made for that key inside a
  seven-day window (`RefNumberIdempotencyStore.RetentionWindow`). A retried allocation that
  arrives inside the window answers the **identical** `DGS/...` reference and the identical
  `allocated_at_utc`, and it burns no second number of the sequence. The store is keyed by
  `(tenant_id, request_key)`, so the same key in two tenants is two allocations, and a key
  outside the window is a key the store does not remember. The placeholder claim remains the
  business-level guarantee underneath it: the store is what makes the **retry** answer the
  same number, and the placeholder is what makes the **submit** burn one.
- **The key of idempotency is required** (`Idempotency-Key`): a write without one is
  refused with a `400` before it touches anything (D11). The replay store of D11 itself
  lives in the CMS and is not built; the placeholder and the `ref_number_idempotency` store
  are what make this allocation idempotent.
- **The wire shape of this route is the one of the CMS** (`snake_case`:
  `correspondence_id`, `draft_placeholder`, `ref_number`, `sequence_name`,
  `allocated_at_utc`).
- **The permission of the allocation is `Workflow.ReferenceNumber.Allocate`** — a new
  key, in the domain and in the contract of the clients, and the two catalogues are
  pinned to each other by a test.
- **A placeholder that belongs to another correspondence is a conflict (`409`)**, and so
  is a second number for a correspondence that carries one: the reference of a
  correspondence is allocated once and never changes.

## The correspondences of the CMS

- **The platform owns the aggregate** (Annex A of the CMS): the table `correspondences`
  lives in the schema `workflow_mgr` and is one of the **tables of the CMS that the
  platform stores** — it is named apart in the published list of the tables
  (`cmsTables`), so a name of the platform is never taken by a table of the CMS.
- **The draft carries a placeholder, never a number**
  (`POST /api/v1/correspondences`): the placeholder is not of the sequence, so a draft
  never burns a number of the sequence, and the number is taken on submit and never
  before. The reference of a draft is the placeholder, and it is never rendered as a
  `DGS/...` reference.
- **The submit takes the number and moves the item** (`POST
  /api/v1/correspondences/{id}/submit`): the item leaves for `PendingSignature` when it
  leaves the organisation (outgoing, circular, decree) and for `InProgress` when it does
  not (incoming). A submit of an item that is not a draft is refused (`409`), and the
  number of the sequence is not touched a second time.
- **The level of the item never goes down**: the effective level is the higher of the
  level the item carries and the level that was asked for, so a downgrade sent by a
  client is ignored (§4.5).
- **The key of idempotency is required** (`Idempotency-Key`) and a write without one is
  refused with a `400` before it touches anything (D11). The replay store of D11 itself
  lives in the CMS and is not built.
- **The permissions are three new keys** — `Workflow.Correspondence.Create`,
  `Workflow.Correspondence.Read` and `Workflow.Correspondence.Submit` — in the domain and
  in the contract of the clients, and the two catalogues are pinned to each other by a
  test.
- **The wire shape of these routes is the one of the CMS** (`snake_case`), and the names
  of the payloads are the ones of the contract of the web client, so the
  backend-for-frontend relays them without rewriting them.
- **The record of the request carries no subject and no body**: the subject and the body
  are the data of the caller, and Annex E forbids them in the trail. The record says the
  kind of the item and its level, and nothing else.
- **What is not done yet**: the **delivery notes** of the dispatch — the bilingual receipts
  of the courier — are the rest of `M4-T1`, and the intake of a message by another
  installation of the CMS is not built either. The routes of the platform that the frozen contract of the CMS declares are
  the ones of Annex D; the routes of the correspondences are an **amendment that the
  owner of the plan owes** — the frozen contract of the boundary between the BFF and the
  platform names the reference numbers, the directory, the links, the OCR jobs, the OCR
  index, the AI runs and the audit trail, and not the correspondences themselves.

## The recall of a correspondence

- **The recall is race-safe** (`POST /api/v1/correspondences/{id}/recall`): an item may
  only be taken back while nobody has read it yet (`first_view_at IS NULL`). The row is
  written in **one statement** that carries the guards — the version, the state, the
  holder and the absence of a first view — so a read that wins the race and a recall
  that wins it cannot both happen. The one that arrives second changes no row and is
  refused with a `422` (the payload was fine; it is the state of the item that forbids
  the recall).
- **The opening of an item is recorded on the read** (`GET /api/v1/correspondences/{id}`):
  the item is opened for the first time by the officer who holds it. The officer who
  **created** the item does not open it for the first time — he reads his own item
  before he sends it, and that does not stop a later recall — and neither does an
  officer who does not hold it.
- **The opening does not change the version of the item**: the opening of an item is not
  a change of the item, and the tag the caller sends back in `If-Match` must not break
  because the item was opened.
- **Only the officer who sent the item may take it back**: the item goes back to him, as
  a draft. The officer who sent it is the officer the last transfer came from, or the
  officer who created the item when it was never transferred. The officer who holds the
  item may not take it back.
- **The number of the item is not taken a second time**: it was taken once, on the
  submit, and it never changes afterwards — and the placeholder of the draft is what
  makes the submit of a recalled item yield the same number.
- **The permission is a key of its own** — `Workflow.Correspondence.Recall` — in the
  domain and in the contract of the clients: the recall takes the item away from the
  officer it was routed to, so it is not the permission of the holder of the item.
- **The record of the request carries no subject and no body**, like every other record
  of a correspondence.

## The transfers of a correspondence

- **The routing is a table of the CMS** (`transfers` in the schema `workflow_mgr`): the
  platform stores it and serves it, and it is named apart in the published list of the
  tables (`cmsTables`).
- **The route is one write** (`POST /api/v1/correspondences/{id}/transfers`): the body
  names the kind of the transfer and the officer the item goes to, and the answer is the
  transfer as it was written.
- **The five kinds are the ones of the plan of `M2-T1`**: `send` (the item goes to the
  officer that is named), `to_manager` (the item goes to the manager of the officer who
  holds it), `send_back` (the item goes to the officer it came from),
  `advanced_transfer` (the item goes to another officer of another department, with a
  reason) and `direct_send` (the item goes straight to its addressee).
- **The send to the manager asks the directory**: the reader of the directory grew a
  `FindUserAsync` for it, and the manager of a person is the `ManagerOf` of its row.
- **The send back asks the table of the transfers**: the item goes to the `from_user_id`
  of the last transfer of the item, and there is nothing to send back when the item was
  never routed.
- **A draft is not routed**: the aggregate refuses it, and the refusal is a `409`.
- **An item that leaves the organisation is signed before it is sent**: the routing of
  an outgoing item, a circular item or a decree is refused until it is signed, and a
  `direct_send` skips the signature, so it is refused for such an item.
- **A refused routing answers `422`** and not the `400` of a payload that cannot be
  read: the payload was fine, and it is the state of the item — or the directory, or
  the table of the transfers — that forbids the routing. The `RoutingRefusedException`
  carries the field of the request that the refusal names, and the boundary answers
  with the code `ValidationFailed`.
- **The permission is a new key** — `Workflow.Correspondence.Transfer` — in the domain
  and in the contract of the clients, and the two catalogues are pinned to each other by
  a test.
- **The reason of the officer stays with the transfer** and not in the trail: Annex E
  forbids the text of the caller in the record of the request, so the record says the
  kind of the transfer and nothing else.
- **The wire shape of this route is the one of the CMS** (`snake_case`), like the routes
  of the correspondences themselves, so the backend-for-frontend relays them without
  rewriting them.
- **The route is not in the frozen contract** of the boundary between the BFF and the
  platform: it is an **amendment the owner of the plan owes**, like the routes of the
  correspondences themselves.

## The signature of a correspondence

- **The signature is the work of the platform** (Annex A of the CMS): the state machine
  belongs to the platform, and the backend-for-frontend relays. Two routes carry it —
  `POST /api/v1/correspondences/{id}/sign` (the PIN sign) and
  `POST /api/v1/correspondences/{id}/sign-and-send` (the sign and the sending in one
  write).
- **The rules of the aggregate** (`Correspondence.Sign` and `Correspondence.SignAndSend`):
  the sign leaves `PendingSignature` or `InProgress` for `Signed`, and the sign and send
  leaves `PendingSignature`, `InProgress` or `Signed` for `Sent`. **Only the officer
  who holds the item signs it** — the signature is his — and a refusal changes no row.
- **The item that is not signed yet is signed on the way**: the sign and send of an
  unsigned item goes straight to `Sent`, and the trail carries the signature **before**
  the sending. The item that is signed already is sent without a new signature, so **an
  item is signed once**.
- **A write that changed more than one thing leaves more than one record**: the answer
  of the write carries the records that are besides its own (`ICarriesAuditRecords`),
  and the behaviour of the trail writes them **after** the commit and **before** the
  record of the request — a record that says something that was rolled back is a record
  that lies.
- **The PIN is not the work of the platform**: it is the factor of the caller, and the
  backend-for-frontend owns it (D-24) — the hash of the PIN, the wrong answers and the
  lock are its own state, and the PIN never leaves it. The route of the platform is
  reached by the backend-for-frontend alone, and it is called only after the PIN was
  answered; the deployment keeps everybody else out (the allow-list of the hops of
  M1-T3).
- **The double submit signs once**: the item is in `Sent` after the first write, and the
  second write finds an item that may not be sent anymore — it changes no row, and the
  trail carries one sending. The answer is a `409` (the write is a conflict), and the
  **replay store of D11** — the one that would answer the second attempt with the
  stored answer — is still not built.
- **The permission is a new key** — `Workflow.Correspondence.Sign` — in the domain and in
  the contract of the clients, and the two catalogues are pinned to each other by a test.
- **The key of idempotency is required** (`Idempotency-Key`), like on every other write.
- **The record of the request carries no subject, no body and no PIN**: Annex E forbids
  the text of the caller in the trail, and the PIN never reaches this service.
- **The wire shape of these routes is the one of the CMS** (`snake_case`), like the routes
  of the correspondences themselves.
- **The routes are not in the frozen contract** of the boundary between the BFF and the
  platform: they are an **amendment the owner of the plan owes**, like the routes of the
  correspondences themselves.
- **What is not done yet**: the relay of the backend-for-frontend. It needs the caller,
  because the PIN is his — and the BFF cannot know the caller while the identity
  provider has not landed (M1-T4).

## The tracking and the signing history of a correspondence

- **The tracking of an item is the work of the platform** (D-8, D-15): the trail is the
  table of the CMS (`audit_events`), and the platform stores it and serves it. The
  backend-for-frontend relays. One route carries it —
  `GET /api/v1/correspondences/{id}/tracking` — and it answers with three things: the
  **transfers** that carried the item (oldest first), the **steps** it went through
  (newest first, in a page) and the **signing history** (the signature, and it is not
  paged).
- **The history of an item is not the trail of the tenant**: the trail records every
  request, and a record of a read is a record too. The steps of an item are an
  **allowlist** of the actions that are steps (`CorrespondenceHistory.Steps`), so an
  item that was read twenty times did not go through twenty steps, and an action that
  nobody thought of is not a step either.
- **A refused attempt is not a step of the item**: the history carries the records that
  succeeded, and a refusal is a matter of the trail of the tenant (which keeps it, and
  is read under `Workflow.Audit.Read`).
- **The signature is the signature**: the signing history is the record of
  `correspondence.signed` alone. The sending that came with it is a step of the item and
  not a second signature — an item is signed once (D-26).
- **The transfers are the spine of the item**: they are read from the table of the
  transfers (not from the trail), so the reason of the officer comes with them — and the
  reason stays with the transfer and not in the trail (Annex E).
- **The permission is the one of the item** — `Workflow.Correspondence.Read` — and not a
  new key: the history of an item says who did what to it, and a caller that may read
  the item may read what was done to it. The trail of the tenant keeps its own
  permission.
- **The read leaves a record of its own** (`correspondence.tracked`), and that record is
  **not** a step of the item — so the tracking of an item does not grow every time
  somebody looks at it.
- **The record of the creation points at the item it created**: the request of the
  creation carries the identity of the item, because a record that names no item is in
  the trail of no item. The trail of an item starts at its creation.
- **The records of the notes and of the attachments are not steps of the item**: they
  are addressed to the note and to the attachment, and those are read on their own
  routes. The record of a link is on the side that created it.
- **The wire shape of the route is the one of the CMS** (`snake_case`), like the routes
  of the correspondences themselves: the query of the page of the steps is
  `page_number` and `page_size`, and not the camelCase of the routes that Platform 1
  reused as they are.
- **The route is not in the frozen contract** of the boundary between the BFF and the
  platform: it is an **amendment the owner of the plan owes**, like the routes of the
  correspondences themselves.
- **What is not done yet**: the relay of the backend-for-frontend, and the amendment
  for the web client.

## The links between two correspondences

- **The links are a table of the CMS** (`correspondence_links` in the schema
  `workflow_mgr`): the platform stores it and serves it, and it is named apart in the
  published list of the tables (`cmsTables`).
- **The routes are the ones of the frozen contract**: the contract of the boundary
  between the BFF and the platform names the links, so
  `POST /api/v1/correspondences/{id}/links`, `GET /api/v1/correspondences/{id}/links`
  and `DELETE /api/v1/correspondences/{id}/links` are served under the names the
  contract gives them, and no amendment is owed for them.
- **The three kinds** are the ones of Annex B: `related`, `reply_to` and `forward_of`.
- **The link of two items of the same matter is symmetric**: the pair is stored in a
  **canonical order** (the smaller identifier first), so the same pair is stored once
  whichever side created it, and the row is shown from either side — the list matches
  the row on the item **or** on the item it points at.
- **The kinds of the answers keep the order the caller gave**, and a **chain of answers
  may not close on itself**: an item that answers another one, and the other one answers
  it in turn, is refused with a `422`.
- **An item may not point at itself**, and the target must be **visible** to the caller:
  the refusal does not say whether the item exists.
- **The protection of a link is computed at read time** as the higher of the levels of
  the two items (§4.5): it is never a stored value, so raising the protection of one
  side raises the protection of the link.
- **The link is removed and not flagged**: the movement log is the record of what
  happened, and it carries the removal (`correspondence.linked` and
  `correspondence.unlinked`).
- **The permission** is a new key — `Workflow.Correspondence.Link` — in the domain and
  in the contract of the clients, and the two catalogues are pinned to each other by a
  test.

## The boxes of the caller

- **A box belongs to a caller and not to a table**: the boxes are computed from the item
  and from the user who holds it, so the items of another tenant and the items of another
  holder are in no box of the caller.
- **The four boxes of the first stage** (`GET /api/v1/boxes`): `inbox`, `drafts`, `sent`
  and `archive`. The box of an item follows its state - a draft is in the drafts, an item
  that is worked on is in the inbox, an item that was sent is in the sent, an archived
  item is in the archive - and the items are the newest first. The three other boxes of
  the caller are the two that need a membership of their own and the hidden box.
- **The count never changes with the level of an item** (§4.5): the count of a box is the
  count of the caller, and an item of a level the caller may not see is not counted and
  is not in the list.
- **The level is a default-deny**: a `Secret` or a `Restricted` item is only in the list
  when the caller is cleared **and** asks for it on that call with `include_restricted`.
  The clearance is a permission of the platform - `Workflow.Correspondence.ReadRestricted` -
  so it is granted and revoked like any other one, and a caller that does not hold it is
  refused with a `403` that does not say whether such an item exists. The ask is audited:
  the record says which box was read and whether the ask was made, and nothing about the
  items themselves.
- **The hidden box is served now** (the stage that owns the flag and the scheduler that
  gives the hidden items back, `M4-T2`): it is the seventh box of the caller, and a
  hidden item is in no other box of its holder. See "The hidden box of the caller" below.
- **The CCed box and the Follow Up box are served now** (the second piece of `M2-T2`):
  they need a membership of their own, and the membership is the row that says that the
  item is in the box of the caller. See "The two boxes that need a membership" below.
- **The routes are not in the frozen contract** of the boundary between the BFF and the
  platform: they are an **amendment the owner of the plan owes**, like the routes of the
  correspondences themselves.

## The two boxes that need a membership

- **The two boxes are the `cced` and the `follow_up`** (the second piece of `M2-T2`): they
  do not follow from the state of the item and from the user who holds it, so they follow
  from the **memberships** of the caller - the rows that say that the item is in the box
  of the caller.
- **The membership is one table of the CMS** (`correspondence_memberships` in the schema
  `workflow_mgr`, named apart in the published list of the tables as a table of the CMS):
  the row carries the tenant, the item, the officer and the kind of the membership (`cc`
  or `follow_up`), and the pair (item, officer, kind) is written once.
- **The frozen model of Annex B names no table of the membership**: the boxes of the
  first stage that need a membership need a row of their own, and the row is a table the
  platform stores for the CMS. The gap is written down in the ledger of the CMS (D-22),
  and the owner of the plan still owes the amendment.
- **The holder of an item may watch it** (`POST /api/v1/correspondences/{id}/follow-up`):
  the rule of Annex A is "any holder", and the state of the item does not change - the
  item is in the Follow Up box of the caller, and it stays there after it leaves his
  hands. Watching the same item twice writes one membership.
- **The caller may leave an item he was copied on**
  (`POST /api/v1/correspondences/{id}/dismiss-cc`): the guard of Annex A is "CC membership
  exists", so a caller who was never copied on the item has nothing to leave, and the
  refusal is a `422`. The membership is **removed and not flagged**: the movement log is
  the record of what happened.
- **Nothing copies an officer on an item yet**: the frozen model names no action that
  creates a CC membership - the kinds of a transfer are `send`, `to_manager`,
  `send_back` and `advanced_transfer`, and none of them names a copy. So the CCed box is
  served empty, and it is empty **honestly**: no CC membership exists. The gap is
  recorded in the CMS, and it is the work of the owner of the plan.
- **The permissions are keys of their own** — `Workflow.Correspondence.DismissCc` and
  `Workflow.Correspondence.FollowUp` — in the domain and in the contract of the clients,
  and the two catalogues are pinned to each other by a test.
- **The hidden box is served now** (the stage that owns the flag and the scheduler that
  gives the hidden items back, `M4-T2`): it is the seventh box of the caller. See "The
  hidden box of the caller" below.

## The search and the dashboard of the CMS

- **The search runs over the OCR of the documents** (`GET /api/v1/search`): the words are
  looked for in the clean text of the pages, so a word that was only written on a scanned
  page is found. The route is not in the frozen contract of the boundary between the BFF
  and the platform: it is an **amendment the owner of the plan owes**, like the routes of
  the correspondences themselves.
- **The search covers the boxes of the caller** and nothing else: the items he holds and
  the items he was copied on or watches. A search never sees the items of another holder,
  and it never sees the items of another tenant.
- **The rule of a box is written down once** (`CorrespondenceBoxRules` in the domain): the
  store that reads a box, the store that searches over the boxes and the store that counts
  the days of the dashboard read the same rule, so an item that is in the inbox of the
  caller is the item a search finds in the inbox, and it is an item the dashboard counts.
  The same holds for the rule of the level (`CorrespondenceLevelRules`).
- **The words are matched two ways** and a hit is a row that one of them found: the vector
  of the row holds the words of the page, and the trigram of the text holds the words that
  the OCR read wrongly. The two halves are read in parallel by the database (`BitmapOr` of
  the two scans), and the trigram half needs a word of three characters at least.
- **The folding of the Arabic is one function of the database**
  (`workflow_mgr.normalize_arabic(text)`, IMMUTABLE, STRICT, PARALLEL SAFE): the text of
  the index and the words of the query are folded by it, so the two cannot drift apart.
  There is no second implementation in the code of the platform — a word that is written
  with the hamza of the alef or with the marks of the pronunciation is found when it is
  looked for without them.
- **The extension lives in the schema of the platform** (`pg_trgm` in `workflow_mgr`), so
  a statement names its operators and its classes with the schema
  (`OPERATOR(workflow_mgr.%>)`, `workflow_mgr.gin_trgm_ops`).
- **The folded text is a column of its own** (`FoldedText`, generated by the folding
  function), and the trigram index is over it. The column is **generated**, so the
  database computes it with the very function that folds the words of the query and the
  two cannot drift apart. The column is not a matter of taste: an index over an
  *expression* has no statistics of its own, so the planner guesses how many rows the
  trigram matches and reads the whole table when it guesses wrong — the guess cost
  300–500 ms on a corpus of a hundred thousand pages, and the column with its statistics
  costs 3–150 ms on the same corpus and on the same questions.
- **The query is folded in the database and not in the code of the platform**, in a
  separate round-trip: the folded words travel as a plain parameter, because an
  expression on the side of the operator is not a value the index of the trigram can be
  used for.
- **The snippet is the passage of the page that holds the words** (`ts_headline`): the
  words of the caller are the ones the snippet is built from, and the passage names the
  page it was found in.
- **The level is a default-deny** (§4.5): the level of the item and the level of the row
  of the index are both read, and a row of a level the caller may not see is left out
  unless the caller is cleared and asks for it with `include_restricted`. The clearance is
  the permission `Workflow.Correspondence.ReadRestricted`, and a caller that does not hold
  it is refused with a `403` that does not say whether such an item exists. The ask is
  audited, and the record says nothing about the words that were looked for.
- **The dashboard carries the counts of the boxes and the charts of the last period**
  (`GET /api/v1/dashboard`): the counts are the counts of the caller, and the charts are
  read from the facts the platform holds — the items that were **created** on a day, and
  the items that **left the office** on it. Every day of the period is a point, even the
  days that hold nothing.
- **The route of the dashboard is not in the frozen contract** either: it is an
  **amendment the owner of the plan owes**, and the frozen contract declares no
  `include_restricted` for it — the clearance is described and the parameter is not, so
  the parameter is an amendment too.
- **The permission of both routes is `Workflow.Correspondence.Read`**, and the
  `include_restricted` of both is `Workflow.Correspondence.ReadRestricted`.
- **The time of the search is written down, not asserted** (the benchmark of the store):
  on a corpus of a hundred thousand pages the search answers in **3 ms** for a word that
  is rare, in **17 ms** for a word that names one page, and in **140–580 ms** for a word
  that is in tens of thousands of pages — the last one is the cost of *counting* and
  *ordering* that many rows and not the cost of the index. A test that asserts a time
  fails the build when the machine is slow, so the number is written to the output of the
  test and a reader reads it.

## The hidden box of the caller

- **The hidden box is a flag and not a state** (Annex A: `Hide / Restore`): the state of
  the item does not change, and the item leaves the boxes of its holder for the hidden
  one. The flag belongs to the **holder**: the officer the item was copied on and the
  officer who watches it do not hide it, and a caller that is not the holder is refused
  with a `422` that names the field.
- **A hidden item is in no other box of its holder**: the inbox, the drafts, the sent
  **and the archive** do not hold it. The archive held the hidden items before the hidden
  box existed — it does not hold them any more.
- **The hidden box is the seventh box of the caller** (`hidden`): `GET /api/v1/boxes`
  answers with it, and the counts of the dashboard carry it. The rule of the boxes lives
  in one place (`CorrespondenceBoxRules`), so the store that reads a box, the store that
  searches over the boxes and the store that counts the days of the dashboard read the
  same rule.
- **A search does not reach the hidden box**: the caller hid the item, and a search that
  found it would bring it back to a box he never asked for. A search that names the hidden
  box is refused with a `400` that names the field, and a search that names no box covers
  every box of the caller but that one (`CorrespondenceBoxes.Searchable`).
- **The route is `POST /api/v1/correspondences/{id}/hidden`** (`hidden`,
  `hidden_until_utc`), and the key of the write is required (D11). The route is not in
  the frozen contract of the boundary: it is an **amendment the owner of the plan owes**
  (`A-24`).
- **The permission is a key of its own** — `Workflow.Correspondence.Hide` — in the domain
  and in the contract of the clients: the hidden box is a box of the holder, and hiding an
  item is not the transfer, which moves the item to another officer. The two catalogues
  are pinned to each other by a test.
- **The item comes back by itself** (`correspondence.hidden.restore`, a job of the
  platform, every five minutes by default): the round gives back the items whose moment
  has passed, and the holder gives an item back by hand. A moment that has passed is
  refused with a `422` that names the field, and an item that is hidden **without** a
  moment stays hidden until it is restored by hand.
- **The round restores every item on its own**, in a scope of its own, and it writes a
  record in the trail (`correspondence.restored`) after the commit — a record that says
  something that was rolled back is never written.

## The outbox of the mail of the CMS

- **The table is a table of the CMS** (`email_outbox` in the schema `workflow_mgr`, named
  apart in the published list of the tables as a table of the CMS). The name is the one
  of the frozen specification (D3): `email_outbox` and **never** `outbox_messages`,
  which belongs to the outbox of the platform itself - the collision rule of the frozen
  specification, and the two outboxes are two different things.
- **The states are the ones of the frozen specification**: `queued -> sending -> sent |
  failed`, a failed message is tried again (`failed -> sending`) or given up on (`failed
  -> dead_letter`), and `sent` and `dead_letter` are the two states nothing comes out of.
- **The claim is one statement**, and it takes the rows with `FOR UPDATE SKIP LOCKED`:
  two workers that run at the same time never carry the same message out, and a worker
  that finds the row locked does not wait for it. On the claim the row becomes
  `sending`, its number of tries grows by one, and it holds a **lease**.
- **The lease is the recovery**: a worker that dies leaves the lease of its message
  behind, and the message is carried out again when the lease is over. The delivery is
  therefore **at least once**, and the identity of the mail is the key of the write that
  queued it - it travels as the `Message-ID` of the mail, so a receiver can tell two
  carries of the same mail apart.
- **The pause before the next try grows**: one minute after the first failure, two
  after the second, and so on, up to an hour.
- **The dead letter is the fifth try**: a message that failed for good, or that reached
  five tries, is given up on and waits in the dead letter for a human.
- **The relay is named by the deployment** (`Smtp:Host` and its neighbours). A
  deployment without a relay registers **no transport**, and the outbox then holds its
  messages instead of marking them as carried out and losing them.
- **The round is a job of the platform** (`email-outbox.dispatch`, every 30 seconds by
  default, a batch of 100 messages and a lease of 5 minutes).
- **The dispatch writes the message** (`M4-T1`): the dispatch of an item queues the
  message that carries it, in the transaction of the request that dispatched it - see
  "The dispatch of an item" below.
- **What is not done yet**: the frozen contract of the boundary declares no route for
  the outbox - it is a table of the CMS, and the CMS names it in `CmsTableNames`.

## The dispatch of an item

- **The dispatch is the work of the platform** (Annex A: `Sent | Signed → Dispatch`): the
  item leaves the organisation, and the state machine of Annex A belongs to the platform.
  The route is `POST /api/v1/correspondences/{id}/dispatch` (`destination`, `recipient`,
  `note`), and it is not in the frozen contract of the boundary: it is an **amendment
  the owner of the plan owes** (`A-25`).
- **The two destinations are the ones of the plan** (`mail_relay` and `other_cms`): the
  relay of the mail of the deployment and another installation of the CMS. The
  destination is a **name** and not an address, and the address is the data of the
  caller: it travels with the message, not with the state of the item.
- **The dispatch leaves for `Dispatched` from `Sent` and from `Signed`**: an item that
  is signed already and was never sent may go straight out. A draft, an item that is
  being worked on, an item that left the organisation already and an archived item may
  not be dispatched, and the refusal is a `409`.
- **The dispatch is the act of the officer who holds the item**: the officer the item
  was copied on and the one who watches it do not let an item leave.
- **The message of the dispatch waits in the outbox of the mail** and it is written in
  the transaction of the request that dispatched it: an item that was dispatched is an
  item whose message is on its way out. The **key of the write is the identity of the
  mail** (`Message-ID`), so a relay that carries the message out twice carries the same
  identity out.
- **The note of the caller travels with the message** and not with the state of the
  item: it is meant for the receiver, and Annex E forbids it in the trail.
- **The trail carries the destination and nothing else** (`correspondence.dispatched`):
  the address of the receiver, the note, the subject and the body of the item are the
  data of the caller.
- **The permission is a key of its own** - `Workflow.Correspondence.Dispatch` - in the
  domain and in the contract of the clients: it says that the caller may let an item
  leave the organisation, and it is not the permission of the signature.
- **What is not done yet**: the **delivery notes** of the plan - the bilingual receipts
  of the courier - are not built, and the intake of a message by another installation of
  the CMS is not built either: the message is carried out by the relay of the
  deployment, and the peer that reads it is outside this service.

## The attachments and the notes of a correspondence

- **The tables are tables of the CMS** (`attachments` and `notes` in the schema
  `workflow_mgr`): the platform stores them and serves them, and they are named apart in
  the published list of the tables (`cmsTables`).
- **The clean object is written by the backend-for-frontend**: the size and the magic
  bytes were checked, the object was in the quarantine of the antivirus and the antivirus
  answered that it is clean. The platform records the **metadata** of the attachment and
  the key under which the object lies — the row never carries the bytes.
- **The level of an attachment never goes down** (§4.5): the effective level is the
  higher of the level of the item and the level that was asked for, and the same holds
  for a note.
- **The key of the object has to lie under the prefix of the effective level**
  (`av-clean/normal/`, `av-clean/secret/`, `av-clean/restricted/`): an object written
  under the wrong prefix would be found by a caller who may not see the item it belongs
  to, so the registration of it is refused. The rule lives in the Core of the platform
  (`AttachmentStoragePrefixes`), and the backend-for-frontend carries its own copy of it
  — the two services share no runtime library — and the platform checks the key it is
  given, so a copy that drifted is caught at the boundary.
- **The name of the file and the body of a note are forbidden in the trail** (Annex E):
  the record of the request carries the kind, the level and the size, and nothing else.
- **The permissions are two new keys** — `Workflow.Correspondence.Attach` and
  `Workflow.Correspondence.Note` — in the domain and in the contract of the clients, and
  the two catalogues are pinned to each other by a test.
- **What is not done yet**: the upload itself, the quarantine and the write of the object
  belong to the backend-for-frontend, and the frozen contract of the web client has no
  path that uploads an enclosure (the amendment A-2 of the CMS).

## The level of an item and the clearance of the caller (§4.5)

- **The clearance of a level above the default one is one rule in one place**
  (`CorrespondenceClearance` in the Application): the item itself, its attachments, its
  notes and its history ask the same question, and a copy of the question is a copy that
  drifts. The rule lives in the Application and not in the Core because the **question**
  needs the evaluator of the permissions, and the Core holds no evaluator.
- **The refusal of a hidden item says the same thing as an item that is not there**
  (`404`): a caller that may not see the level of an item must not learn whether such an
  item exists.
- **The clearance is the permission `Workflow.Correspondence.ReadRestricted`** and it is
  granted and revoked like any other one.
- **The lists of the boxes and the search carry an `include_restricted` of their own**:
  there the caller asks for the levels on that call, and the clearance is needed beside
  the ask. The two ways of asking are both asked against the chain of the tenant.
- **The level of a row of the index never goes down** (§4.5): the effective level of a run
  of the AI is the higher of the level of the item and the level that was asked for, so
  a downgrade is ignored.
- **The consolidated suite is the cross-surface proof** ✓
  (`tests/WorkflowManager.Service.Api.Tests/Section45ExclusionSuiteTests.cs`): the rule of
  every surface is asserted in one place, because a proof that lives next to its surface
  cannot say whether the surfaces agree with one another. The CMS proves the surfaces it
  owns in its own repository (`CMS-126`).
- **The workflows carry no level at all** — §4.5 names the workflow *variable*, and no
  aggregate of the workflow carries one — so the default-deny has nothing to exclude
  there.

## The administration of the tenant

- **The administration is opened by the role and decided by the permission** (D13): the
  four names of the baseline (`Administrator`, `PlatformOperator`, `workflow.admin` and
  `workflow.platform.admin`) and the two names of the domain open the door, and the
  permission of the deny-overrides says which door. Every route of `/api/v1/users-groups`
  and of `/api/v1/system-settings` follows the same rule — the route that reads a user
  and the route that reads the groups included.
- **The names of the roles live in one place** (`RoleName` in the domain): the host of
  the API asks the domain for them, and a test pins the domain, the contract and the
  host to each other.
- **There is one catalogue of the roles** (`RoleName.All`): the policy of the door, the
  grant validation and the route that publishes the roles all read it. The catalogue holds
  the **two** roles of the platform and the names that resolve to them (the aliases of
  D13), and not two names for each of them. The **scopes** of the door are scopes and not
  roles (`AdminScope`): they open a door, they are not grantable, and a tenant may not
  hold one as a role.
- **The names are compared with the ordinal rule**: a name that is not one of them is a
  name the platform does not know, and a grant of it is refused at the boundary instead
  of being stored and left without firing.
- **A role derives its permissions** (`RoleName.PermissionsOf`): the administrator of a
  tenant holds every permission of the tenant, and the operator of the platform holds the
  privileges of the deployment and nothing else. The evaluation applies the derivation,
  so an entry that hands the dashboard of the scheduler to the administrator of a tenant
  never fires. There is **one** list of the privileges of the deployment
  (`RoleName.DeploymentPrivileges`), and the two roles are derived from it.
- **A disabled user holds nothing**: the evaluation reads the row of the caller first,
  and a user that the administration disabled is refused every permission. The check
  costs **one indexed read of the row of the caller**, and the scope of the request
  remembers it, so a request that asks for more than one permission reads the row once.
  The verdict is remembered **per scoped instance**: a new scope reads the row again,
  because a user that the administration disabled in between has to be refused by the
  next scope. The hub of the live connections opens a scope **per invocation**, so a
  connection that lives for ever does not keep the verdict of a caller that changed.
- **A rule of the deny-overrides names a subject that has to be there**: a user or a
  group of the tenant, or a role the platform knows. Both effects are refused — a rule
  that names nothing is a rule that never fires, and the administration would believe in
  it for ever.
- **The scope and the inheritance of a rule are lowercase**, like the rest of the
  surface of the administration (`tenant`, `explicit`, `hierarchical`).
- **The rules of the deny-overrides of the administration live in two lists**: the
  **rules of the tenant** at the root of the group (`/api/v1/acl`) and the **list of one
  resource** at the path of that resource (`/api/v1/acl/{resourceType}/{resourceId}`).
  The list of a resource is published and edited as a whole by the editor of that
  resource, and a rule of another list is refused with a `409`. Every rule carries
  **two ids**: the id of the rule (`id`) and the id of the list it belongs to
  (`list_id`) — the route of the removal takes the id of the **rule**, and a rule that
  names the id of its list in the place of its own id takes away nothing.
- **The two writes of the group of the rules are two different writes**: `PUT` publishes
  the **whole** list of one resource (the body is the list, and an entry that the body
  does not carry is an entry of the list no more) **at the path of that resource** — the
  root of the group is the list of the rules of the tenant, and a write that sits on the
  root publishes nothing — and `POST` adds **one** rule to the list of the tenant — the
  editor of the permissions of the deny-overrides. `POST` is a route of the
  administration that the frozen contract does not declare (the amendment `A-13` of
  the CMS writes it down for the owner of the plan). **Neither of the two reads a key of
  a write**: the store of the replay is the one of the backend-for-frontend (`D37`), and
  the platform answers the call it is given.
- **The records of the administration carry a version** (`users`, `groups` and
  `system_settings`): the version travels in the standard `ETag` header of the answer
  and in the `etag` of the body, and the three changing routes read it back in the
  standard `If-Match` header. A change without the header is a `400`, a change with a
  version that is not the one of the row is a `412` (`ETagMismatch`), and it changes no
  row: the write carries the version in its own `WHERE`.
- **The writer of the settings is the caller**: the request cannot say who it was, and
  the handler reads the actor.
- **The version of the settings grows by one** (`RecordVersion.Next`): the defaults of a
  tenant that never wrote them are the version 1, and the **first** write of the settings
  is the version 2. The row that is written carries the version it was given, and the
  repository does not recompute it — a repository that adds one to the version it was
  asked for writes a version that no one asked for.
- **The removal is not guarded by the version**: the contract of the CMS declares the
  `If-Match` on the three routes that change a record, and the removal is not one of
  them. The change and the removal of a record are two rules, and the code says which
  one is which.
- **The stores of the administration are stores of their own**
  (`AdminAclRepository`, and the four stores of the identity and of the records): the
  store of the chain reading and the store of the identity stay where they were.
- **The ports of the administration are split by concern** (`IAdminSubjectRepository`,
  `IAdminGrantRepository`, `IAdminRecordRepository`), and the identity of the callers is
  split in two as well: `IIdentityReader` reads it and `IIdentityWriter` writes it, so
  a consumer that only reads the identity cannot write it. The **list of the groups** is
  read on the port of the identity (`IGroupPageReader`) and not on the port of the
  administration: the groups are the identity, and the administration reads them. The
  four focused stores
  (`UserGroupRepository` — sealed — `AdminSubjectRepository`, `AdminGrantRepository` and
  `AdminRecordRepository`) sit over one internal helper, `IdentityStore`, and every one
  of them resolves to the same rows and the same scope.
- **The identity of a record is minted by the domain** (`User.CreateNew`,
  `Group.CreateNew`): the layer of the application says what the record holds, and the
  domain says what it is called. The record that the identity provider syncs carries
  the id the provider gave it (`User.Create`), and only a record that the administration
  creates carries one the domain minted. The rule is held by an architecture test that
  reads the bodies of the methods of the administration: a call to `Guid.NewGuid` in
  the namespace of the administration fails the build.
- **A write that is one statement does not go through the tracker of the scope**
  (`ExecuteUpdateAsync`): the statement writes the row and the tracker keeps the values
  it had, so the scope is put in step with the write by hand — a scope that holds the
  row of before the write shows the caller a record that is not the one on the disk.
- **The name of the table of the settings is one name**
  (`WorkflowManagerTables.SystemSettings`): the configuration of the entity uses it,
  and the raw SQL of the store reads it out of the model of the context — a table that
  is renamed in one place and not in the other is a table that is not found.
- **The fields of a record belong to its kind** (`AdminSubjectRules`): a group holds no
  roles of its own, it is never disabled and it is described; a user holds no members of
  its own, it has no description and it may be disabled. The create and the change refuse
  the same field with the same sentence, and the refusal names the field the caller
  wrote.
- **The kind of a record is resolved in one place** (`AdminSubjects.ResolveAsync`): the
  caller names it in `?kind=user|group` and the platform reads the kind it was given; a
  caller that names no kind gets the user that carries the id, and the group is the one
  that is left — the two namespaces are apart by construction. An id that names no record
  is refused with a `404`, and the refusal does not say whether the record ever was.
- **A disabled user stays disabled**: the state of a record belongs to the administration,
  and the sync of the identity provider does not enable a user again — nor does it lower
  the version of the record.
- **A refusal names the field of the request**: the field of the failure is the name the
  caller wrote in its payload (`Roles`, `Members`, `SubjectId`, `DisplayName`), and the
  version travels in the `If-Match` header.
- **The removal answers `204`**: the contract of the CMS declares the route of the removal
  without a body, and the platform does not edit it. The outcome of the removal — a user
  disabled or a group removed — is in the record of the trail.
- **A group carries a description** (the column `Description` of the table `groups`, the
  migration `20261226131250_AddGroupDescription`): it says what the group is for, and it
  is written by the administration of the tenant.
- **The units a person manages are relayed, not invented**: they are the units of the
  people they manage, read from the projection of the identity provider (`WM-87`), and
  the platform never chooses one of its own. The `manager_of` of a user of the
  administration is the **list of the units that person manages** (`ManagedOrgUnitIds`
  on the wire), and not the id of the manager of the person: the id of the manager is
  what the projection of the directory carries, and the two names are not the same
  thing.
- **The grants of the administration name subjects that have to be there**: a role the
  tenant does not know and a member that is not a user of the tenant are refused, and
  the rules that name a group go with the group when it is removed.
- **The shapes of the administration live in `Client.Contracts`** (`Administration/`):
  the portal talks to the platform only through the contracts, and a shape that is only
  in the host is a shape the portal has to declare a third time.

## The custom workflows of the CMS (§2.1)

- **The row of a definition is the definition of the CMS**: the table
  `workflow_mgr.workflow_definitions` is the row of a definition of a custom workflow, and
  it gains the **envelope** of §2.1 — the state of the definition, the activities it
  carries, the hash of its content, and the publication (the author, the moment of the
  submission, the approver, the moment of the approval, the reason of a refusal).
  The columns are `Status`, `Activities` (jsonb), `ContentSha256`, `Author`,
  `SubmittedAtUtc`, `ApprovedBy`, `ApprovedAtUtc` and `RefusalReason`, and the migration
  is `20261226155505_AddWorkflowDefinitionEnvelope`.
- **The activities are a catalogue, and the catalogue is closed** (`WorkflowActivityCatalogue`):
  the allowed names are `FlowDecision`, `FlowSwitch`, `SetVariable`, `Timer`,
  `CmsApproval`, `CmsTask` and `CmsOutboxNotification`, and a name that is not one of
  them is **refused by name** — the refusal says which activity, and why. The forbidden
  names are the ones of §2.1 (an HTTP call, a script, code of the operator, a dependency
  that is injected, a sub-workflow…), and the refusal of one of them is a `422`.
- **The expressions are a whitelist, not a language** (`WorkflowExpressionPolicy`): a
  definition may use the pure functions of the whitelist and nothing else — no dotted
  path, no forbidden word, no call of the host. The rule is one place, and the domain
  holds it.
  - **The rule of the dot is the first one and it is stricter than the whitelist on
    purpose**: an expression that holds a `.` is refused before the whitelist is read, so
    a call on a member (`Length(a.b)`) and a dot inside a string literal are refused as
    well. The whitelist is therefore reachable for the **bare** calls only, and the
    overlap is deliberate: the policy of an expression is a policy of refusal, and the
    safest reading of a rule that refuses more than it has to is the one that refuses.
    A definition that needs a member is a definition that needs another activity — the
    catalogue holds what an activity may do, and not the host.
- **The state of a definition is a lifecycle** (`WorkflowDefinitionStatus`):
  `draft → pending_approval → active`, and an active definition may be `deprecated`. A
  definition of the platform that was published before this story carries no envelope
  and reads as `active`, so a definition of the engine is not a draft of a custom
  workflow.
- **The publication has two eyes** (§2.1): the author submits the draft for approval
  and may not approve it — the comparison of the name of the approver with the name of
  the author is in the domain (`WorkflowDefinition.Approve`), and the refusal is a `409`.
  A **published definition is immutable**: a change of a published definition is refused.
- **The hash of the content** (`WorkflowContentHash`) is the SHA-256 of the name of the
  definition and of its activities, and it moves with every change of the draft — so the
  CMS can tell that a definition changed without reading it twice.
- **One route serves both kinds of definition** (`/api/v1/workflow-definitions`): a
  definition that carries the **activities** is a draft of a custom workflow, and a
  definition that carries the **payload** of the engine is a definition of the platform.
  The two are the same aggregate and the same row. A draft carries no key of the engine:
  the platform names it, and the key of a draft is its own id.
- **A write may name the content it edits** (`If-Match`): the header carries the hash of
  the content the caller read, and a write whose content has moved is refused with a
  `412` (`ETagMismatch`). The precondition is **optional** — a caller that holds no hash
  writes the definition it holds — and the domain holds the rule
  (`WorkflowDefinition.EnsureContentIs`). The boundary contract of the CMS declares no
  precondition for this group, so the choice of the header is written down as an
  amendment in the CMS repository (`docs/phase3/proposed-amendments.md`).
- **The names of the group of the definitions are snake_case** (`page_number`,
  `page_size`, `total_count`, `has_more`, `service_level_minutes`, `content_sha256`,
  `approved_by`, `approved_at_utc`), like the names of the frozen contract of the
  boundary. The group of the **instances** is still camelCase, and the CMS translates
  that (the translation is owed by the CMS).
  - **The shape of the page of the SDK is kept and marked**: the new page is
    `ListDefinitionPageAsync`, and the old `ListDefinitionsAsync` answers the shape the
    platform used before (`PagedResult`) and carries `[Obsolete]`. The convention of
    the repository is to keep the old shape and mark it, and not to remove it: a caller
    that was written against the old one keeps working and is told what to use.
- **The route of the publication serves two commands**: a request **without** a decision
  is the author who submits the draft for approval, and a request **with** a decision is
  the approver who takes it. The four eyes are about the **approval** — the approver may
  not be the author — and the submitter may be anybody who holds the permission. The
  frozen contract of the boundary declares one route with an optional body, so the two
  commands share a route; the owner of the plan may want two routes, and the amendment is
  written down in the CMS repository.
- **The publication is read whole**: the answer of a definition carries the **author**,
  the moment of the **submission**, the **approver**, the moment of the approval and
  the **reason of a refusal**, beside the state and the hash of the content. A reader
  that shows half of the publication cannot tell a draft that waits for the approval
  from a draft that was refused — and the reason of a refusal is the one thing the
  author has to read. The frozen contract of the boundary declares only the state, the
  hash, the names of the activities, the approver and the moment of the approval, so
  the three facts that are missing from it are **owed by the CMS** as an amendment
  (the answer of the platform carries them, and the BFF translates them).
- **The precondition of a write travels in the header**: the answer of a definition
  carries the hash of its content in the `ETag` header, and the write sends it back in
  `If-Match`. A caller does not have to read the hash out of the body, and the header
  is where a precondition belongs. The route of the versions of the engine has no
  precondition and no header: a definition of the engine carries no envelope and no
  hash of a content.
  - **The header has one rule** (`ETagPreconditions` in `Client.Contracts.Common`): the
    value is quoted, a weak value is prefixed with `W/`, and the value is compared
    without its decoration. The caller that writes the header and the service that
    reads it are two sides of the same contract, and two rules would drift.
- **The SDK carries the three routes of the custom workflows**
  (`GetDefinitionAsync`, `UpdateCustomWorkflowDefinitionAsync`,
  `PublishCustomWorkflowDefinitionAsync`): the CMS exercises the four eyes through the
  contracts and not through a hand-written call, and the two request shapes of the
  contract (`CustomWorkflowDefinitionCreateRequest`,
  `CustomWorkflowDefinitionUpdateRequest`) are the ones the boundary reads — the
  boundary converts in one direction only, from the contract to the application.
- **The page of the list is read under both spellings**: the names of the frozen
  contract (`page_number`, `page_size`) come first, and the names the platform used
  before (`pageNumber`, `pageSize`) are read as well — a caller that sends the old
  names gets the page it asked for and not the first page of the list.
  - **A page that cannot be read is refused** with a **400**: a caller that asks for a
    page of `"abc"` gets a refusal and not the page of fifty the platform would answer
    with. A number that is not a number is a request that cannot be read, and the two
    rules of the page (the names it answers to and the number it carries) are one rule
    each.
- **The read of a definition answers the names of the activities and the write takes
  them as objects**: the answer of a definition carries `activities` as a list of names
  (`"the wait"`), and a change carries them as objects (`{type, name}`). The frozen
  contract of the boundary declares it so, and the shape of the contract of the web client
  declares it so as well — the CMS translates the two, and the translation is owed by the
  CMS.
  - **The author is stored trimmed**, and the comparison of the four eyes compares the
    trimmed names: an author that is stored with the spaces around it would not be the
    author of the draft, and the approver would be able to approve his own definition.
  - **The read is lossy on purpose, and the hash of the content is not**: the hash is
    computed over the **type**, the **name** and the **expression** of every activity,
    and the read carries the names alone. A caller may therefore not rebuild the hash
    from the answer, and it does not have to: the platform hands out the hash with the
    answer, and the hash is the **precondition** the caller sends back. The hash is
    over the **canonical** form of the content — the name that is trimmed — so it does
    not move on a change that changes nothing.
- **The approval is a permission of its own** (`Workflow.Definition.Approve`): a request
  of the publication **without** a decision is the author who submits the draft, and it
  asks for the permission of the writing; a request **with** a decision is the approver,
  and it asks for the permission of the approval. The four eyes of §2.1 are therefore
  two rules and not one — the approver may not be the author, and the approval is a
  privilege that a tenant may grant to its chiefs and withhold from its operators.
- **A draft is created under the collection of the definitions** and not under its name:
  a draft has no key of the engine (the platform names it, and the key of a draft is
  then its own id), so the record of the creation names `"definitions"`, the way every
  other creation of the platform names the collection it adds to. A name is not an id:
  two drafts of a tenant may carry the same name, and a rule that names a draft by its
  name protects nothing.
- **The route of the versions of the engine may not publish a draft**
  (`WorkflowDefinition.CarriesTheEnvelope`): the route of the `PUT` publishes a
  definition that is active, and it publishes it without the four eyes, so it refuses a
  definition that carries the envelope of §2.1. The publication of a custom workflow
  goes through its own route, and only through it.
- **The state and the flag of the activity are one fact**: `Deprecate` is the one way
  to say that a definition is not in use — there is no way to say that it is in use
  again, because a published definition is immutable and a deprecated one is not a
  draft that may be published a second time. A reader of the envelope never sees a
  definition that says one thing and is another.
  - **The rows that were written before the envelope are reconciled**: a row that is not
    active and says it is active was written by the old `Deactivate`, and it reads as
    **deprecated**. The **migration** (`20261226170254_BackfillWorkflowDefinitionStatus`)
    writes the state of the rows that carry the default of the column, and the **domain**
    reconciles the two facts when a row is read (`WorkflowDefinition.Restore`) — the flag
    wins over the state, because the flag is what the engine asks and a definition that
    is not active cannot be started. The migration alone would not be enough: a row that
    is written while the migration is not applied yet is reconciled by the domain, and
    the two rules say the same thing.
- **A draft carries no description and no service level**: the frozen contract of the
  boundary declares the **name** and the **activities** of a draft and nothing else, so
  a draft of a custom workflow has an empty description and its instances would have
  no due date. The three fields are **owed by the CMS** as an amendment; the platform
  does not guess them, and the portal does not offer them.
- **The two rules of an activity fail differently, on purpose**: a payload that cannot
  be read (an activity without a type or without a name) is a **400** and it names the
  activity (`activities[0]`), and a content that the baseline of §2.1 forbids (an HTTP
  call, a script, an expression that may not run) is a **422** and it names the
  activity as well. The two rules are not one rule: the first is about the shape of
  the request and the second is about the safety of the definition, and the frozen
  baseline gives the second a status of its own.
  - **The refusal names the place the activity stands at** (`activities[1]`, and not
    `activities`): a definition of ten activities is read by the operator, and a refusal
    that names no place sends him looking for the activity that was the problem. The
    place is carried by the **domain** (`WorkflowActivityNotAllowedException.Index`),
    and the rule of the shape of an activity lives in one place
    (`WorkflowActivity.RefusalOf`).
- **The kind of a definition is decided once** (`CreateWorkflowDefinitionRequest.IsACustomWorkflow`):
  a request that carries the activities of the catalogue drafts a custom workflow, and a
  request that carries the payload of the engine publishes a definition of the platform.
  A request that carries **both** is refused with a **400** — the platform does not
  choose for the caller, and one of the two kinds is not dropped silently. A draft that
  carries a **key** is refused as well: the platform names a draft, and a key that is
  sent with the activities would be ignored and the caller would never learn that it
  was.
- **What is not done yet**: the **composition of the payload of Elsa from the list of the
  activities** is not written — a draft of a custom workflow carries its activities and
  not a payload that the engine can run, so **a custom workflow cannot be executed yet**.
  The **caps of an instance** (the timeout, the loop, the concurrency) are not written
  down either, and the events of the trail `workflow.started`, `workflow.completed` and
  `workflow.faulted` are not written yet. The shape of an instance that the CMS reads is
  owed by the CMS (the group of the instances is still camelCase).

## The delegation of an officer

- **The delegation is a capability, not an ownership** (`M2-T4`): the item stays with
  the officer who holds it, and a delegation never moves an item by itself. The delegated
  routing is refused when the item is not with the delegating user.
- **The table is a table of the CMS** (`delegations` in the schema `workflow_mgr`, named
  apart in the published list of the tables as a table of the CMS): the row carries the
  tenant, the delegator, the delegate, the window of the delegation and the moment it
  was revoked. The pair (delegator, delegate) is **not** unique — the same officer may
  be given two delegations over two windows, and the history is kept.
- **The state of a delegation is computed at read time** (`DelegationEvaluator`): `active`
  and `refusal_reason` are not stored columns, so a delegation whose window has closed
  says so without a job having to write it. The revocation is **immediate**: the moment
  of the revocation is enough, whatever the window says.
- **No self-delegation and no re-delegation**: a delegation to oneself is refused, and a
  delegate may not delegate again in the name of the officer who delegated to him — the
  delegation lends, it does not grant. Both refusals are a `422`.
- **The evaluation is deny-overrides**: two decisions are asked for, the one of the
  delegating user and the one of the delegate, and **one refusal refuses** the delegated
  routing. A delegation never widens the rights of the delegate.
- **The delegations are read in both directions**: the list of the caller holds the
  delegations he gave and the delegations he received, in one paged list.
- **The delegated tab is the box of the delegating user**: the delegate reads the box of
  the officer who delegated to him, and the answer carries `is_delegated_view` and the
  delegator — the indicator is a **view** and not an authorization grant.
- **The permissions are two new keys** — `Workflow.Delegation.Manage` (give and revoke)
  and `Workflow.Delegation.Read` (read) — in the domain and in the contract of the
  clients, and the two catalogues are pinned to each other by a test. Only the delegator
  may revoke, and only the delegator or the delegate may read a delegation.
- **The routes of the platform** (the wire names of the CMS, `snake_case`):
  `GET`/`POST /api/v1/delegations`, `GET`/`DELETE /api/v1/delegations/{id}`,
  `GET /api/v1/delegations/{id}/box?box=&include_restricted=&page_number=&page_size=`
  and `POST /api/v1/delegations/{id}/correspondences/{correspondenceId}/transfers`.
- **The routing has one resolver** (`TransferTargetResolver`): the officer who holds an
  item and the delegate who acts in his name go through the same rules — the send to the
  manager asks the directory, the send back asks the table of the transfers.
- **The trail of the delegated routing** carries the kind of the transfer, the officer
  the item goes to and the delegation it went through — the reason of the delegate is
  his own text, and it stays with the transfer and not in the trail (Annex E).
- **What is not done yet**: the relay of the backend-for-frontend is the work of the CMS
  (the amendment A-7 of the CMS), and the delegated routing cannot be called until the
  identity provider lands (`M1-T4`), because the BFF cannot know the caller yet.

## The tasks of the officers and the stages of their approvals

- **The tables are tables of the CMS** (`cms_tasks` and `approval_steps` in the schema
  `workflow_mgr`, named apart in the published list of the tables as tables of the CMS):
  the platform stores them and serves them, and the backend-for-frontend relays them.
- **A task is held by one officer at a time**: the claim is the moment the task changes
  hands, and the claim of a task that another officer holds is refused with the code
  `TaskAlreadyClaimed` (a `409`). A task that the officer already holds moves to
  `in_progress` when he claims it again: the officer takes the task and then picks the
  work up.
- **The two queues are two queues**: the queue of the officer (`/api/v1/tasks`) holds the
  tasks nobody holds and the ones the officer holds, and the queue of the team
  (`/api/v1/team-tasks`) holds the tasks of the teams the officer belongs to. A task of
  a team **keeps** its team when an officer takes it — it is still the work of the team,
  and it is in the queue of the team as well — and a task that belongs to nobody is
  taken out of the queue of the officer. Only an officer **of the team** may take a task
  out of the queue of that team: the claim checks the membership of the caller, and a
  task that is not in the queue the caller asked for is a `404`.
- **The state of the service level is computed and not stored**: a deadline passes
  without a write, so a stored state would lie between two writes. The window of the
  warning is a value of the deployment (`TaskSlaPolicy`), and the baseline names the
  service levels without saying how long before the deadline a task is late.
- **The escalation hands the task to the manager of the officer who holds it**: the job
  `task.escalation` reads the tasks whose deadline has passed, asks the directory for
  the manager of the officer and hands the task over. The trail carries
  `approval.escalated` — the action is the one of the baseline (Annex A), and not a
  name of the house. A task whose officer has no manager in the directory stays with
  the officer: the platform never chooses a manager of its own. The escalation climbs
  **one level**: the row carries the moment of the escalation, and a task that was
  escalated is not escalated again.
- **The stages of an approval open one after the other**: the stage that is open is the
  first stage that is not closed yet. A decision on a stage that is not open is refused:
  a stage that comes **later** waits for the stage before it (`ApprovalQuorumNotMet`, a
  `409`), and a stage that was decided **already** is closed (`ApprovalStageClosed`, a
  `422`).
- **The four modes of a stage** (the ones of the baseline): `sequential` (one officer,
  one stage), `parallel` (several officers at the same stage, and **all** of them have
  to approve), `quorum` (several officers, and the required count of them has to
  approve) and `conditional` (one officer, and the stage applies only to a task that is
  not of the default level). The mode says what the stage takes: a parallel stage is
  satisfied by **every** approval of its officers, and a quorum stage by the count it
  asks for — the count the context does not name is a **majority**. A quorum whose
  approvals can no longer be collected is **refused**, or the task would wait for ever.
- **A stage that is decided by one officer has one row**: a row per officer of a stage
  that one decision closes would leave officers rows that are pending for ever.
- **A refused approval cancels the task, and a returned stage is not closed**: a task
  whose approval was refused waits for ever otherwise — the completion is refused and
  nothing ends it — and the work of the task was not approved. A stage that was
  **returned** was sent back: it is not closed, and the officers who wait for it decide
  it again. The task stays with the officer who holds it.
- **A stage that is decided by several officers has one row per officer**, and the rows
  of one stage share their number of stage. The baseline names the unique index
  `(task_id, stage_no)`, and the rows of the officers of a stage need the officer in it
  as well; the gap is written down by the CMS (the amendment A-17).
- **The work is raised by the activities of a custom workflow**: a step whose activity
  is `CmsTask` raises the task, and a step whose activity is `CmsApproval` raises the
  stage. The parameters of the task are read from the context of the step
  (`TaskContext`), and the trail carries `task.assigned` and `approval.requested` beside
  the record of the request. The **name** of the activity is the key of the step it
  raises, and the identity of a task that is raised travels to the step that raises its
  approval in the **context of the workflow** — the caller of the advance cannot name
  it, because the identity is the platform's. A stage attaches to a task of **its own
  workflow**: a caller may not point the approval of a workflow at the task of another
  one. The **raiser** of an activity is a **strategy**: the handler
  of the step asks the registry which raiser knows the activity of the step, and a new
  activity of the CMS is a new raiser and not a new branch in the handler. A step whose
  context names no officer raises no work, and the trail carries `task.not_raised`: a
  step that raises no work is not a step that raised no work. The work is raised **after**
  the evaluation of the step: a step that failed fatally raises no work.
- **The refusals of the tasks are the codes of the contract of the CMS**: the claim of a
  task that another officer holds is a `409` with the code `TaskAlreadyClaimed`, the
  completion of a task that waits for its approval is a `409` with the code
  `TaskAwaitingApproval`, the state that forbids a release or a completion is a `409`,
  and a task that is not in the queue the caller asked for is a `404`. The decision of a
  stage that is already closed is a `422`, and a stage that is not open is a `409` with
  the code `ApprovalQuorumNotMet`.
- **The permissions are three new keys** — `Workflow.Task.Read` (the queues),
  `Workflow.Task.Claim` (the claim, the release and the completion) and
  `Workflow.Task.ReadRestricted` (the clearance over the tasks of a level the caller may
  not see) — in the domain and in the contract of the clients, and the two catalogues
  are pinned to each other by a test. The decision of a stage uses the key of the
  approvals of the platform (`Workflow.Approval.Decide`).
- **The level of a task is a default-deny** (§4.5): the queues, the read of one task and
  the read of one stage all ask the same question (`TaskClearance`), and a task of a
  level the caller may not see is neither listed nor counted.
- **The routes of the platform** (the wire names of the CMS, `snake_case`):
  `GET /api/v1/tasks`, `GET /api/v1/tasks/{task_id}`, `POST /api/v1/tasks/{task_id}/claim`,
  `POST /api/v1/tasks/{task_id}/release`, `POST /api/v1/tasks/{task_id}/complete`,
  `GET /api/v1/team-tasks`, `POST /api/v1/team-tasks/{task_id}/claim`, and the stages of
  the approvals under their **own** prefix — `GET /api/v1/approval-steps`,
  `GET /api/v1/approval-steps/{approval_id}` and
  `POST /api/v1/approval-steps/{approval_id}/decide`. The prefix `/api/v1/approvals`
  belongs to the gates of the engine of the platform, and one path space that serves two
  resources is one path space that a reader cannot read. The deviation of the paths of
  the platform from the paths of the contract of the web client is written down by the
  CMS (the amendment A-17), and the boundary of the BFF translates.
- **The context of a step is read at the boundary of the input**: a title that is too
  long, a stage that is numbered below one, a count of approvals that is not a number, a
  deadline that cannot be read, a mode the platform does not know and a level the
  platform does not know are refused there, and the work of the step is not raised. A
  level that is not known is **not** the default level: the default level is the one
  every officer may see, and a level that was misspelled would hide nothing.
- **What is not done yet**: the relay of the backend-for-frontend is the work of the CMS
  (the amendment A-17), and the routes of the tasks cannot be called until the identity
  provider lands (`M1-T4`), because the BFF cannot know the caller yet.

## The jobs of the OCR and the runs of the AI of the CMS

- **The tables are tables of the CMS** (`ocr_jobs`, `ocr_pages`, `ocr_search_index` and
  `ai_runs` in the schema `workflow_mgr`): the platform stores them and serves them, and
  they are named apart in the published list of the tables (`cmsTables`).
- **The routes are the ones of the frozen contract**: the contract of the boundary
  between the BFF and the platform names the jobs, the pages, the index and the runs, so
  `POST /api/v1/ocr-jobs`, `GET /api/v1/ocr-jobs`,
  `GET`/`PATCH /api/v1/ocr-jobs/{id}`, `PUT /api/v1/ocr-jobs/{id}/pages`,
  `POST /api/v1/ocr-index`, `POST /api/v1/ai-runs` and `GET /api/v1/ai-runs/{run_id}`
  are served under the names the contract gives them.
- **Three routes are not in the contract** and are written down as an amendment for the
  owner of the plan: `GET /api/v1/ocr-jobs` (the list of the jobs of a tenant — the
  contract of the web client declares it and the contract of the boundary does not),
  `GET /api/v1/ocr-jobs/{id}/pages` (the pages of a job — the contract names the pages
  that are written and not the pages that are read) and `POST /api/v1/ocr-jobs:sweep`
  (the sweep that closes the jobs that are stalled).
- **The state machine of a job** is the one of the specification: `queued → processing →
  completed | failed`, and the two last states are **terminal** — nothing leaves them.
  A job that ends below the gate of the quality is still `completed`: it carries
  `quality_ok = false` and **no code of failure**, because a readable page with a low
  confidence is a result and not a failure.
- **The gate of the quality is the rule of the platform**: the mean confidence of the
  pages has to reach `0.70`, and the gate is applied where the pages are stored — the
  caller does not decide whether the text is good enough.
- **The pages are an upsert** on `(ocr_job_id, page_no)`: the same job may be relayed
  again, and the pages are then replaced rather than duplicated.
- **The sweep closes the jobs of every tenant**: a job that is still waiting or still
  working after **five minutes** is a job nobody will ever read — the service of the
  OCR holds no durable state — and it is closed with `OCR_UNAVAILABLE`. The sweep is the
  work of one pod of the deployment at a time: the backend-for-frontend takes the lease
  of its leader election and calls the route.
- **The index holds the clean text** and the classification of the row beside it: the
  rows of a `Secret` or of a `Restricted` page are **refused and counted** (`skipped_count`)
  and they are left out of the shared index (§4.5). The searchable vector of the text is
  computed by the store of the index and not by the model — the search of `M4-T4` is what
  reads it.
- **The classification of a run of the AI is recorded explicitly**, and not derived at
  read time: the row is the evidence of what was sent to the model (§4.5).
- **The permissions are three new keys** — `Workflow.Correspondence.Ocr`,
  `Workflow.Correspondence.OcrSweep` and `Workflow.Correspondence.AiRun` — in the
  domain and in the contract of the clients, and the two catalogues are pinned to each
  other by a test. The sweep has a key of its own because it crosses the tenants.

## The export jobs of the CMS (§1.2)

- **The platform schedules the exports and fences the work** ✓ (P1-T8): the table
  `export_jobs` lives in the schema `workflow_mgr` and is a **table of Platform 1** — the
  export of a **correspondence** is the work of the platform (§1.2 of the frozen
  contract), the table keeps the name it was released with, and a name of Platform 1 is
  never taken by a table of the CMS. The export of a **box** is a different feature and a
  table of the CMS: the backend-for-frontend writes it itself, the platform has no
  business in it, and it has a name of its own. The backend-for-frontend
  claims the pending jobs and reports the work; the platform owns the state and the fence.
- **The three routes** ✓: `POST /api/v1/exports/jobs` (the platform schedules a job for a
  correspondence), `POST /api/v1/exports/jobs:claim` (the worker claims a job and **receives
  the monotonic fencing token** of the lease it took) and `PATCH
  /api/v1/exports/jobs/{job_id}` (the worker reports the outcome, **carrying the same
  token**). The wire of the group is the wire of the CMS (`snake_case`: `job_id`,
  `fencing_token`, `artifact_storage_key`, `artifact_content_type`, `artifact_size_bytes`,
  `artifact_sha256`, `failure_reason`, `claimed_by_user_id`, `claimed_at_utc`,
  `completed_at_utc`).
- **The state machine is the one of the specification**: `pending → claimed → completed |
  failed`, and the two last states are **terminal** — nothing leaves them. A claim of a job
  that is not pending is refused, and a report of a job that is not claimed is refused.
- **The claim takes the fence** ✓: the claim acquires the dispatch lease of the job
  (`IResourceFenceStore.AcquireAsync`, the same store the engine dispatch leases) and hands
  the token to the worker. The report is a **fenced write**
  (`IResourceFenceStore.ExecuteFencedAsync`): a report whose token is behind the fence of
  the job changed no row and is refused with a `409` (`ExportJobConflictException`) — the
  acceptance criterion of P1-T8 is proved by `ExportJobTests`: a worker whose lease expired
  and whose token moved on cannot report over the worker that holds the lease now.
- **The artifact is a reference and never bytes** ✓: the report carries the storage key of
  the clean object and its metadata (content type, size, SHA-256), and the platform stores
  the reference — the bytes of an export are the object store's business, and the platform
  writes no byte of a document (D17).
- **The permission is a new key** — `Workflow.Correspondence.Export` — in the domain and in
  the contract of the clients, and the two catalogues are pinned to each other by a test.
  All three routes ask for it, and the tenant of the caller bounds every route: a job of
  another tenant is not there for the caller.
- **The name of the table is the platform's, and it is named once** ✓ (the card `WM-124`):
  the table `export_jobs` was created by the **platform** (`20261229234754_AddExportJobs`,
  released in `v0.24.0`) **and** by the **CMS** (`20261230083528_AddExportJobs`, released
  in `v1.2.2`), with **two different shapes** — the key `(Id, TenantId)` and the columns
  `CorrespondenceId`, `Kind`, `ArtifactStorageKey`, `ArtifactSha256`, `ClaimedByUserId` on
  the one side, the key `Id` and the columns `UserId`, `Scope`, `BoxId`, `RowsKey`,
  `StorageKey`, `FencingToken` on the other — and the two services write into **one**
  database, so whichever migrator ran second died with `42P07` and the two could not be
  brought up together. The platform's half is done: `export_jobs` leaves `cmsTables` in
  the published list (it is a table of **Platform 1**, and a name of Platform 1 is never
  taken by a table of the CMS), the shape of the platform's table is pinned by a test
  (the columns of §1.2 are there and the columns of the export of a box are not), and the
  guard **bites**: putting the name back into `cmsTables` makes
  `PlatformTableListTests` fail. The CMS's half is its own: the table of the export of a
  box takes a name of its own (`caller_export_jobs`), the migration that renames it tells
  the two tables apart by **two** columns (`Scope` against `CorrespondenceId`), and the
  vendored copy of the list of the platform is re-vendored (the card `CMS-137`).

## The studio of the templates of the documents

- **The tables are tables of the CMS** (`document_templates`, `document_template_versions`
  and `rendered_documents` in the schema `workflow_mgr`): the platform stores them and
  serves them, and they are named apart in the published list of the tables
  (`cmsTables`). The **lock of a document** is a table of its own
  (`rendered_document_locks`), so the claim of it is one statement.
- **The routes are the ones of the amendment A-18** (the routes of the boundary between
  the BFF and the platform declare none of them): `GET`/`POST /api/v1/document-templates`,
  `GET`/`PATCH /api/v1/document-templates/{template_id}`,
  `GET`/`POST /api/v1/document-templates/{template_id}/versions`,
  `POST /api/v1/document-templates/{template_id}/versions/{version_id}/approve` and
  `POST /api/v1/rendered-documents`. The wire of the group is the wire of the CMS
  (`snake_case`) and the envelope of the page is the one of the platform
  (`page_number`, `page_size`, `total_count`, `has_more`). The route of the record of a
  rendered document has a **group of its own** (`/api/v1/rendered-documents`), and it asks
  for a token and for the room of the tenant like every other write.
- **Every write of the studio asks for the key of idempotency** ✓ (D11): the six writes
  of the group (the creation of a template, its change, the creation of a version, the
  approval, the refusal and the record of a rendering) read the `Idempotency-Key` header,
  and a write that carries none is refused with a `400` that names the field
  `IdempotencyKey` before it touches anything.
- **A template the caller may not see is not there** ✓: the clearance of the studio
  refuses a template of a level the caller may not see with a `404` (`NotFound`) and not
  with a `403`, so the answer never says whether the template exists. A **creation** whose
  level the caller may not see is refused with a `403` (`AuthorizationDeniedException`),
  because a caller that may not see a level may not put one into the studio either.
- **The versions are append-only** ✓: a version that is approved is immutable, and a
  change creates the next version. The row carries the **key of the object** that holds
  the bytes of the file and the **hash** of their content — never the bytes themselves.
- **The four eyes of the approval are unconditional** ✓: the author of a version may
  not approve it nor refuse it, and the refusal is a conflict. The approval is a
  permission of its own, so that the two eyes may be two different officers. A decision
  records **the moment it was taken** — a refusal carries the moment as well as the
  reason — so the trail of a version says when it was decided and not only that it was.
- **The state of the template follows its versions**: a version that waits for the
  approval makes the template `pending_approval`, an approved version makes the template
  `active` and names itself, and a refused version leaves the template `draft` again. A
  template that already has an approved version keeps it while a newer one waits — the
  version that may be rendered is not taken away by a draft. A **change** that calls a
  template with an approved version a `draft` (or `pending_approval`) is refused with a
  `409`: the state follows the versions, and the version that may be rendered is not left
  behind a state that says there is none. A template that has an approved version may
  still be **retired** — the guard is on the two states that say there is no version to
  render.
- **A template may only be `active` when it has an approved version** ✓, and a retired
  template is retired **for good**: there is no way back, and it gets no new version.
- **The reason of a refusal is bounded** ✓: the reason of a refusal stays with the
  version, and the row that carries it is bounded. The bound is **one**
  (`DocumentTemplatePolicy.RefusalReasonMaxLength`), and the column of the row follows
  it — the rule of the domain and the shape of the table cannot drift apart. A reason
  that is longer is refused at the boundary with a `400` that names the field `Reason`,
  and the domain refuses it as well — a reason that does not fit is never left to the
  database.
- **The level of a template never goes down** (§4.5): the level is fixed when the
  template is created, the change of a template does not carry it, and a version
  **inherits** the level of its template.
- **The version of the record travels in the `ETag` header** ✓ (D41): the two routes
  that change a template read it back from the `If-Match` header and refuse a caller
  whose hash is not the one the template carries (`412`). The **approval** of a version
  is refused with the same precondition, and the hash it compares is the one of the
  **template**: the contract of the web client carries no version of a version, so the
  caller holds no other. The answer of an approval **and** of a refusal carries the new
  `ETag` of the template: the decision moves the content of the record, so a caller that
  holds the old hash would otherwise be refused for its own decision. The answer of the
  **creation of a version** carries it as well — and the hash moves when the template
  waits for the approval of that version, which is the case of the **first** version: a
  template that already has a version that was approved stays `active`, and its hash
  does not move.
- **The number of a version is taken under a lock** ✓: the row of the template is
  locked (`SELECT … FOR UPDATE`) before the next number is read, and the transaction of
  the request is opened (`IUnitOfWork.FlushAsync`) before the numbering. The store hands
  out two numbers to two versions that are created at the same moment, and not the same
  one; the request that loses the race for the row is refused with a `409`, like every
  other write that lost it.
- **A version carries the key of its object under the prefix of the level** ✓ (§4.5): a
  version inherits the level of its template, and the key of the clean object is checked
  against the prefix of that level (`AttachmentStoragePrefixes`) when the version is
  made, so a key that was written under the wrong prefix is refused with a `400` and the
  field `StorageKey`.
- **Only the active version of an active template may be rendered** ✓: the record of a
  rendered document refuses anything else with a `422` and the code
  `TemplateNotApproved`.
- **The platform holds the lock of the document that is rendered** ✓ (A-18): two
  officers do not render the same document at the same moment, and the refusal is a
  `409` with the code `TemplateLockConflict` — the code the boundary of the CMS
  translates into the `409 TEMPLATE_LOCK_CONFLICT` of the contract of the web client.
  The lock is a **row of its own** (`rendered_document_locks`, keyed by the tenant and
  the document) and not a column of the record: the records are append-only, and the
  lock of a document is the lock of its last rendering. The **claim is one statement**
  (`INSERT … ON CONFLICT … DO UPDATE … WHERE`), so two officers never both believe that
  they hold the lock — the claim of a read-then-write would have let them. The lock is
  short (a quarter of an hour), an expired lock is no lock, and the officer that holds
  it may render the document again. The claim happens inside the transaction of the
  request (`IUnitOfWork.FlushAsync` before the claim), so a rendering that is refused
  leaves no lock behind.
- **The key of the clean object lies under the prefix of the level** ✓ (§4.5): the
  record of a rendering inherits the level of its template, and the platform checks the
  key it is given against the prefix of that level (`AttachmentStoragePrefixes`), so a
  key that was written under the wrong prefix is refused with a `400` and the field
  `StorageKey` — the two services share no runtime library, and a copy of the rule that
  drifted is caught at the boundary.
- **The clearance of the studio is one chain** ✓: the clearance is a right of the
  **caller** and not of the template, so it is asked once for the tenant
  (`ResourceType = "DocumentTemplate"`, `ResourceId = string.Empty`) and not once per
  template. The rule of the levels lives in the domain
  (`DocumentTemplatePolicy.IsVisible`), and the list and the read of one template ask
  the same question.
- **The rendering happens on the server of the backend-for-frontend** (D17): the platform
  writes no byte of the document. The **record** of the rendering is the platform's
  (D36), and it carries the key of the clean object and the hash of its bytes.
- **The permissions are five new keys** — `Workflow.DocumentTemplate.Read`,
  `Workflow.DocumentTemplate.Write`, `Workflow.DocumentTemplate.Approve`,
  `Workflow.DocumentTemplate.ReadRestricted` and `Workflow.DocumentTemplate.Render` — in
  the domain and in the contract of the clients, and the two catalogues are pinned to
  each other by a test. The clearance over the levels that are not the default one is a
  permission of its own, because the level of a template is the level of the template
  and not the level of an item.
- **The studio does not offer a checkout**: the lock of the studio of the CMS is the
  work of the backend-for-frontend (M4-T3), and the platform holds no lock of a
  template — the lock it holds is the lock of the document that is rendered.

## The GraphSpec templates of the AI (§2.1, D6)

- **The templates of the AI are the work of the platform** (D6): the platform owns the
  templates, their versions and the history of their approvals, and the
  backend-for-frontend relays the routes of the group and holds no state of them. The
  tables are `graphspec_templates` and `graphspec_template_versions` in the schema
  `workflow_mgr`, named apart in the published list of the tables (`cmsTables`).
- **The routes of the platform are the amendment `A-19`** and not the frozen contract of
  the boundary: `/api/v1/graph-specs` (`GET`, `POST`), `/api/v1/graph-specs/{id}`
  (`GET`, `PATCH`) and `/api/v1/graph-specs/{id}/approve` (`POST`). The wire of the group
  is the wire of the CMS (`snake_case`: `name`, `definition`, `version`, `status`,
  `author_user_id`, `approver_user_id`, `approved_at_utc`, `etag`), and the envelope of
  the page is the one of the platform (`page_number`, `page_size`, `total_count`,
  `has_more`).
- **A drafted template goes to the review at once** ✓: the create writes the first
  version in `in_review`, and a change creates the next version and sends it to the
  review again. A template that is approved is immutable, and only a change moves it.
- **The four eyes are unconditional** ✓ (D6): the approver of a version may not be its
  author, and the refusal is a `403` (`PermissionDenied`). The rule lives in the domain
  (`GraphSpecTemplate.Approve`), and the backend-for-frontend holds its own copy of it
  (the strict SOA) — the platform is the one that refuses the approval of the author for
  good.
- **Only a version that is in the review may be decided** ✓: a version that was decided
  is not decided again, and the refusal of the decision is a `409` (`Conflict`). A
  refusal carries its reason (the one thing the author has to read), and a reason that
  does not fit is a `400` that names the field `Reason`.
- **The version of the record travels in the `ETag`** ✓ (D41): the answer of a template
  carries the hash of its content in the header and beside the record, and the two routes
  that change it read the `If-Match` back. The precondition is **optional**, and a
  stale one is a `412` (`ETagMismatch`).
- **The name of a template is the name of a graph of the catalogue** ✓: the three names
  of the plan are `ocr_intake_classification`, `bilingual_draft_reply` and
  `linked_suggestions`, and a name outside the catalogue is refused with a `400` that
  names the field `Name`. The definition of a template is within the bounds of the
  payload of a run (256 KB), and an empty one is refused as well.
- **The permissions are three new keys** — `Workflow.GraphSpec.Read`,
  `Workflow.GraphSpec.Write` and `Workflow.GraphSpec.Approve` — in the domain and in the
  contract of the clients, and the two catalogues are pinned to each other by a test. The
  approval is a permission of its own, so that the two eyes may be two different
  officers.

## The hash of the rendering of a document (A-20)

- **The read and the write of the render hash** ✓ (P1-T8): `GET
  /api/v1/documents/{document_id}/render-hash` is relayed with the token of the caller and
  is **tenant and ACL filtered**; `PUT` and `PATCH` on the same path are the report of the
  backend-for-frontend, which renders the document in-process and reports the hash. The
  wire of the group is the wire of the CMS (`snake_case`: `document_id`, `sha256`,
  `classification`, `template_id`, `version`, `rendered_at_utc`, `storage_key`).
- **The platform writes no byte of the document** (D17): it holds the **record** of the
  rendering (D36), and the record carries the hash. The read reads the hash of the newest
  record of the document, and the write appends a record of its own — the record of a
  rendering is appended, and the newest record is the one that says how the document stands
  now.
- **The read is tenant and ACL filtered** ✓: a document that was never rendered is not
  there, and a document of a level the caller may not see is not there either. **The two
  refusals carry the same words** (`The document '...' is not there.`), so a caller cannot
  probe the existence of a classified document (§4.5). The clearance is the one of the
  studio (`Workflow.DocumentTemplate.ReadRestricted`), because the level of the rendering
  is the level of the template it was rendered from.
- **The write is the service principal with `X-Actor-Id`** ✓: the caller is the service
  principal of the backend-for-frontend, and when it acts for a human user it names that
  user in `X-Actor-Id`. The platform validates the actor against the tenant of the token
  (through the projection of the identity) before recording him; a pure system call records
  `system:cms-bff`. The write asks for the key of the write (D11).
- **The level of the rendering is the level of the template** (§4.5): the platform does not
  take the level from the caller, and the key of the clean object is checked against the
  prefix of that level (`AttachmentStoragePrefixes`). The lock of the studio is **not**
  taken on the write — the lock is the concern of the interactive studio, and the report of
  the backend-for-frontend is not an interactive rendering.
- **The permissions are the ones of the studio**: the read asks for
  `Workflow.DocumentTemplate.Read` and the write asks for `Workflow.DocumentTemplate.Render`.
  No new key is minted for this group.

## The records of the signatures of the documents of the CMS (D18, D51, A-21)

- **The record of a signature is the work of the platform** (D-8, D-15, D-36, D-51): the
  table `signature_records` lives in the schema of the CMS and the platform stores it and
  serves it, and the backend-for-frontend relays it and holds no state of it. The
  signature itself — the detached CMS of the level `B-T` and the time-stamp of RFC 3161 —
  is the work of the backend-for-frontend (D-55): the platform signs nothing, verifies
  nothing, and holds no trust chain of its own (D-2p is owed by the owner of the plan).
- **The table is a table of the CMS** (`signature_records` in the schema `workflow_mgr`,
  named apart in the published list of the tables as a table of the CMS).
- **The routes are the amendment `A-21`** and not the frozen contract of the boundary:
  `POST /api/v1/signature-records` (the write of the record), `GET
  /api/v1/documents/{document_id}/signatures` (the list of the signatures of a document),
  `GET /api/v1/signature-records/{signature_id}` (the read of one signature), `GET
  /api/v1/signature-records/{signature_id}/artifact` (the bytes of the CMS detached) and
  `POST /api/v1/signature-records/{signature_id}/verify` (the verification of the record).
  The wire of the group is the wire of the CMS (`snake_case`: `document_id`, `method`,
  `status`, `cert_thumbprint`, `timestamp_token`, `rendered_pdf_sha256`,
  `classification`, `signed_at_utc`), and the envelope of the page is the one of the
  platform (`page_number`, `page_size`, `total_count`, `has_more`).
- **The artifact and the verification live under the path of the records** ✓ (P1-T8, the
  `OBS-1` discovery): the matrix of the caller classes names `/api/v1/signatures/{id}/...`,
  and the platform serves them under `/api/v1/signature-records/{id}/...` — the record of a
  signature is served under the path of the records and not under the path of the
  signatures, the way its create route is. The two paths are one resource, and one prefix
  serves it.
- **The artifact carries the bytes of the CMS detached** ✓ (P1-T8): the row carries them
  and the artifact route is the one route that carries them out. It is **tenant and ACL
  filtered**: a record of a level the caller may not see is not there for the caller, and
  the refusal carries the same words as the refusal of a record that does not exist. The
  platform serves the byte as it is — it verifies nothing and holds no trust chain of its
  own (D-2p is owed by the owner of the plan).
- **The verification reports the state and the consistency** ✓ (P1-T8): the platform holds
  no trust chain (D-2p), so the verification does not verify a signature cryptographically.
  It reports the state the backend-for-frontend established and the consistency of the
  record with the rendering of the document: the hash of the bytes that were signed against
  the hash the document carries now. The signature holds when the state is *valid* and the
  hashes agree. It is **tenant and ACL filtered** like the read.
- **The signer is the caller** (D-20): the backend-for-frontend writes the record
  through the token of the caller, and the platform reads the identity of the signer out
  of that token and mints nothing. The record of the request carries the document, the
  method and the state, and **no byte of the signature** (Annex E).
- **The level of a record never goes down** (§4.5): the effective level is the higher of
  the level of the document that was signed and the level that was asked for. The
  platform knows the level of the document because it holds the record of the rendering
  (`rendered_documents`), and a document that is not there has no signatures.
- **A document of a level the caller may not see is not there for the caller**: the write
  and the list of the signatures of such a document are refused with a `404` that does
  not say whether the document exists, and the list of a document that is there holds the
  records of the levels the caller may see — the count of the list is the count of the
  caller. **The two refusals carry the same words**: a document that is not there at all
  and a document the caller may not see are refused with the same message, so a caller
  cannot probe the existence of a classified document.
- **A record of a level the caller may not see is one the caller may neither read nor
  list** (§4.5): a write whose effective level is a level the caller holds no clearance
  over is refused with a `403` (`AuthorizationDeniedException`), the way the studio
  refuses such a creation. The write asks the same chain the list asks.
- **The same signature is not written twice**: the same bytes of the same document,
  signed the same way, are one signature and not two. The second write changes no row
  and is refused with a `409` (`Conflict`).
- **The permissions are three new keys** — `Workflow.SignatureRecord.Read`,
  `Workflow.SignatureRecord.Write` and `Workflow.SignatureRecord.ReadRestricted` — in
  the domain and in the contract of the clients, and the two catalogues are pinned to
  each other by a test. The clearance over the levels that are not the default one is a
  permission of its own, because the level of a record is the level of the document it
  signs. **Each route asks for the permission of its own**: the list and the read ask
  for `Read` and the write asks for `Write`, and a test pins the three.
- **Every write asks for the key of the write** (D11), like every other write of the
  platform: a write that carries none is refused with a `400` that names the field
  `IdempotencyKey` before it touches anything.
- **What is not done yet**: the **trust chain** of the PKI (D-2p) is owed by the owner
  of the plan — the platform holds the state of the signature and verifies nothing — and
  the **relay of the backend-for-frontend** is the work of the CMS. The name of the
  table is owed to the CMS as well: it is written down in `CmsTableNames` there, beside
  the tables of the CMS that the platform stores.

## Containerization and release readiness

- **The images are pinned by their digest** ✓: every `FROM` line and every image of the compose file names the image as `tag@sha256:<digest>` of the multi-architecture manifest, and the PostgreSQL of the CI workflow is pinned as well. The tag may be moved; the digest may not, so a rebuild pulls the same layers.
- **The images are multi-stage** (`src/*/Dockerfile`): the SDK stage restores and publishes, the runtime stage carries only the output and runs as a user that owns nothing it does not need. Nothing may be written into the working directory of the container — see the lock of the engine above.
- **The compose stack takes its ports from the environment** (`API_PORT`, `UI_PORT`; 8080 and 8081 by default). The YouTrack of this host listens on 8080, so the stack runs on `API_PORT=8090 UI_PORT=8091 docker compose up -d`.
- **A definition's service level was unreachable**: the field was in the domain and in the row, but no request carried it, and the read path dropped it. The whole service level feature was dead without it.
- **The rounds of the scheduler failed with *a second operation was started on this context instance***: the activator of the platform resolved the job from the root of the container, so the database context of the platform was one instance that the four workers of the scheduler shared.
- **The portal of a local stack takes its token from the environment** (`AUTHENTICATION_DEVELOPMENT_TOKEN`): a stack has no identity provider, and the portal could not talk to the platform at all without it. It is a token of a single user, and every portal user is that user - a local stack only, and `.env.example` says so.
- **The container keeps the data protection keys in its temporary directory** (`/tmp/.aspnet/DataProtection-Keys`), so ASP.NET Core warns that they do not survive the container. The platform authenticates with a bearer token and does not use a cookie, so nothing depends on them.
- **No secret is ever baked into an image.** The connection string, the OIDC settings and the signing key come from the environment (`ConnectionStrings__*`, `Authentication__*`), and the compose file takes them from `.env`.
- **The logs are redacted** (`LogRedaction`): a password, a token, a connection string or a key never reaches a log, whatever the case of its name.
- **The logs carry no payload** (`LogRedaction`, the names of Annex E of the specification of the CMS): a prompt, a body, a subject, a note, a recipient, an email, a file name, the text of an OCR, a PIN, the output or the reason of a proposal, and the free-form metadata never reach a log, whatever the case of the name. The platform stores the tables of the CMS and serves them, so the data of a correspondence passes through it, and the table of the logs (`workflow_mgr.logs`) is the one the specification names. `DiagnosticLogScrubTests` writes a line through the real sink into the real table, reads the row back, and the payload is not in it.
- **TLS is enforced outside development**: the redirect and the strict transport header are only added when the service is not in development.
- **The outbox retries**: a message whose publisher fails stays pending, the attempt is counted, and the next round publishes it. The state change and the message were written in one transaction, so nothing is lost between them. The round is the scheduler's job (`outbox.dispatch`), and the host schedules it when it starts — a host whose scheduler cannot be reached says so and starts anyway.
- **The health check of an image asks the service over HTTP**: a command that only proves that the runtime of the image starts says nothing about the service. The image of the platform runs its own probe (`dotnet WorkflowManager.Service.Api.dll --healthcheck`), and the image of the portal runs the probe of the portal (`dotnet WorkflowManager.UI.Web.dll --healthcheck`, `src/WorkflowManager.UI.Web/Health/HealthProbe.cs`): the probe runs in a process of its own, so it starts no service and it needs none of the secrets of the service. The probe of the platform asks the readiness of the platform (`/health/ready`, a real check) and the probe of the portal asks its liveness (`/health`), and **both** of them read the **answer** of the service and not only its status code — a foreign listener on the port of the container answers `200` as well, and it is not the service. The body of a stranger is never written to the log of the container: only its size is. The wiring of the probe is part of the entry point of the process, and a test drives that entry point: a probe that is tested apart from the entry point is a probe that may not be wired at all.
- **The probe asks the service it was told to ask**: it follows no redirect to somewhere else, and it reads the body itself and not all of it — a foreign listener on the port must not be able to make the probe allocate (the probe reads at most 64 KiB and refuses a bigger body before it compares it). The timeout of the image (`--timeout=10s`) is longer than the timeout of the probe (five seconds), so the reason of the probe is written before the image gives up on it. A deployment may name the addresses of the service (`ASPNETCORE_URLS`) or its ports (`ASPNETCORE_HTTP_PORTS` / `ASPNETCORE_HTTPS_PORTS`), and the probe asks the one it is given — an empty variable is no variable, and a value that names no port is refused and not dropped in favour of another address. The two probes read an address the same way, and a test of the architecture holds them to it — including the addresses they refuse, the reason of the refusal, and the ports they read.
- **The whole answer of the probe has one budget**: the headers and the body share it, so a listener that writes the headers and then says nothing cannot keep the probe alive for ever — the probe gives up on its own and writes the reason of it (the clock of the client is unbounded; the budget of the probe is the only clock of the answer). The reason of a redirect says how long the place it names is and not what it is, for the place is the data of whoever answered. A deployment that serves https names its own certificate, and the trust of the image is not the trust of the host: the probe asks the host itself over the loopback and accepts the certificate of that host — a name that is not the host itself is refused as the client refuses it. A variable that holds nothing but spaces and a port above the range are mistakes of the deployment that the host refuses, and the probe refuses them too and names the variable that is wrong.
- **The access control denies by default**: a request without a matching entry is refused, and a list of another tenant is ignored.
- `.github/workflows/ci.yml` builds and tests the solution against a PostgreSQL service, on the **self-hosted runner of the house** (`[self-hosted, Linux, X64, workflow-manager]`, the disposable container of `ci/runner/`) — never on a GitHub-hosted runner.
- **The runner writes its tools where it may write them** (`DOTNET_INSTALL_DIR` and `RUNNER_TOOL_CACHE` point at `/home/ubuntu/...`): the default of the runner (`/opt/hostedtoolcache`) is owned by root inside the container, and `actions/setup-dotnet` fails there with `mkdir: Permission denied`. The image carries `postgresql-client` (`psql`), because the workflow prepares the schema and the roles of the deployment with it.
- **The CI runs on a database that has never run a job**, so a test may not assume that a table exists: the scheduler's test emptied the Hangfire tables before the storage had created them, and every run of the CI failed with `relation "hangfire.job" does not exist` until the storage was created first. The local database hid it, because it had the tables from an earlier run.

## Phase status

- **Phase 0** (repo, solution, guardrails, local PG) — done.
- **Phase 1** (`Core`: domain entities, ACL/ACE + pure evaluation, audit model, ports) — done.
- **Phase 2** (`Application`: use cases, ACL authorization service, extension hooks, pipeline behaviors) — done.
- **Phase 3** (`Infrastructure`: PostgreSQL persistence + migrations, Elsa adapter, Hangfire adapter, OIDC mapping, Serilog + OpenTelemetry, AI Manager client, transactional outbox) — done.
- **Phase 4** (`Client.Contracts`: public DTOs, permission keys, event payloads, typed client SDK) — done.
- **Phase 5** (`Service.Api`: REST endpoints, SignalR hub, OIDC/JWT bearer, CORS, rate limiting, health probes, secured Hangfire dashboard, the Elsa runtime host) — done.
- **Phase 6** (`UI.Web`: dashboard, definitions, instances with the checkpoint timeline, approval inbox with live updates, administration console) — done.
- **Phase 7** (mobile contract: lean payloads, executive queue, one-tap decision, SLA snapshot, the flow documented in `docs/mobile-integration.md`) — done.
- **Phase 8** (Dockerfiles, the containerised stack, the secrets/TLS/log-redaction audit, the default-deny hardening, the outbox retry, the CI workflow) — done.

All eight phases of the execution plan are implemented, and the engine works end to end: the host is wired, a definition's payload is read by the engine, and the whole life of a workflow — publish, start, gate, decide, run — is proved through the API (`WorkflowLifecycleTests`) and through the mobile surface (`MobileSurfaceTests`).

**What the platform can do now, beyond the plan:** it serves the tables of the Correspondence Management System (the projection of the HR/AD directory, the sequence of the reference numbers and the allocations made from it, and the correspondences themselves — the draft, the submit that takes the number, the item that is read back, the routing of an item, the links between two items and the boxes of the caller); it carries the mail of the CMS out to the relay (the outbox of the CMS, with its claim, its lease, its backoff and its dead letter); it stores the jobs of the OCR of the CMS with the pages they read, the index of their clean text and the rows of the runs of the AI, and it closes the jobs that are stalled; a definition the engine cannot read is refused when it is published; a step of a workflow can ask the AI Manager for an evaluation; a workflow can be cancelled; every state change of a workflow is reported to the clients; the audit trail says what was changed and can be read through the API; the access control lists are edited in the console; the jobs of the scheduler run in a scope of their own.

**What is still open:** nothing is known to be broken. The two items that were open — the workflow of the engine orphaned by a request that did not go through, and the outbox not tracking the invocations of the AI Manager — are closed.

**Defects found while proving it, and fixed:**

- The engine's lock could not be taken in the container, so the activity registry was never filled and every published definition failed quietly.
- The requests that publish a definition asked for no permission, so any authenticated user could publish a workflow of any tenant.
- The platform never followed the engine, so a finished workflow stayed running for ever and nothing could ever reach `Completed`.
- The adapter addressed the engine's workflow by the platform's id, so no instance could ever be advanced or resumed.
- Saving an aggregate twice in one request threw, because the row of an aggregate that was added in the same unit of work is not in the database yet.
- The mobile one-tap decision answered with a hard-coded *running*.
- **A fault in the engine never reached the platform**: the adapter threw it, the request was rolled back, and the instance stayed running for ever with every later call failing the same way.
- **A suspended workflow could not be completed**, so the platform and the engine parted ways for good: the engine finished the workflow and the platform dropped the outcome without a word.
- **A rejected gate left the workflow of the engine waiting** for a platform that was never coming, and the failure of the workflow was never published.
- **Nothing ever carried the events out**: the outbox was written and never dispatched, so the hub heard nothing at all.
- **The hub joined no group**, so even a dispatched event reached nobody: the actor of the request and the actor of the hub invocation live in two different scopes.
- **Every event of the hub carried an empty id and a default status**: the payload of the event was read with the name of the property in the code, and the payload is written in the conventions of the web.
- **The portal dropped every event**: it registered its handler for the abstract base of the events, and a message cannot be read into an abstract type.
- **Every visit of a page of the portal added a handler to the live channel**, and the channel was never closed: the connection lives in the scope of the circuit, not of the page.
- **Every event read as a change of state**: the events of the contract share one method and one shape, and the client read the first shape that fitted. The payload says which event it carries now.
- **The portal of a containerised stack could not talk to the platform at all**: it had no token.
- **Two requests could move the same workflow at the same time**, and the second one won — a gate on a workflow that had already ended.
- **The expiry of a gate was never applied**: the domain could expire a gate, and nothing did - the platform approved gates that had passed their deadline. The check of the expiry is a job of the scheduler now.
- **The jobs API always failed**: scheduling a recurring job ended in a 500, because the status of the job was read as the id of a job and the storage parses that id as a number. The status of a recurring job is looked up among the recurring ones now, and its id is safe in a path.
- **The activator of the platform was never in charge**: the host set the static `JobActivator.Current`, and Hangfire overwrote it when it built its global configuration - which happens when the server starts, after `Program.cs` runs. Nothing proved that the jobs get a scope of their own: the scope was tested in isolation, and the host's scheduler was never seen running a job of the platform.
- **A definition with a payload the engine could not read was published happily**, and starting an instance of it answered with an opaque `500`: the engine failed with an empty reference deep inside its own serializer, and the caller learned nothing about the reason. The platform asks the engine about the payload before it publishes a definition now.
- **No step of a workflow used the AI Manager**: the client of Platform 2 was there, it was tested, and nothing asked it for anything. The step of a workflow asks it for an evaluation now.
- **The portal had no test at all**: the console renders, it reads the groups and the trail, and the editor of the access control adds an entry and saves the list - none of it was proved.
- **The dashboard of the scheduler had no test** and the role of its administrator was in the code and in no contract, so an upper system could not know it.
- **The rate limit of the platform never applied**: the limiter was registered and no endpoint required it, so nothing was ever limited - and a limit that was one counter for the whole platform would have let one tenant starve the others.
- **The publish of a definition answered with another shape than the contract**: the client of the contracts reads a `WorkflowDefinitionDto` and the service answered `{definitionId, version}`, so the caller got a definition with an empty id - and the workflow it started with that id was refused.
- **The engine could be driven twice**: the platform drove the engine before it wrote its own row, so two requests that raced drove the workflow two steps on while the row of the platform moved one - the workflow ran a step the platform knew nothing about. The row is written before the engine is driven now.
- **The traces and the metrics of the platform never left the process**: the pipeline was built without an exporter, so everything it collected was dropped. A deployment that watches the platform names the collector it has now.
- **A workflow that waited or was cancelled changed its state in silence**: the domain raised no event for a suspension, a resumption or a cancellation, so the clients of the tenant kept showing the state the workflow had before.
- **The audit trail was written and never read**: there was no read port, no endpoint and no contract, so a trail that says who did what was of use to nobody but the database.
- **The paged urls of the typed client were malformed**: the page was appended with an `&` to a url that had no query, so every paged read of the client answered *not found*. The list of the definitions and the list of the instances were the two that worked - their urls already carried a query.
- **The audit record said nothing about the change**: the specification asks for the sanitized payload or the diff of the change, and the record carried the action, the resource and the outcome - nothing else. The reason of a refused or a failed request was never written either.
- **The entries of a list were appended, not replaced**: the code said the list holds exactly what was sent, and saving a list twice duplicated its entries. An entry could never be taken away.
- **Publishing a list created a second list for the same scope**: the chain then held two lists for the same resource, and the editor showed both.
- **The save of an existing list ended in a 500**: the entries were added without the id of the list they belong to, and the database refused them. The path was never taken before, because every save created a new list.
- **The client of the AI Manager had no test at all**: the platform's only integration with Platform 2 was never exercised - not the request it sends, not the answer it reads, not the failures it reports.
- **The identity of the caller had no test through the API** - the sync of the user, the groups and the roles.
- **The access control surface had no test at all**: the list of the tenant, the chain of a resource and the deny that beats the allow were never exercised through the API.
- **A token without a tenant was answered with the data of an empty tenant**: the helper that reads the claims of the token returned an empty string instead of nothing, and the refusal of the endpoints - which throws when the tenant is missing - never fired.
- **The invocations of the AI Manager left no trace**: the platform asked the AI Manager for an evaluation and nothing recorded that it had - the specification asks for the invocations to be tracked in the outbox (§6), and they are tracked there now.
- **The editor of the access control could not grant two of the permissions**: the dropdown of the permission held a list of its own, and `Workflow.Instance.Cancel` and `Workflow.Audit.Read` were not in it - so a workflow could not be cancelled and the trail could not be read for anyone whose permission was granted through the console. The dropdown is the catalogue of the platform now.
- **The invocations of the AI Manager were not shown anywhere**: the platform recorded the calls, the API could read them, and the console of the administration did not show them - an operator had to leave the console to learn what the platform asked. The console reads the records and shows them now.
- Two tenants that scheduled the same job on the same cron shared one recurring job, so the second one took the payload of the first away.
- The status of a job and its cancellation were not bound to the tenant of the caller, so a tenant could read the state of the job of another one and cancel it.
- A job nobody could run was accepted and retried ten times by the scheduler, and an invalid cron expression was answered with a 500 that hid the reason.
- The images of the containers were named by tag, so a rebuild could pull other content than the one that was tested.
- **The round that drives the engine again repaired a drive that was still in flight**: the platform commits the record of the open drive before it drives the engine, so the round (`engine.sync`, every 30 seconds) saw the drive while the request that asked for it was still working on it - the engine ran the step twice, and the request lost the race for its own workflow and answered with a `409` although its decision was committed. The round leaves a drive that was asked for a moment ago to the request that asked for it now.
- **The host of the tests ran the round that drives the engine against the tables of the tests**: the other jobs of the platform were scheduled with the cron that never fires, and this one kept the cron of the deployment - so the round read and wrote the workflows of the tests in the middle of a test and broke it with a conflict. Every job of the platform is idle in the host of the tests now.
- **The workflow of the engine was orphaned when the request that started it did not go through**: the engine writes its own tables with its own transaction, so its workflow was alive while the platform's row was not - and it waited for a step that was never coming. The request now undoes the work it did outside the transaction (`RequestCompensation`).
- **The host of the tests wrote its logs into the trail of a stack the tests do not own**: the host of the tests took the log connection of the configuration of the development, so the tests filled the log table of the live stack, and the CI - whose password does not authenticate - saw a host that could not start at all (92 of the 122 API tests failed). The host of the tests names the database of the tests now, and a deployment that names no database for the logs keeps them next to its data.

Nothing is known to be broken; what remains is a Flutter app in its own repository.

## The handoff package of Phase 3

The handoff to the integration phase is split between the two platforms, and
each repository carries the half that is its own:

| Artifact | Whose |
|---|---|
| `handoff/seed/workflow_mgr.sql` | **this repository** — the seed of the schema of the platform |
| `contracts/`, `handoff/signing_client.py`, `handoff/seed/ai_mgr.sql` | **Platform 2** (the AI Manager) |

- **The seed of `workflow_mgr` is here, and the seed of `ai_mgr` is not.**
  A seed that reaches into the schema of another service is a fixture that
  owns the data of another service, and **no seed grants a right**: the
  rights of the roles are the work of the initialisation of the database
  (`docker/postgres/init/02-create-runtime-roles.sql`).
- **The seed is idempotent**: it may be applied again and again and the
  state of the database stays the same, and its ids are written down and not
  generated — a seed that generates a new id on every application writes a
  new list of the tenant every time it runs.
- **The round trip over the two live schemas is proved** — the platform of
  this repository asked the AI Manager for an evaluation through its own
  shipped client (`AiManagerClient`), against a live model, and the money of
  the call was booked and settled in the schema of Platform 2. The
  transcript is
  `docs/evidence/2026-12-30-the-round-trip-over-two-live-schemas.md` and the
  report of the round is
  `docs/audit/2026-12-30-the-round-trip-over-two-live-schemas.md`. The
  package itself is described in `handoff/README.md`.
- **The money of the round trip was booked on the tenant of the deployment
  of the AI Manager**, not on the tenant of the platform: the shipped client
  names no tenant, and the compatibility surface answers for the tenant of
  the deployment. The two seeds are not symmetric, and the report says so.

## The releases of the platform

- **a release of the platform is a tag, and the tag is its only name**: the tree keeps
  no version string — there is no `<Version>`, no `VersionPrefix` and no
  `AssemblyVersion` in any `*.csproj` or `*.props` of this repository — so a release is
  named by an **annotated tag** `v<major>.<minor>[.<patch>]` on the **release commit of
  `master`**. The tag cannot be merged again, and a branch can, so the branch of a
  release is removed and the tag is kept.
- **the release of the day is `v0.26.0`**, annotated, on
  **`2ee4c96ba8d9eaac1f60489810158cb668e542d6`** — the commit
  *`WM-140: the release of the platform v0.26.0 — the override of the stack runs
  the images of the release`* (the pull request **#283**, `develop` → `master`,
  landed as a **squash**), cut on **2027-01-02**. The story was carried by the
  branch `feature/WM-140` (the commit `7286aa9`); the pull request that carried
  it into `develop` is **#282** (the merge `e63f59d`), the one that carried the
  **records** of the card is **#284** (the merge `8ab6cb1`), and the promotion
  that carried the records into `master` is **#285** (the merge `249e916`, a
  **squash** too). The tree of `src/` did **not** move with any of them — it is
  `dc8283f222842a1ca1b22b6ff2ad75727be93567` on the two heads — because the
  card is a change of the **deployment** and not of the platform: what it
  carries is the **name of the image** that the stack of this host runs (the
  three defaults of `docker-compose.image.yml` name `0.26.0` now).
- **the images of the release of the day are the ones the host runs**: the API is
  `sha256:b4ee7b5686df11dd404a6d8e4278114d2b2b034a18efbae7fcb9b7aa112456eb` and
  the portal is
  `sha256:9ea220eb42cb7e1b0cb188f4a705d611376c57c15e2fdc8e7d326aca596d964c`.
  The number of the release and the name of the commit (`sha-2ee4c96…`) answer
  the **same** two digests, and the digest of the **running container** is the
  digest of the registry: a container that answers a **name** proves nothing,
  because the name is the name of the last push.
- **the pipeline of the house is green on the heads of the release of the day**:
  the build of `master` (`53256337965`) and its publish with the probe
  (`53256337923`), the publish of the **tag `v0.26.0`** (`53256370714`), the
  build of `develop` (`53144584890`) and its publish (`53144584873`), the build
  of the branch (`53144580713`) and its publish (`53144580723`), and the build of
  the pull request of the promotion (`53256334082`) — every one of them
  **success**. Two things went wrong on the way and they are written down in
  the transcript (`docs/evidence/2026-12-31-the-release-on-this-host.md`, the
  section *The card of the release v0.26.0: WM-140*): the probe of the publish
  run of the **previous** head of `master` (`53141597520`) died on a **network**
  timeout while it pulled the image of the portal by its digest (the job was
  re-run and it went green), and the **runner of the house was offline** for
  about twenty minutes — its container was gone, so the runs of the new heads
  stood in `queued`, and **a queued run is not a failed run**. The runner was
  brought back with the command of the house
  (`docker compose -f ci/runner/docker-compose.yml up -d`).
- **the release before it is `v0.25.0`**, annotated, on
  **`60baa1ab8cce82910774870e5010452e6551bf42`** — the commit
  *`Merge develop into master`* (the pull request **#243**), cut on
  **2026-12-31**.
- **the shape of that release is a merge commit**, and not a squash: the content of
  `develop` reached `master` through the pull request **#243** (*`Release develop into
  master`*, the head `develop` and the base `master`), so **`develop` was an ancestor of
  `master`** at the moment of the release, and the two trees answered the **same** value —
  **`f090547e3ea596d1c33e133663045c31edb22c9a`** (the tree of the release commit, and
  the tree of `master` at the moment of the release).
- **the shape of a promotion is not the shape of a release, and a promotion has no one
  shape — it has the shape of the way it landed**: the promotion that carried the **first
  record** of the release (the pull request **#245**) landed as a **squash** — the head of
  `master` was **`84d8b5b`** and **`develop` was not its ancestor** — and the promotion
  that carried the **second** one (the pull request **#247**) landed as a **merge commit**
  (`9f03c34`), because **GitHub refused the squash**: the release branch already carried
  the same content under other hashes, so the merge **conflicted**, and the fallback of
  the promotion took the side of `develop` and committed the merge. The promotion that
  carried the **third** one (the pull request **#249**) landed as a **squash** again —
  the head of `master` was **`f91de02`** and **`develop` was not its ancestor** — and
  the promotion that carried the **fourth** one (the pull request **#252**) landed as a
  **merge commit** again (`1ebab14`, *`Merge develop into master`*): **GitHub refused
  the squash** once more, the merge conflicted in **two** files, and the fallback of
  the promotion took the side of `develop` and committed the merge — so **`develop`
  was an ancestor of `master`** again, and the two trees answered the **same** value
  (`90b7b26f2d20ac0c7ecdd077e62a208658459fca`). That is the rule itself: the shape
  is whatever the way it landed made it, and the content is the same in every one of
  them. **The list of the shapes grows with every promotion that follows, and no
  promotion needs a record of its own to hold the content** — the rule a reader asks
  is the **tree** of `master` against the **tree** of `develop`, and not the shape of
  the promotion that carried it. **What holds in every
  promotion is the content, not the graph**: the tree of `master` and the tree of
  `develop` answer the **same** value, and the **tree of `src/`** is the same in the
  release and in the head of `master` —
  **`3790dff7480bf8b0f43234afa068833ee5a1161a`** in both — so a round that writes
  documents only does not move the **platform**, and the platform of the release of the
  day is the platform of the head of `master`. A reader who wants to know whether the
  content of `develop` reached `master` asks the **trees** and not the graph: a squash
  breaks the graph and keeps the content. The tag `v0.25.0` still names the release
  commit `60baa1a`, and the number `0.25.0` still names its image.
- **the head of `master` moved the platform with the card `WM-132` and with the card
  `WM-124`**: those cards are changes of the **platform** and not of the test suite, so
  the tree of `src/` of the
  head of `master` is **`dc8283f222842a1ca1b22b6ff2ad75727be93567`** now, and not the
  tree of the release (`3790dff…`) any more. The image the host runs is the
  **released** image `0.26.0` now (the card `WM-140` moved the stack of this
  host onto it): a release is not the go/no-go of a change, the change is
  proved by its gate, and the deployment of the host is proved by its own trail.
- **the pipeline of the house is green on the heads of the release of the day**: the run
  `52946236612`, whose head is `7218f7b` on **`develop`**, and the run `52951579376`,
  whose head is `60baa1a` on **`master`** — both **success**. The **publish** of the
  two heads is green as well: the run `52951579015` (`master`) and the run `52951632904`
  (the tag `v0.25.0`). The runs of the **later** heads are read from the transcript
  (`docs/evidence/2026-12-31-the-publish-run.md`, the section **The runs of the later
  heads**), and a head of `master` that the
  records moved on from is a **different** head with its **own** runs — a name of a
  commit is not the address of a run, and the number of a run is not the number of a
  release.
- **the tag before `v0.25.0` is `v0.24.0`** (2026-12-31), on `13f6088` (*`Merge pull
  request #237 from mamed/release/develop-into-master-20261231`*).
- **a release is not an answer**: the cut of a tag says that the content of `develop`
  reached `master`; it says nothing about the rows the owner of the plan still owes —
  the trust chain of the PKI, the tenant of the upstream service, the route that calls a
  run off and the identity provider of the ingress — and the cards of those rows live in
  the board of the **CMS** repository, not in this one.
- **a release of the platform is also an image, and the image is the way it travels**:
  the tree of a release does not travel, and the **workflow** `.github/workflows/publish.yml`
  publishes the **two** images of the platform — the API (`ghcr.io/mamed/workflow-manager`)
  and the portal (`ghcr.io/mamed/workflow-manager-ui`) — under the name of the owner of
  the repository. The names are **two**: `sha-<commit>` is the image of one **tree**, and
  the **number** of the release (`<major>.<minor>[.<patch>]`, the tag without
  its `v`) is the image of the release. The **override** `docker-compose.image.yml` runs
  those images and builds nothing (`build: !reset null`): a deployment that runs the
  release pulls it, and a deployment that builds the tree runs another thing.
- **the name of a commit is not the address of an image — the digest is**: a build of
  this repository is **not reproducible byte for byte** (the layers carry the time of the
  build), so two builds of one commit are **two** images, and the registry holds the
  digest of the **last** push under a name. The push of `master` and the push of the
  tag of `v0.25.0` carried the same commit and published **different** digests under the
  same name `sha-60baa1ab…`. A deployment that wants a fixed image pins the **digest**
  and not the name.
- **the publish is proved by a probe that pulls the image back by its digest**: a job that
  probes the image it built proves that a build works, and a job that probes the image the
  **registry** holds proves that the registry holds it. The probe runs the migrations of
  the image **inside** it against a live PostgreSQL, and asks the API and the portal
  whether they answer. The run of the release is `52951632904` (the push of the tag
  `v0.25.0`, head `60baa1a`), and the images of the release are the API
  `sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b` and the
  portal `sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618`.
  The rule of the files of the release — the names of the images, the runner that builds
  them and the name of a release — is proved by
  `tests/WorkflowManager.ArchTests/ReleaseImageContractTests.cs`.
- **a deployment of the release is made with the files of the repository**: the stack
  (`docker-compose.yml`), the override of the published images
  (`docker-compose.image.yml`, which resets the build and names the number of the
  release) and, for a stack without an identity provider, the overlay of the local
  stack (`docker-compose.override.yml`, the symmetric key of the development mode and
  the token of the portal). The command is
  `docker compose -f docker-compose.yml -f docker-compose.image.yml -f docker-compose.override.yml up -d`,
  and it **pulls** the release and builds nothing. The ports come from the
  environment (`API_PORT`, `UI_PORT`).
- **the digest of a running container is the proof that the release runs**: the digest
  of the container of the API and the digest of the container of the portal are read
  with `docker inspect <container> --format '{{.Image}}'` and are compared with the
  digest that the registry answers under the number of the release. A container that
  answers a **name** proves nothing — the name is the name of the last push.
- **a check of a credential of a database answers nothing over the loopback of the
  container of that database**: the `pg_hba.conf` of the database **trusts**
  `127.0.0.1`, so a `psql` that runs **inside** the container of the database never
  asks the password, and it answers as if every password were right. The check that
  answers the truth comes from **outside** (`psql -h 127.0.0.1 -p <port> -U <role>`)
  or over the network of the stack, which is the path the API takes.
- **the scripts of the initialisation of the database run once, on an empty volume**:
  the roles of the split are created with the passwords of the environment of that
  moment, and a password that is **changed** afterwards is changed by the deployment
  itself (`ALTER ROLE`). A volume that was made before the split, or a password that
  was changed after the volume was made, is a deployment that has to change the role
  by hand — or that starts from an empty volume (`docker compose down -v`).
- **the release of the platform runs on the containers of this host**, and the
  transcript of it is `docs/evidence/2026-12-31-the-release-on-this-host.md` and the
  report of it is `docs/audit/2026-12-31-the-release-runs-on-this-host.md`. The
  round changed **no** line of `src/`: the crash loop that the deployment found was
  in the **state** of the database of this host and not in the platform. **A
  healthy container is not a proof that the deployment works**: the probe of the
  image answers about the API, and the route of the health check of the API does
  not touch the table of the logs — the API of the release answered `Healthy` for
  the whole of the deployment while its **trail** was silent, because the
  credential of the role of the logs was broken and the sink reports its failure
  on the error stream of the container, which nobody reads. **A deployment is
  proved by the trail**: the count of the rows of `workflow_mgr.logs` that the
  **deployment** wrote, twice, and the difference of the two counts.
- **a gate that runs against the database of the host measures the database of the
  host**: the database of the tests of this host (`workflow_manager_api_test`) is
  **persistent** — it lives in the volume of the database of this host and carries
  every run that came before it — while the pipeline of the repository runs against
  a database that is **made fresh** every time. A round that runs `gitwf test` on
  this host gives the suite **a database of its own** —
  `WM_TEST_DATABASE=workflow_manager_api_test_<the round>` (`TestDatabase.TheDatabase`
  reads it) — so that two rounds and two worktrees never empty the tables of one
  another. The gate of the branch `feature/WM-131` **failed twice** before it
  passed (21 and then 26 failures, every one of them a refusal of a permission),
  on **two different sets of tests**, and the state that made it fail could not be
  reproduced: the same commit is green in the pipeline (the run `53024472137`) and
  green on this host afterwards, and **no line of `src/` changed** in that round.
  The transcript is `docs/evidence/2026-12-31-the-release-on-this-host.md`, the
  section *The gate of the branch that failed twice*.
- **the name of the database of a test project is read from the environment, or it is
  a shared table waiting to be emptied**: the suite empties the tables of the
  platform before every test, so two runs at the same moment empty the tables of one
  another — the test that writes a row while the other run empties the table reads
  nothing back, and the failure is reported by the test and not by the run that
  caused it. The **API** project reads `WM_TEST_DATABASE` and the **Infrastructure**
  project reads `WM_INFRA_TEST_DATABASE` (`TestDatabase.TheDatabase` of each), and a
  round that runs the gate of this host names **both**: a database of its own for
  each project of the suite. The card is `WM-134`, and the round of the release of
  the day closed it: **the change was in the test suite and not in the service**, so
  no line of `src/` changed and the image of the release is the image of the code
  that is promoted. The proof of the collision is the log of the database — the
  `INSERT` of the row of the test and the `SELECT` that found nothing — and it is
  in the transcript of the release, the section *The gate of the promotion
  collided with another run of the suite*.
- **two runs of the suite are one run**: the gate of a promotion and a run of the
  solution that another round started at the same moment are not two independent
  measurements — they are one measurement of one database, and the failures that come
  out of it belong to the collision and not to the code that is promoted. **Only one
  gate runs at a time on this host**, and a run that is stopped leaves its sessions
  behind: a session of a killed run holds its locks, and the next run waits for them
  (`IO` on the `TRUNCATE` of the suite is the witness of it).
- **the trail of a deployment may be broken by the test suite of this repository**
  ✓: a **role** belongs to the **cluster** and not to a database, and
  `tests/WorkflowManager.Infrastructure.Tests/LogsWriterIdentityTests.cs` used to run
  `ALTER ROLE workflow_manager_logs PASSWORD '…'` and never put the password of
  the deployment back — so a run of the suite against a cluster that a deployment
  also uses silenced the **trail** of that deployment, silently: the container
  stayed `Healthy` and its trail stopped. The card of the fix is `WM-133`, and it
  is **Verified**: the identity of the writer of the logs is proved with a change
  of role, and the credential of the role is never touched. The
  **rows of the deployment** are the proof and not the rows of the table:
  the table of the logs is shared on this host (the suite of the CMS repository writes
  into it), so the count of the table grows while the deployment writes nothing.
- **the name of the database of a test project is part of the measurement of the
  gate** ✓: the rule of `WM_TEST_DATABASE` above holds for the **API** project
  (`tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:27` reads it) and **not**
  for the **Infrastructure** one
  (`tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs:17` names
  `workflow_manager_infrastructure_test` in the code), so two runs of the suite that
  are alive at the same moment empty the tables of one another. The gate of the
  promotion of `WM-131` failed on **sixteen** tests of that project for that
  reason, the API project was green in the same run, and the Infrastructure project
  was green (258/258) when it ran **alone**. The card of the fix is `WM-134`.
- **the rule of the name of the database holds for both projects now, and the
  project creates the database it names** ✓: **both** test projects create the
  database they name (the API project used to create the constant of the code and
  the Infrastructure project used to create nothing at all). The rule has a test
  of its own in each project (`TestDatabaseNameTests`), and the card `WM-134` is
  **Verified**. The change was in the **test suite** and **not** in the service,
  so **no line of `src/` changed** and the tree of `src/` of the release
  (`3790dff…`) is the tree of the code that was promoted.
- **a gate of this repository used to break the deployment of this host, and the
  repair came after the gate**: the suite changed the password of the **cluster-wide**
  role of the logs, and the deployment of this host lives in the same cluster — so
  the sink of the platform lost its credential and the **trail of the deployment
  went silent** while the container still answered `Healthy`. After every gate, the
  role was restored with the value of the deployment (`.env`,
  `DATABASE_LOGS_PASSWORD`, applied with `ALTER ROLE workflow_manager_logs
  PASSWORD '…'` as the owner of the schema) and the trail was proved by the **rows
  the deployment wrote** (`workflow_mgr.logs`, `message like 'Request finished%'`).
  **The repair of the deployment was not the repair of the card**, and the card
  `WM-133` is now **Verified**: the suite changes the role and never its credential,
  so a gate of this host does not break the deployment any more — and the repair
  above is the shape of the **last** gates that needed it.
- **the sink of the platform writes on a ten-minute tick, so the trail of a
  deployment that just came back is empty for the first minutes**: a reader that
  asks the table right after the repair reads a table that has not moved, and a
  reader that asks the **count** of the table reads the rows of the tests of the
  repository as well (they write into the same table). The proof is a row that
  carries the **request of the deployment** (`Request finished "HTTP/1.1" "GET"
  "http://"localhost:8080""/health/ready" - 200`) and a timestamp **after** the
  repair.
- **a test that collects what the platform writes while the platform writes it reads
  the collection under the lock the writer writes it under**: the callback
  `ActivityStopped` of the test of the **traceparent** runs on the thread of the
  platform and appends to a `List<ActivityTraceId>`, and the test read the list
  outside the lock — so the assertion enumerated a list that was being changed, and
  the gate of the merge of the documentation of `WM-131` failed with `Collection was
  modified; enumeration operation may not execute` (the transcript is
  `docs/evidence/2026-12-31-the-release-on-this-host.md`). The card is `WM-135`, and
  the fix is in the **test suite** and not in the service.
- **a statement of the test suite waits 180 seconds, and not the thirty of the
  driver**: the suite empties the tables of the platform before every test — the
  **thirty-five** tables with their cascades — and the emptying of a database that
  carries the migrations of the engine and the work of the machine takes more than
  the default wait when the host is loaded (the load average was above **29** on 32
  cores when the gate of `WM-131` failed on it, and the same statement takes
  **1.2 s** on a quiet machine). The two test projects give their statements that
  wait through the **connection string of the test database**
  (`CommandTimeout = CommandTimeoutSeconds`), and a statement that is slow is not a
  broken statement. The card is `WM-136`.
- **the package of the registry has to be the worker's own**: the token of the workflow
  may write a package that the **workflow itself created**. The two packages of the
  platform were created by a **personal token** at first, and every push of the workflow
  was refused with it (`denied: permission_denied: read_package`) — the packages were
  deleted (the images of the release of the day were preserved, with their digests
  unchanged) and the workflow created them itself. The report is
  `docs/audit/2026-12-31-the-release-of-the-platform-is-an-image.md`, and the transcript
  is `docs/evidence/2026-12-31-the-publish-run.md`. The round that **ran** the release
  on the containers of this host is `WM-131`: its transcript is
  `docs/evidence/2026-12-31-the-release-on-this-host.md` and its report is
  `docs/audit/2026-12-31-the-release-runs-on-this-host.md`.
- **the runner of the publish is the runner of the house** (`[self-hosted, Linux, X64,
  workflow-manager]`), like every other job of this repository: the house never uses a
  runner of GitHub.
- **a sentence that names the pull request that carries it names the pull request
  before the last one**: a round that keeps adding a sentence to the end of its own
  transcript writes the sentence **before** the pull request that carries it exists, so
  the name in it is always the promotion of the round **before** the last one. The
  round of the release of the day said in its last section that the pull request
  **#271** carried it, and the pull request that carried that very sentence was
  **#273**. The rule is: the truth about the pull requests of a round is read from
  the **board** (`gh pr view` on each one) and not from the prose of the round, and a
  round that says what it carried names every pull request **one by one** — the list
  is in the transcript of the release, in the section *The pull requests of the round,
  named one by one*, and the report names them too. The card of the correction is
  `WM-137`.
- **a story carries an annotated tag named after its card, and the branch is removed
  afterwards**: the tag `WM-131` is annotated on the tip of the story branch
  (`185d1cc`), and the branch `feature/WM-131` is deleted on the remote and on this
  host — a branch can be merged again and a tag cannot, so the tag is the name that
  stays.
- **the branches that outlived their story are tidied the same way** ✓ (`WM-141`):
  seven story branches of the rounds of the release — `feature/WM-123`,
  `feature/WM-125`, `feature/WM-126`, `feature/WM-127`, `feature/WM-128`,
  `feature/WM-129` and `feature/WM-130` — were still on the remote with their tip
  already an ancestor of **both** `develop` and `master`, and without the tag of
  their card: the rule of the tag was adopted with `WM-124`, and the branches that
  were already gone kept their tag while these seven kept neither. Each of them now
  carries an **annotated tag** named after its card, on the tip of its own branch
  (`WM-123` on `7f60224`, `WM-125` on `2bf10fb`, `WM-126` on `e710b91`, `WM-127` on
  `2668774`, `WM-128` on `6f2d311`, `WM-129` on `ef24ae6`, `WM-130` on `18fe8c2`),
  and the branch is deleted on the remote and on this host. The tag is written
  **before** the branch is removed, and the tip of the tag is **the tip of the
  branch** — a tag that names another commit is a name of nothing. The repository
  carries now **no branch of a story** but the one in flight: `develop`, `master`
  and the branch of the round.
- **the suite may not change the credential of a role** ✓ (`WM-133`): a role in
  PostgreSQL belongs to the **cluster** and not to a database, and the deployment of
  this host opens the connection of the sink of the logs with the credential of
  `.env` (`DATABASE_LOGS_PASSWORD`) — so a suite that sets the password of the role
  of the logs silences the **trail** of every deployment of the cluster while the
  deployment keeps answering `Healthy` (the failure of the sink is a line on the
  error stream of the container, and nobody reads it). The identity of the writer of
  the logs is proved with a **change of role** now (`SET ROLE "workflow_manager_logs"`
  on the connection of the owner of the database): the rights the test runs under are
  the rights of the role — `current_user` is the role, the role is not a superuser,
  the write and the read of a line of the trail succeed and the change of a line is
  refused with `42501` — and the credential of the role is never touched. A third
  test reads the credential of the role before the exercise and after it and says
  that the two are the same, and a rule of the **architecture**
  (`SharedRoleCredentialTests`) refuses a source of the suite that changes the
  password of a role. The change is in the **test suite** and not in the service.

## Git and host tooling

- `develop` is the base branch, `master` the release target. Never commit straight to `develop`.
- The repo is registered in `/home/fekry/Projects/.hermes/youtrack-map.json`: project `0-28`, board `201-35`, VCS processor `468-35`. `gitwf start` and `yt-project` resolve that mapping themselves, so the map is never edited by hand.
- **The remote is `github.com/mamed/WorkflowManagerService`**; `develop` and `master` are pushed and track it. `gitwf test` (the suite *and* the `codecheck` gate) and `gitwf finish` / `gitwf promote` (the merges, each behind the same gate) all run on this repo. The merges go **through a pull request**, so the feature branch outlives the merge until it is deleted by hand.
- **The mechanical gate carries a baseline of the findings that were already there** (`.codecheck-baseline.json`): **36 findings of the format of `dotnet format`**, all of them in the files that the older stories left behind. After the baseline, only a **new** finding fails the gate. The baseline is never regenerated to make a gate pass, no threshold is lowered, and no test is deleted to go green.
- The branch that carries phases 2 to 8 (`feature/phases-2-8`) was made by hand before the tooling was there, so it has no issue key; every branch made afterwards is `feature/<ISSUE-ID>` (`feature/WM-3` for the work of issue `WM-3`).
- **The semantic gate finds real defects.** It caught a regression of the change that let the clients hear the events: the helper that reads the claims of the token returned an empty string instead of nothing, and the refusal of a caller without a tenant - which throws when the tenant is missing - never fired. The reads filtered on an empty tenant and the writes stored rows of an empty tenant.
- `gitwf`, `yt-project`, `codecheck` and `design-review` are all installed on this host. **`design-review` was patched for this host**: it hands the diff to the reviewer through the **standard input** (a single argument of the operating system is limited to 128 kilobytes, and the diff of this repository is far larger), it passes the **model** explicitly (the `claude` CLI refuses to run without one; `unrecognized_model` on stderr is only a warning), it reads the **working tree** when there is uncommitted work (the diff of `base...HEAD` alone would show nothing), and it takes a `--scope` that limits the review to a path. A review of one file takes about four minutes on the local model and the whole change of the release about nine, so the budget has to be generous — the default of 600 seconds is not enough. A refusal without its reasons is not actionable, so the tool prints the findings of the reviewer when it fails. **The tool hangs on a wide scope**: a scoped review of the application layer ran for over an hour without a word, and a review of the whole change of WM-55 timed out after 1300 seconds. A narrow scope answers in a few minutes — the reviews of `src/WorkflowManager.Core/Auditing` and of `src/WorkflowManager.UI.Web` both answered with a verdict — so the semantic gate runs with a `--scope` that names the changed area. The counting of the tool is unreliable: a review whose findings are all minor is reported as a failure, and the verdict of the reviewer is in the text.
- **`gitwf` was patched for this host's YouTrack**: the instance serves `/api/issues` (the old `/api/rest/issues` is gone, and the call answered 404), and the readable id of a new issue is only returned when it is asked for (`?fields=idReadable`). Without that second call the branch would be named after a placeholder.
- **The merges of `gitwf` go through a pull request**, and the tool now brings the local base branch up to date afterwards. Before that patch the local `develop` stayed behind the remote, and a `git checkout develop` threw the merged work away — the work was safe on the remote, but the working copy looked untouched.
- **The release merge conflicts with itself when the release was made by a squash.** The squash puts develop's content on the release branch under other hashes, so the next release merge has an old merge base and conflicts on the files that both sides changed. `gitwf` resolves it the only way a release can be right — the release takes the content of the base branch — and then **checks that the release carries exactly that content** before it pushes. The check is the point: a release that carries a mixture is refused.
- **A merge that succeeds can still mix the content of two branches** when both changed the same file in different ways — the release took the entries of a package file from both branches and the build failed with *NU1506: Duplicate 'PackageVersion'*. The check runs after **every** merge now, and the release that carries a mixture is repaired: it takes the content of the base branch (the repair starts from the release on the remote, because a pull request merges there).
- **GitHub's API refused to create a pull request** — `POST /repos/<repo>/pulls` answered **HTTP 500** again and again (the compare endpoint and the reads worked, so it was the server, not the repository). `gitwf` now merges locally when the pull request cannot be made, and `develop` is **not** protected, so a direct push is allowed. The merge of issue `WM-4` went that way: a plain merge commit on `develop` and a squash on `master`, without a pull request.
- **A merge can fail without a word** — the pull request of a change was never created, the merge never happened, and the branch was deleted afterwards: the work was only on the remote branch. The output of `gitwf` says what happened, so read it whole and not the last line: `gitwf finish` prints the tests, the gate and the merge, and the merge is the last line of all.
- The YouTrack states of this project are `Submitted`, `Open`, `In Progress`, `Fixed` and `Verified`; a merged issue goes to `Verified` (`POST /api/issues/<key>` with `customFields`, and every value needs its `$type`).
- Host policy that still applies: `~/.config/opencode/AGENTS.md`, `~/.config/agent-policy/git-workflow.md`, `~/.config/agent-policy/code-quality.md`.

# >>> agent-policy:ci-runners >>>
# CI runner policy — applies to this repository.

# Self-hosted CI runner policy — applies to every repo on this machine

**Canonical policy: `~/.config/agent-policy/ci-runners.md`** and skill
`self-hosted-ci-runner`.

1. **Never use GitHub-hosted runners** (`ubuntu-latest`, `ubuntu-22.04`,
   `ubuntu-24.04`, `macos-latest`, `windows-latest`) — including inside
   `strategy.matrix` or `workflow_dispatch` inputs. Private repos hit the
   account spending limit before jobs start.
2. **Every new repo on this devbox MUST use local runners from day one.**
   Before pushing any `.github/workflows/*.yml`, scaffold `<repo>/ci/runner/`,
   set `runs-on: [self-hosted, Linux, X64, <repo-label>]` on every job, register
   once (`CI_RUNNER_REGISTER_ONLY=1`), start it, and confirm it is `online`.
   (Use `network_mode: bridge` to avoid exhausting Docker address pools.)
3. Runners run **only in disposable Docker containers** under `<repo>/ci/runner/`
   (one runner + explicit compose `name:` + named registration volume per repo).
   No systemd unit, no `~/.cache/actions-runner`, no host runner process.
4. Register once with `CI_RUNNER_REGISTER_ONLY=1` so the one-off container exits.
5. For `docker:28-dind`, use `entrypoint: ["dockerd"]` with `--tls=false`,
   `--host=tcp://127.0.0.1:2375`, and `--host=unix:///var/run/docker.sock` (avoids
   the `DOCKER_TLS_CERTDIR=""` port-2375 double-bind). Publish zero host ports.
6. Never report CI as "blocked by spending limit" (or cite an older green run)
   without first checking `gh api repos/<owner>/<repo>/actions/runners`,
   `docker ps -a --filter name=runner`, `grep -rn "runs-on:" .github/workflows/`,
   and `gh run view <id> --log-failed`.
7. **Common self-hosted traps** (full playbook in `~/.config/agent-policy/ci-runners.md`):
   bake CLI tools & put `/home/ubuntu/.local/bin` on `PATH` (no `sudo`); install
   `libsqlite3-0` for `mypy`; share workspace/`/tmp` (`1777`) volumes with `dind`
   and clean `/tmp` artifacts between runs; no `+`/`*` in Actions expressions;
   wait ~30–60s after recreate for session reconnect; confirm non-zero test counts
   in CI logs (never trust silent exit 0).
7. On any CI failure, follow `~/.config/agent-policy/ci-playbook.md` (check
   runner logs, `libsqlite3-0`, `PATH`/baked-in tools, DinD bind mounts,
   `/tmp` leftovers, Actions expression syntax, non-zero test counts) and wait
   for a real green self-hosted run on every job before moving on.
# <<< agent-policy:ci-runners <<<
