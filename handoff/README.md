# The handoff package of Phase 3 — the half of Platform 1

This directory is the **handoff of Platform 1** (the `WorkflowManager`) to
the integration phase. It holds the artifact of the package that belongs to
this repository, and the probe that proves the round trip:

| Artifact | What it is |
|---|---|
| `seed/workflow_mgr.sql` | the seed of the schema of this platform |
| `roundtrip_probe.py` | the repeatable probe of the round trip over the two live schemas |

The other two artifacts of the package belong to **Platform 2** (the AI
Manager) and are in **its** repository: the OpenAPI document and the JSON
Schema of the bodies (`contracts/`), the mock signing client of the native
surface (`signing_client.py`) and the seed of the schema of the service
(`seed/ai_mgr.sql`).

## The boundary of the package

- **The seed of `ai_mgr` is not here.** It belongs to Platform 2 — the
  repository of the `AI Manager` — and the schema of that service is not
  ours to seed. The seed of this package writes the schema `workflow_mgr`
  and nothing else.
- **There is no cross-schema grant.** The rights of the roles are the work
  of the initialisation of the database
  (`docker/postgres/init/02-create-runtime-roles.sql`), and the seed grants
  nothing at all. There is no grant of one schema to the other: the
  platform reads and writes the rows of `workflow_mgr`, and the AI Manager
  reads and writes the rows of `ai_mgr`.
- **The seed does not create the tables of the engine.** The tables of Elsa
  live in the schema `Elsa` and the tables of the scheduler in the schema
  `hangfire`, and they are the work of the migrations of the platform.

## The seed of the platform

```console
$ psql "postgresql://workflow_manager:…@127.0.0.1:5432/workflow_manager" \
       -f handoff/seed/workflow_mgr.sql
```

It is **idempotent**: every statement says what to do when the row is
there already, so the file may be applied again and again and the state of
the database stays the same. A seed that has to be applied exactly once is
a seed that breaks a deployment that runs it twice.

What it writes:

- **the user of the demo** — `phase3-demo-user`, in the tenant
  `phase3-demo`. The identity of the platform is keyed by the tenant and
  the user, so two tenants may call their user the same and they are two
  different users.
- **the access control list of the tenant of the demo** — one list, on the
  scope `Tenant`, with the inheritance `Explicit`, and **six** entries:
  `Workflow.Definition.Read`, `Workflow.Definition.Write`,
  `Workflow.Instance.Start`, `Workflow.Instance.Read`,
  `Workflow.Instance.Advance` and `Workflow.Audit.Read`, one entry each,
  every one of them an `Allow` for the user of the demo. The list is
  written **only when the tenant has no list of its own** — the platform
  holds one list per scope — and the entries are written only into the
  list of the seed.
- **the definition of the demo**, version 1, with the key `phase3-demo`: a
  flowchart of the engine (Elsa 3.5) with one activity that writes a line.
  The shape of the payload is the one of
  [`docs/workflow-definition-payload.md`](../docs/workflow-definition-payload.md).

The **ids** are written down and not generated: a seed that generates a new
id on every application writes a new list every time it runs, and the list
of the tenant grows with the runs of the seed.

The **key** of the definition is unique per tenant — the table carries a
unique index on the key, the tenant and the version — so the seed may be
applied again without a second definition of the demo.

## The probe of the round trip

`roundtrip_probe.py` asks the platform of Platform 1 to start an instance of
the **seeded** definition and to advance it with an evaluation, and it reads
the two schemas afterwards. It uses **nothing** of the services but their own
surfaces: the platform is called over HTTP with the token of a local stack,
and the AI Manager is called by the platform itself, through the client the
platform ships. The probe imports nothing of the service and copies no rule
of it.

```console
$ WORKFLOW_MANAGER_URL=http://127.0.0.1:8092 \
  WORKFLOW_MANAGER_SIGNING_KEY=local-dev-signing-key-long-enough-for-hmac-sha256 \
  python3 handoff/roundtrip_probe.py
```

The address is the one of the platform to ask; the default is a second
instance of the API on the host, and the container of the operator is **not
touched** — it carries no configuration of an AI Manager, and the round trip
needs one. The transcript of the run of 2026-12-30 keeps the **control**:
the same step against that container answers HTTP 200 with `succeeded: false`
and the reason of the failure in the body.

## The rules that the callers have to know

- **The permissions of the platform are a closed catalogue.** The six
  permissions of the seed are the ones the round trip of Phase 3 needs;
  the catalogue itself lives in the domain
  (`src/WorkflowManager.Core/Security/PermissionKey.cs`) and in the
  contract (`Client.Contracts`), and the two are pinned to each other by an
  architecture test.
- **A deny beats an allow, always** — whatever the scope of the entry and
  whatever its precedence. The seed grants and denies nothing, so the list
  of the demo and the list of any other tenant cannot contradict each
  other.
- **The payload of a definition is a workflow of the engine.** The
  platform hands it to Elsa when an instance of the definition is started,
  so a definition that is seeded — and not published through the API — is a
  definition the engine reads all the same. A payload the engine cannot
  read is refused at the start of the instance with a `409`
  (`UnreadableDefinitionPayload`).
- **A key that is published twice is a conflict**: the platform refuses a
  key that the tenant has already published with a `409`.

## What is proved, and what is not

Proved here, live, on **2026-12-30**:

- the **seed is idempotent**: it was applied twice against the live schema,
  and the second application changed nothing;
- the **round trip over two live schemas** — `workflow_mgr` and `ai_mgr` —
  works with the **seeded** rows: the platform of Platform 1 asked the AI
  Manager for an evaluation through its own shipped client, against a live
  model, and the money of the call was booked and settled in the schema of
  the AI Manager. The transcript is
  [`docs/evidence/2026-12-30-the-round-trip-over-two-live-schemas.md`](../docs/evidence/2026-12-30-the-round-trip-over-two-live-schemas.md)
  and the report of the round is
  [`docs/audit/2026-12-30-the-round-trip-over-two-live-schemas.md`](../docs/audit/2026-12-30-the-round-trip-over-two-live-schemas.md).

Not proved here:

- the money of the round trip was booked on the tenant of the **deployment**
  of the AI Manager and not on the tenant of the platform: the shipped
  client of the platform names no tenant, and the compatibility surface
  answers for the tenant of the deployment. The two seeds are therefore
  not symmetric, and the report of the round says so.
