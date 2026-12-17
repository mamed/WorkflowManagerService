# Mobile companion — integration contract

The Flutter app talks to the platform the same way every other client does: over the
versioned REST surface and the real-time channel, with the shapes of
`WorkflowManager.Client.Contracts`. It never references the Application or the
Infrastructure layer, and it never sees an engine, a scheduler or a database type.

The mobile surface is deliberately **lean**: a phone shows a queue of decisions and a
handful of states, not the whole administration console. Every payload below is a
fraction of its desktop counterpart.

## Authentication

The mobile app signs in with the identity provider of the tenant and keeps the
access token.

| Step | How |
|---|---|
| Login | The OIDC authorization code flow with PKCE, started by the app. |
| Scopes | `openid profile email offline_access` — `offline_access` is what makes the refresh token available. |
| Token | The access token is sent as `Authorization: Bearer <token>`. |
| Refresh | The refresh token is exchanged at the provider's token endpoint; the platform never sees it. |
| Tenant | The tenant comes from the token (`tenant_id` claim). A request that names another tenant is answered with the tenant of the token. |

The platform validates the token with the authority of the deployment
(`Authentication:Authority`, `Authentication:Audience`). Locally, where there is no
identity provider, the API accepts a symmetric key (`Authentication:SigningKey`) and the
portal uses a development token (`Authentication:DevelopmentToken`).

## The endpoints

| Purpose | Method and path | Payload |
|---|---|---|
| Executive queue | `GET /api/v1/mobile/approvals` | `MobileApprovalDto[]` — id, instance id, step, created, expiry, expired flag, status |
| One-tap decision | `POST /api/v1/mobile/approvals/{id}/decision` | `MobileDecisionRequest` → `MobileDecisionResponse` |
| Status snapshot | `GET /api/v1/mobile/instances/{id}/snapshot` | `MobileWorkflowSnapshotDto` — status, step, entity, due date, SLA state |

The paths are also in the contracts (`MobileRoutes`), so a client never guesses them.

The service level of a workflow comes from its definition: a definition may carry a
service level, and an instance of it is then due at a known moment. The snapshot
reports the state of that:

| State | Meaning |
|---|---|
| `OnTrack` | The instance is within its service level. |
| `AtRisk` | The instance is due within four hours. |
| `Breached` | The instance passed its service level. |
| `Finished` | The instance is completed, failed or cancelled. |
| `Unknown` | The definition carries no service level. |

## The real-time channel

The app subscribes to the hub of the platform and receives the same event payloads the
Blazor portal receives.

```
GET  /hubs/workflow/negotiate     the handshake, with the bearer token
POST /hubs/workflow               the subscribe call, joins the groups of the caller
```

The groups are derived from the token: the tenant of the caller and the user of the
caller. A client cannot subscribe to another tenant.

| Event | When |
|---|---|
| `WorkflowStatusChangedEvent` | A workflow started, completed or failed. |
| `CheckpointRecordedEvent` | A checkpoint was recorded. |
| `ApprovalRequestedEvent` | A gate is waiting for a decision. |
| `ApprovalResolvedEvent` | A gate was decided. |
| `ExecutiveAlertRaisedEvent` | A high priority alert, e.g. an escalation. |

The method names and the path are in `WorkflowHubContract`, so the service and the
clients cannot drift apart.

## What the mobile app does not get

The administration console stays on the desktop: the ACL editor, the group tree and the
definition publisher are not part of the mobile surface. A phone reads the state of a
workflow and decides on a gate; everything else belongs to the desktop portal.
