# The round trip over two live schemas — 2026-12-30

The transcript of the live probe of the **round trip over two live
schemas** — `workflow_mgr` (the schema of this platform) and `ai_mgr`
(the schema of Platform 2) — the second of the three items that the
handoff package of Phase 3 names as *not proved*, and the one that belongs
to **this** repository.

The probe asked **nothing** of the two services that a deployment does not
ask: the platform of Platform 1 called the AI Manager through its own
shipped client (`src/WorkflowManager.Infrastructure/Integrations/AiManagerClient.cs`),
and the AI Manager answered with its own shipped compatibility surface
(`POST /api/v1/evaluations`). No line of either service was changed for
the probe.

The probe is in the repository: `handoff/roundtrip_probe.py` asks the
platform over HTTP and reads the two schemas afterwards. It imports nothing
of the service and copies no rule of it — the signature of a deployment and
the wiring of the two services are not part of it.

## The deployment under the probe

| | |
|---|---|
| the platform | a **second** instance of the API of this platform, on `127.0.0.1:8092`, from the build of the working tree |
| the container of the operator | `workflow-manager-api` on `127.0.0.1:8090` — **not touched**: it carries no configuration of an AI Manager, and the round trip needs one |
| the AI Manager | `uv run --env-file … ai-manager` on `127.0.0.1:5100` (Platform 2, on its own branch) |
| the database of the platform | the PostgreSQL of the stack, `127.0.0.1:5432`, `workflow_manager` |
| the database of the AI Manager | the PostgreSQL of the stack of Platform 2, `127.0.0.1:5433`, `ai_manager` |
| the vault | the OpenBao of the stack of Platform 2, `127.0.0.1:8299` |
| the model | a **live** `llama-server` on `127.0.0.1:64150`, model id `local-model` |
| the credential of the caller | the AI Manager is let in only with `AI_MANAGER_INBOUND_APIKEY` |
| the identity of the caller | the platform of a local stack has no identity provider: it signs its own tokens with a symmetric key, and the token carries the tenant and the user |

The second instance of the API is on the **host**, and not in the compose
stack, for one reason: the container of the operator carries **no**
configuration of an AI Manager at all — it was created on 2026-12-18, before
the compose file grew the `AiManager__` settings — so the client of the
platform in it answers to the default address `http://localhost:5100`,
which is **inside** the container, where no AI Manager answers. The
container was **not** stopped and **not** reconfigured: the operator's
stack was left as it was, and the probe talked to an instance of its own.

## The control: the same step against the container

The same step, against the container of the operator, is the **control** of
the probe: the platform of the container is asked for an evaluation and
there is no AI Manager to answer.

```console
$ curl -s -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
       -d '{"stepKey":"manager-review","context":{"invoice":"1042"},
            "aiEvaluation":{"prompt":"Say hello in one short sentence.","taskType":"classification"}}' \
       http://127.0.0.1:8090/api/v1/workflow-instances/1318cc4b-5d12-4983-bb5b-c538bce5250f/advance
HTTP 200
{
  "instanceId": "1318cc4b-5d12-4983-bb5b-c538bce5250f",
  "currentStepKey": "manager-review",
  "status": 5,
  "aiEvaluation": {
    "succeeded": false,
    "output": null,
    "modelId": null,
    "failureReason": "The AI Manager could not be reached: Connection refused (localhost:5100)",
    "metadata": {}
  }
}
```

The answer is **HTTP 200** and the failure is in the **body** — and the
instance **failed** (`status: 5`), because a failure of an evaluation is
fatal by default (`fatalOnFailure`). That is the rule of the compatibility
surface of the AI Manager, seen from the side of the platform: a failure
never comes back as a status of the transport.

## The seed of `workflow_mgr`

The seed of this package (`handoff/seed/workflow_mgr.sql`) was applied
against the live schema, and it was applied **twice**:

