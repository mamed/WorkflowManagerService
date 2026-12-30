# The round trip over two live schemas — the report of the round

**Date:** 2026-12-30
**Issue:** WM-120 — *The seed of `workflow_mgr` for the tests of Phase 3*
**Branch:** `feature/WM-120`
**Evidence:** [`docs/evidence/2026-12-30-the-round-trip-over-two-live-schemas.md`](../evidence/2026-12-30-the-round-trip-over-two-live-schemas.md)

## The item

The handoff package of Phase 3 (the package of Platform 2, the AI Manager)
named **three** items as *not proved*:

| Item | Whose |
|---|---|
| the run of a graph of the demo against a live model | Platform 2 |
| the round trip over two live schemas, `workflow_mgr` and `ai_mgr` | both |
| the seed of `workflow_mgr` | **Platform 1** — this repository |

The first was closed on 2026-12-30 by the probe of the graph of the demo
(`docs/evidence/2026-12-30-the-graph-of-the-demo-probe.md` of Platform 2).
The two that are left are the ones of this round.

## What was done

1. The seed of `workflow_mgr` was written
   (`handoff/seed/workflow_mgr.sql`) and applied against the **live**
   schema of the stack — twice, and the second application changed nothing.
   The seed was **hardened** afterwards — the list of the tenant is written
   **only when the tenant holds no list of its own**, and the entries are
   written only into the list of the seed — and the hardened seed was
   applied against the live schema again: it changed nothing there either.
2. The round trip was run over the **seeded** rows: the tenant
   `phase3-demo`, the user `phase3-demo-user` and the definition
   `phase3-demo` version 1 — with the platform of Platform 1 calling the AI
   Manager through its own **shipped** client, and the AI Manager answering
   with its own **shipped** compatibility surface, against a **live** model.
   The probe is in the repository (`handoff/roundtrip_probe.py`) and it is
   repeatable: it was run three times, and each run booked its own money.
   It was run **twice more** against the hardened seed, with the same
   answer — HTTP 201 for the instance, HTTP 200 for the advance,
   `succeeded: true`, `modelId: local-model` — and each of those runs
   booked its own money as well.
3. The two schemas were read back after the run: the outbox of the platform
   and the money of the AI Manager.

No line of `src/` of either repository was changed: the round changed the
**seed** and the **documents**.

## What it proves

- The **client of the platform** and the **compatibility surface of the AI
  Manager** agree: the client reads the answer of the model out of the body
  of a `200`, and the body carries `succeeded`, `output`, `modelId` and the
  `metadata` of the run. A failure comes back in the body and never as a
  status.
- The **money of a call** travels: the run holds a reservation before the
  call, settles it after it, and the settled amount is the one the answer
  of the platform carries (`cost_micro_usd`). The trail of the AI Manager
  and the trail of the platform carry the **same** correlation id.
- The **two schemas** are two halves of one exchange: `workflow_mgr` holds
  the record of the invocation (`AiManagerInvocationRecorded`, with the
  length of the prompt and not the prompt), and `ai_mgr` holds the money
  and the run.
- The **failure** travels the same way: the control of the transcript — the
  same step against a platform that cannot reach an AI Manager — answers
  **HTTP 200** with `succeeded: false` and the reason in the body, and the
  instance fails. A failure of an evaluation never comes back as a status
  of the transport.
- The **seed** is enough to make the round trip: the tenant, the user, the
  six permissions and the definition are all that a test of Phase 3 needs
  from the platform of Platform 1, and the seed writes **no** right and
  **no** row of any other schema.
- The **seed** is **idempotent** and **safe against a tenant that has a
  list of its own**: a second application changed nothing, the hardened
  seed changed nothing against the live schema either, and the round trip
  answered the same over the seeded rows — so a deployment that applies
  the seed over a schema that is in use keeps the list of its tenant and
  still gets a platform that answers.

## What it does **not** prove

- The **tenant of the money** is the tenant of the deployment of the AI
  Manager (`default`), because the shipped client of the platform names no
  tenant. The cap of the tenant `phase3-demo` that the seed of Platform 2
  writes belongs to the native surface, where the caller names the tenant.
  The two seeds are therefore **not** symmetric: the seed of `workflow_mgr`
  grants the rights of the *caller*, and the seed of `ai_mgr` writes the
  money of a tenant that only the native surface reaches.
- The probe ran on the **host** and not in the pipeline of the continuous
  integration: a CI runner has no model and no vault of its own.
- The **container of the operator** was not touched: it carries no
  configuration of an AI Manager — it was created before the compose file
  grew the `AiManager__` settings — so the client of the platform in it
  answers to the default address `http://localhost:5100`, which is inside
  the container, where no AI Manager answers. The probe used a second
  instance of the API on the host, and the stack of the operator was left
  as it was. The transcript keeps the **control**: the same step against
  the container answers HTTP 200 with `succeeded: false` and the reason of
  the failure in the body.
- The **seed is not a fixture of the suite**: it writes the schema of the
  platform, and the suites of this repository build their own rows.

## The verdict

The seed of `workflow_mgr` is **delivered** by this repository, and the
round trip over the two live schemas is **proved**. The three items that
the handoff package of Phase 3 named as *not proved* are closed — the first
by Platform 2, the second by this round, and the third by the seed that
this round delivers.
