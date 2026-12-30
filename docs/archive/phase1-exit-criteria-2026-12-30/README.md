# CMS Phase 1 — Exit Criteria Evidence (2026-12-30)

The exit criterion of the execution plan (`CMS-P1-EP-001` v3.3.6, Final Go
Baseline) is:

> All `P1-T1`–`P1-T9` acceptance criteria green with archived `dotnet test`
> and vulnerability scan outputs.

This folder carries the two archived outputs and the record of what they prove.

## The record

| Fact | Value |
|---|---|
| Repository | `mamed/WorkflowManagerService` |
| Branch | `feature/cms-phase1-platform1` |
| Base (pin) | `5b735c0` — `develop` HEAD at the pin of the plan |
| Head of the evidence | `ba92061` |
| SDK | 10.0.405 (`global.json` pins 10.0.301, `rollForward: latestFeature`) |
| Date | 2026-12-30 |

## The tasks and their commits

| Task | Commit | What it carries |
|---|---|---|
| `P1-T1` | `165efb1` | The images of the CMS Phase 1 baseline (digest-pinned `aspnet:10.0.16` / `sdk:10.0.405`, `USER 1000`) |
| `P1-T2` | *(no commit — verified)* | The legacy AI hard-disable was already on `develop` (`WM-85`): `EnsureNoAiManagerIsNamed` refuses a startup that names an AI Manager in a non-platform profile, and `/api/v1/ai-invocations` is mapped only in the `platform` profile. The negative tests in `DeploymentProfileTests` prove both. The pre-check rule "verify, do not rebuild" applied. |
| `P1-T3` | `69b8655` | The roles of the CMS Phase 1 baseline and the matrix that proves them |
| `P1-T4` | `5869bd1` | The audit appends of the CMS and the round that keeps the partitions in step |
| `P1-T5` | `e730020` | Audience list, tight clock skew and the cross-tenant boundary |
| `P1-T6` | `6d34199` | The caller-class matrix of the CMS deployment and the posture of default-deny (`OBS-1`) |
| `P1-T7` | `0d4e663` | Resource fences and the single active dispatcher lease |
| `P1-T8` | `09c8761` | DGS 7-day idempotency, fenced export jobs, A-20 render hash, signature artifact/verify |
| `P1-T9` | `ba92061` | Telemetry scrub (the 11-field allow-list), W3C `traceparent`, correlation-id shape, logs writer identity |

## The archived outputs

| File | What it is | Result |
|---|---|---|
| `vulnerability-scan-2026-12-30.txt` | `dotnet list WorkflowManager.slnx package --vulnerable --include-transitive` | **0 vulnerabilities** across all 13 projects (the `P1-T1` acceptance criterion) |
| `dotnet-test-2026-12-30.txt` | `dotnet test WorkflowManager.slnx` against the local PostgreSQL (port 5433) | **1383 passed, 0 failed, 0 skipped** — exit code 0 (Contracts 34, Core 269, Application 343, UI.Web 57, ArchTests 22, Infrastructure 238, Service.Api 420) |

The test run needs the local PostgreSQL (`ConnectionStrings__WorkflowManager`
naming port 5433); the integration tests are skipped, not failed, when it is
not reachable — the archived run shows the real counts, so the database was up.

## How to reproduce

```bash
export DOTNET_ROOT="$HOME/.dotnet"; export PATH="$HOME/.dotnet:$PATH"
export ConnectionStrings__WorkflowManager="Host=localhost;Port=5433;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only"

dotnet list WorkflowManager.slnx package --vulnerable --include-transitive
dotnet test WorkflowManager.slnx
```