```console
$ psql "postgresql://workflow_manager:…@127.0.0.1:5432/workflow_manager" \
       -f handoff/seed/workflow_mgr.sql
INSERT 0 1        -- the user of the demo
INSERT 0 1        -- the access control list of the tenant of the demo
INSERT 0 6        -- the six entries of that list
INSERT 0 1        -- the definition of the demo, version 1

$ psql "postgresql://workflow_manager:…@127.0.0.1:5432/workflow_manager" \
       -f handoff/seed/workflow_mgr.sql
INSERT 0 0
INSERT 0 0
INSERT 0 0
INSERT 0 0
```

The second application changed nothing, and the state of the schema is the
state of the first one:

```console
$ psql … -c "select (select count(*) from workflow_mgr.users where \"TenantId\"='phase3-demo') users,
                    (select count(*) from workflow_mgr.acls where \"TenantId\"='phase3-demo') acls,
                    (select count(*) from workflow_mgr.aces a join workflow_mgr.acls l on l.\"Id\"=a.\"AclId\"
                        where l.\"TenantId\"='phase3-demo') aces,
                    (select count(*) from workflow_mgr.workflow_definitions where \"TenantId\"='phase3-demo') defs;"
 users | acls | aces | defs
-------+------+------+------
     1 |    1 |    6 |    1
```

The **first** application was proved on its own, inside a transaction that
was rolled back: the four rows of the demo were removed, the seed was
applied again, and the state came back the same — `INSERT 0 1`, `INSERT 0 1`,
`INSERT 0 6`, `INSERT 0 1`. So the seed writes exactly the rows it names,
and the second application writes none.

The seed grants **nothing** and touches the schema `workflow_mgr` only.
The list of the tenant is written **only when the tenant has no list of
its own** — the platform holds one list per scope, and the entries of the
seed are written only into the list of the seed.

## The round trip

The probe read the seeded definition back through the API of the platform
— the definition that the seed wrote, and not one the API created:

```console
$ curl -s -H "Authorization: Bearer $TOKEN" \
       http://127.0.0.1:8092/api/v1/workflow-definitions
HTTP 200
{
  "items": [
    {
      "id": "a1c0de00-0000-4000-8000-000000000010",
      "key": "phase3-demo",
      "version": 1,
      "name": "Phase 3 demo",
      "description": "The definition of the round trip of Phase 3: a workflow of the engine that asks the AI Manager for an evaluation.",
      "is_active": true,
      "tenant_id": "phase3-demo",
      "created_at_utc": "2026-12-30T12:00:00+00:00",
      "status": "active",
      "content_sha256": "",
      "author": ""
    }
  ],
  "page_number": 1,
  "page_size": 50,
  "total_count": 1,
  "has_more": false
}
```

The instance of it, and the step that asks the AI Manager for an
evaluation:

```console
$ curl -s -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
       -d '{"definitionId":"a1c0de00-0000-4000-8000-000000000010","correlationId":"phase3-demo-roundtrip"}' \
       http://127.0.0.1:8092/api/v1/workflow-instances
HTTP 201
{"instanceId":"088d3951-d6d7-45f0-a063-e20a409d9e20","status":1,
 "correlationId":"phase3-demo-roundtrip"}

$ curl -s -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
       -d '{"stepKey":"manager-review","context":{"invoice":"1042"},
            "aiEvaluation":{"prompt":"Say hello in one short sentence and name the colour of the sky.",
                            "taskType":"classification","context":{"invoice":"1042"}}}' \
       http://127.0.0.1:8092/api/v1/workflow-instances/088d3951-d6d7-45f0-a063-e20a409d9e20/advance
HTTP 200
{
  "instanceId": "088d3951-d6d7-45f0-a063-e20a409d9e20",
  "currentStepKey": "manager-review",
  "status": 4,
  "aiEvaluation": {
    "succeeded": true,
    "output": "Hello, the color of the sky is blue.",
    "modelId": "local-model",
    "failureReason": null,
    "metadata": {
      "runtime": "local_loopback",
      "correlation_id": "phase3-demo-roundtrip",
      "complexity": "0.0163",
      "tier": "local_loopback",
      "reservation_id": "ff5f1316-9fe3-43a6-b507-6a7c4bcea8ed",
      "cost_micro_usd": "0.000388",
      "tokens": "209"
    }
  },
  "additionalAuditRecords": []
}
```

The instance is **completed** (`status: 4`), and the answer of the model
came back inside the body of the step: the compatibility surface of the AI
Manager answers with HTTP 200 and the answer in the body, and the client
of the platform reads it there.

The records the platform wrote of the call:

```console
$ curl -s -H "Authorization: Bearer $TOKEN" http://127.0.0.1:8092/api/v1/ai-invocations
HTTP 200
{
  "items": [
    {
      "invocationId": "89ba76ca-9a21-44fc-b868-a9ed95cdf7cd",
      "instanceId": "088d3951-d6d7-45f0-a063-e20a409d9e20",
      "stepKey": "manager-review",
      "taskType": "classification",
      "promptLength": 63,
      "modelId": "local-model",
      "succeeded": true,
      "failureReason": null,
      "occurredAtUtc": "2026-12-30T10:05:59.3177055+00:00",
      "correlationId": "phase3-demo-roundtrip"
    }
  ],
  "pageNumber": 1,
  "pageSize": 50,
  "totalCount": 2,
  "hasMore": false
}
```

The record carries the **length** of the prompt and not the prompt: the
prompt is the data of the caller.

## The two schemas, after the round trip

The **first** schema — the outbox of the platform, which carries the
record of the invocation and the events of the instance:

```console
$ psql … -c "select \"MessageType\",\"CorrelationId\",\"TenantId\",\"OccurredAtUtc\"
             from workflow_mgr.outbox_messages
             where \"CorrelationId\"='phase3-demo-roundtrip'
             order by \"OccurredAtUtc\" desc limit 3;"
         MessageType         |     CorrelationId     |  TenantId   |         OccurredAtUtc
-----------------------------+-----------------------+-------------+-------------------------------
 WorkflowCompletedEvent      | phase3-demo-roundtrip | phase3-demo | 2026-12-30 10:05:59.341305+00
 AiManagerInvocationRecorded | phase3-demo-roundtrip | phase3-demo | 2026-12-30 10:05:59.317705+00
 WorkflowStartedEvent        | phase3-demo-roundtrip | phase3-demo | 2026-12-30 10:05:54.030947+00
(3 rows)

$ psql … -c "select \"Payload\" from workflow_mgr.outbox_messages
             where \"MessageType\"='AiManagerInvocationRecorded'
               and \"CorrelationId\"='phase3-demo-roundtrip'
             order by \"OccurredAtUtc\" desc limit 1;"
{"id": "89ba76ca-9a21-44fc-b868-a9ed95cdf7cd", "modelId": "local-model", "stepKey": "manager-review", "taskType": "classification", "tenantId": "phase3-demo", "succeeded": true, "instanceId": "088d3951-d6d7-45f0-a063-e20a409d9e20", "promptLength": 63, "correlationId": "phase3-demo-roundtrip", "failureReason": null, "occurredAtUtc": "2026-12-30T10:05:59.3177055+00:00"}
(1 row)
```

The **second** schema — the money of the call, and the trail of it:

```console
$ psql … -c "select reservation_id, tenant_id, status, amount_micro_usd, tokens,
                    correlation_id, pricing_version_id
             from ai_mgr.budget_reservations
             where correlation_id='phase3-demo-roundtrip' order by created_at;"
            reservation_id            | tenant_id | status  | amount_micro_usd | tokens |    correlation_id     | pricing_version_id
--------------------------------------+-----------+---------+------------------+--------+-----------------------+--------------------
 97f55931-6c54-443d-80a2-6a205de1bc04 | default   | settled |         0.000046 |     38 | phase3-demo-roundtrip |                744
 ff5f1316-9fe3-43a6-b507-6a7c4bcea8ed | default   | settled |         0.000388 |    209 | phase3-demo-roundtrip |                744
 b6196bb3-93b1-4c86-9b15-4e9e795c3f3a | default   | settled |         0.000606 |    318 | phase3-demo-roundtrip |                744
(3 rows)

$ psql … -c "select tenant_id, used_micro_usd from ai_mgr.budget_tenant_usage where tenant_id='default';"
 tenant_id |    used_micro_usd
-----------+---------------------
 default   | 53000000.911559
(1 row)

$ psql … -c "select occurred_at, action, details from ai_mgr.audit_log
             where details::text like '%phase3-demo-roundtrip%'
             order by occurred_at desc limit 3;"
          occurred_at          |       action        |                                                                          details
-------------------------------+---------------------+------------------------------------------------------------------------------------------------------------------------------------------------------------
 2026-12-30 10:07:56.455446+00 | evaluation.executed | {"tier": "local_loopback", "model_id": "local-model", "correlation_id": "phase3-demo-roundtrip", "reservation_id": "b6196bb3-93b1-4c86-9b15-4e9e795c3f3a"}
 2026-12-30 10:05:59.315678+00 | evaluation.executed | {"tier": "local_loopback", "model_id": "local-model", "correlation_id": "phase3-demo-roundtrip", "reservation_id": "ff5f1316-9fe3-43a6-b507-6a7c4bcea8ed"}
 2026-12-30 10:05:48.762221+00 | evaluation.executed | {"tier": "local_loopback", "model_id": "local-model", "correlation_id": "phase3-demo-roundtrip", "reservation_id": "97f55931-6c54-443d-80a2-6a205de1bc04"}
(3 rows)
```

Three reservations are there, because the probe was run **three times** (the
run of this transcript is the second one, with `0.000388`; the run of the
probe that is in the repository is the third): the probe is repeatable, and
each run books its own money.

## The round trip after the hardening of the seed

The seed was **hardened** after those runs: the list of the tenant is now
written **only when the tenant has no list of its own**, and the entries are
written only into the list of the seed. The hardened seed was applied
against the live schema — it changed nothing (`INSERT 0 0` on all four
statements) — and the round trip was run **again** over the seeded rows, to
prove that the hardened seed still answers a platform:

```console
$ psql … -c "select reservation_id, tenant_id, status, amount_micro_usd, tokens,
                    correlation_id, pricing_version_id
             from ai_mgr.budget_reservations
             where correlation_id='phase3-demo-roundtrip-final' order by created_at;"
            reservation_id            | tenant_id | status  | amount_micro_usd | tokens |       correlation_id        | pricing_version_id
--------------------------------------+-----------+---------+------------------+--------+-----------------------------+--------------------
 735241f5-9a58-458a-9ba9-2821f39bb15c | default   | settled |         0.000390 |    210 | phase3-demo-roundtrip-final |                744
 38a1aaf4-64d4-4e30-a04c-c175bdc61a51 | default   | settled |         0.000472 |    251 | phase3-demo-roundtrip-final |                744
(2 rows)

$ psql … -c "select tenant_id, used_micro_usd from ai_mgr.budget_tenant_usage where tenant_id='default';"
 tenant_id |    used_micro_usd
-----------+---------------------
 default   | 53000000.912421
(1 row)
```

The answer of the platform was the same as before — HTTP 201 for the
instance, HTTP 200 for the advance, `succeeded: true`,
`modelId: local-model`, and the money of the call **held and settled** in
`ai_mgr` with its own reservation and its own price version (`744`). The
probe of the repository was run **twice** against the hardened seed, and
both runs booked their own money: the probe is repeatable, and a repeatable
probe is a probe that may be trusted.

## What the round trip does **not** say

- **The money was booked on the tenant of the deployment of the AI
  Manager** (`default`), not on the tenant of the platform (`phase3-demo`).
  The shipped client of the platform names **no** tenant, and the
  compatibility surface answers for the tenant of the deployment
  (ADR-010 of Platform 2). The cap of the tenant `phase3-demo` that the
  seed of Platform 2 writes belongs to the **native** surface, where the
  caller names the tenant.
- **The probe ran on the host**, against the databases of the two stacks,
  and not in the pipeline of the continuous integration: a CI runner has
  no model of its own and no vault of its own.
- **The container of the operator was not touched**: it carries no
  configuration of an AI Manager, and the round trip needs one. The wiring
  of the stack of the operator is a deployment decision and not a part of
  this probe — the control above says what the container answers, and it
  answers it in the body.
- **The seed is not a fixture of the suite**: it writes the schema of the
  platform, and the suite of this repository builds its own rows.
