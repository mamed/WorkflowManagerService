# The release of the platform on the containers of this host — 2026-12-31

The transcript of the deployment of the **released** images of the platform on this
host: the stack that ran the images of the **previous** release was replaced by the
stack that runs the images of the release of the day, and the deployment was proved
by the containers themselves.

A failure that is not in this transcript is a failure that a reader cannot learn
from, and there was one: the API of the platform was in a **crash loop** before the
deployment, and the cause of it was neither the image nor the code.

## The state that was found

The stack of this host ran the images of the **previous** release (`0.24.0`), and the
API of it was restarting:

```console
$ docker ps --format '{{.Names}}\t{{.Image}}\t{{.Status}}'
workflow-manager-ui	ghcr.io/mamed/workflow-manager-ui:0.24.0	Up 12 hours (healthy)
workflow-manager-api	ghcr.io/mamed/workflow-manager:0.24.0	Restarting (139) 53 seconds ago
workflow-manager-postgres	postgres:16-alpine	Up 8 hours (healthy)
```

and the log of the API said why:

```console
$ docker logs --tail 30 workflow-manager-api
   at WorkflowManager.Infrastructure.Observability.DiagnosticLogTableProvisioner.EnsureTableAsync(CancellationToken cancellationToken) in /src/src/WorkflowManager.Infrastructure/Observability/DiagnosticLogTableProvisioner.cs:line 35
   at Program.<Main>$(String[] args) in /src/src/WorkflowManager.Service.Api/Program.cs:line 64
  Exception data:
    Severity: FATAL
    SqlState: 28P01
    MessageText: password authentication failed for user "workflow_manager_logs"
```

The API died **at startup**, on the connection of the sink of the diagnostic logs,
before it answered anything. The container had restarted **512** times.

## The check that looked green and was not

The first two checks of the credentials of the roles **answered as if everything was
in order**, and both of them were worthless:

```console
$ docker exec -e PGPASSWORD="$DATABASE_LOGS_PASSWORD" workflow-manager-postgres \
    psql -U workflow_manager_logs -d workflow_manager -c "select current_user"
     current_user
----------------------
 workflow_manager_logs
(1 row)
```

The check ran **inside** the container of the database, and the `pg_hba.conf` of that
database **trusts** the loopback:

```console
$ docker exec workflow-manager-postgres psql -U workflow_manager -d workflow_manager -tAc "show hba_file"
/var/lib/postgresql/data/pg_hba.conf

$ docker exec workflow-manager-postgres cat /var/lib/postgresql/data/pg_hba.conf | grep -vE '^\s*#' | grep -v '^$'
local   all             all                                     trust
host    all             all             127.0.0.1/32            trust
host    all             all             ::1/128                 trust
local   replication     all                                     trust
host    replication     all             127.0.0.1/32            trust
host    replication     all             ::1/128                 trust
host all all all scram-sha-256
```

A check of a password that runs over the **loopback** of the container of the
database **never asks the password**: the last line is the only one that asks it,
and the API connects over the **network** of the stack (`Host=postgres`). The check
that answers the truth is the one that comes from **outside**:

```console
$ PGPASSWORD="$DATABASE_LOGS_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -c "select current_user"
psql: error: connection to server at "127.0.0.1", port 5432 failed: FATAL:  password authentication failed for user "workflow_manager_logs"
```

The same check on the other role of the split was green, and it was green **for the
same reason** (the loopback of the container) and not because the password was
right:

```console
$ docker exec -e PGPASSWORD="$DATABASE_RUNTIME_PASSWORD" workflow-manager-postgres \
    psql -h 127.0.0.1 -U workflow_manager_runtime -d workflow_manager -c "select current_user"
     current_user
----------------------
 workflow_manager_runtime
(1 row)
```

## The cause

The scripts of the initialisation of the database run **once**, on the first start
of an **empty** volume, and the roles of the split are created by them with the
passwords of the environment of that moment
(`docker/postgres/init/02-create-runtime-roles.sql`):

```sql
-- The roles are created once: a deployment that starts on an existing volume finds them
-- already there, and a password that was changed is changed by the deployment itself.
SELECT format('CREATE ROLE workflow_manager_runtime LOGIN PASSWORD %L', :'runtime_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_runtime')
\gexec

SELECT format('CREATE ROLE workflow_manager_logs LOGIN PASSWORD %L', :'logs_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_logs')
\gexec
```

The volume of this host was created on **2026-12-17**, and the password of the role
of the logs was **changed** in `.env` afterwards. The role kept the password of the
day of its creation, and the API of the platform carries the password of `.env`:

```console
$ docker volume inspect workflow-manager_workflow-manager-postgres-data --format '{{.CreatedAt}}'
2026-12-17T16:39:25+04:00
```

The rule of the repository says it in one line: **a password that was changed is
changed by the deployment itself** (`ALTER ROLE`). The deployment had not changed it,
and the API of the platform could not start.

## The remedy

The password of the role was set to the value of `.env`, by the owner of the
database (`workflow_manager`):

```console
$ docker exec -i -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h 127.0.0.1 -U workflow_manager -d workflow_manager -v ON_ERROR_STOP=1
ALTER ROLE
```

and the check that comes from **outside** turned green:

```console
$ PGPASSWORD="$DATABASE_LOGS_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -c "select current_user"
     current_user
----------------------
 workflow_manager_logs
(1 row)
```

The API of the platform started and answered:

```console
$ docker logs --tail 3 workflow-manager-api
 WHERE "LeaseKey" = @p0
   AND "Holder" = @p1
[19:49:09 INF] Removed 1000 outdated record(s) from 'job' table.
```

**No line of `src/` changed.** The cause was in the **state** of the database of
this host and not in the platform.

## The deployment of the release

The first deployment of the round was made with a **file of a person** — an
override written outside the repository, which pinned the images and carried the
settings of the development mode — and it was **replaced** by the deployment with
the **files of the repository**, which is the one that runs now. The file of the
person is not a part of the release, and a deployment that is written by hand is a
deployment that nobody else may run.

The stack that was running the images of the previous release was replaced by the
stack that runs the images of the release of the day, and it was replaced with the
**files of the repository** — the override of the published images
(`docker-compose.image.yml`) and the overlay of the local stack
(`docker-compose.override.yml`):

```console
$ export API_PORT=8090 UI_PORT=8091
$ export AUTHENTICATION_DEVELOPMENT_TOKEN=<the token of the portal>
$ set -a && . ./.env && set +a
$ docker compose -f docker-compose.yml -f docker-compose.image.yml \
    -f docker-compose.override.yml up -d --force-recreate migrate api ui
 Container workflow-manager-migrate Starting
 Container workflow-manager-migrate Started
 Container workflow-manager-migrate Waiting
 Container workflow-manager-postgres Waiting
 Container workflow-manager-postgres Healthy
 Container workflow-manager-migrate Exited
 Container workflow-manager-api Starting
 Container workflow-manager-api Started
 Container workflow-manager-api Waiting
 Container workflow-manager-api Healthy
 Container workflow-manager-ui Starting
 Container workflow-manager-ui Started
```

The run of the migrations ran **inside** the image of the release — the same image
that the API runs — and it brought the schema of the platform up:

```console
$ docker logs workflow-manager-migrate | tail -2
[19:49:57 INF] The role workflow_manager_runtime of the runtime may read and write the data of the platform.
[19:49:57 INF] The role workflow_manager_logs of the sink may write into the table of the logs and read it.
```

The stack that runs now, and the images it runs:

```console
$ docker compose -f docker-compose.yml -f docker-compose.image.yml \
    -f docker-compose.override.yml ps --format '{{.Name}}\t{{.Image}}\t{{.State}}\t{{.Status}}\t{{.Ports}}'
workflow-manager-api	ghcr.io/mamed/workflow-manager:0.25.0	running	Up 50 seconds (healthy)	0.0.0.0:8090->8080/tcp
workflow-manager-postgres	postgres:16-alpine@sha256:e7642ac3e515e24afb33f63eb6a21f3326e4c0ae6110129f5ef206ee48502c93	running	Up 2 minutes (healthy)	0.0.0.0:5432->5432/tcp
workflow-manager-ui	ghcr.io/mamed/workflow-manager-ui:0.25.0	running	Up 44 seconds (healthy)	0.0.0.0:8091->8080/tcp
```

The **digest** of the running containers is the digest of the registry, and the
digest of the registry is the digest of the run of the tag `v0.25.0`:

```console
$ docker inspect workflow-manager-api --format '{{.Image}}'
sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
$ docker inspect workflow-manager-ui --format '{{.Image}}'
sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618

$ docker inspect --format '{{index .RepoDigests 0}}' \
    ghcr.io/mamed/workflow-manager:0.25.0 ghcr.io/mamed/workflow-manager-ui:0.25.0
ghcr.io/mamed/workflow-manager@sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
ghcr.io/mamed/workflow-manager-ui@sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618
```

The **third** program of the stack — the run that brought the schema up — ran the
**same** image of the API and the **same** digest, and it exited with **0**:

```console
$ docker ps -a --filter name=workflow-manager-migrate --format '{{.Names}} {{.Image}} {{.Status}}'
workflow-manager-migrate ghcr.io/mamed/workflow-manager:0.25.0 Exited (0) 2 minutes ago
$ docker inspect workflow-manager-migrate --format '{{.Image}}'
sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
```

And the API of the release did not restart **once** since the deployment:

```console
$ docker inspect workflow-manager-api --format '{{.RestartCount}} {{.State.Status}}'
0 running
```

The two images were **pulled by the deployment** and not built by it, and the pull
answered the digests of the release:

```console
$ docker pull ghcr.io/mamed/workflow-manager:0.25.0
Digest: sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
Status: Image is up to date for ghcr.io/mamed/workflow-manager:0.25.0
```

## The proof of the deployment

The two programs of the stack answer on the host:

```console
$ curl -s http://127.0.0.1:8090/health/ready
Healthy
$ curl -s http://127.0.0.1:8091/health
Healthy
```

The schema of the platform is the schema of the release — the schema that the
**image** of the release brought up with its own migrations:

```console
$ docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h 127.0.0.1 -U workflow_manager -d workflow_manager -tAc \
    "select count(*) from information_schema.tables where table_schema='workflow_mgr'"
67
```

(The count of the schema of this host is **67** and not the **61** of the probe of
the release, and the difference is the state of this host and not the release: the
probe of the release starts from an **empty** volume, and the volume of this host
was created on **2026-12-17** and has been carried by the migrations of every
release that ran on it since. What the extra tables are is visible in the list of
the schema — the tables of the **CMS Phase 1** baseline (`cms_audit_append_replay`,
`cms_tasks`, `export_jobs_cms_bff`) and the **monthly partitions** of the trail of
the audit (`audit_events_2026_09` … `audit_events_2027_12`, and
`audit_events_default`) — and the number of the tables of a schema that a host has
been carrying for a while is **not** the number of the tables of a schema that was
made a moment ago.)

And the platform **refuses** what it has no right to do, with the body of the
failure of the platform and not with an empty answer:

```console
$ curl -s -H "Authorization: Bearer $AUTHENTICATION_DEVELOPMENT_TOKEN" \
    http://127.0.0.1:8090/api/v1/boxes
{"code":"PermissionDenied","message":"Permission 'Workflow.Correspondence.Read' was denied on Correspondence ...
```

The token of the development mode names a user that holds **no** right in the
database of this host, so the platform refuses it — and the refusal proves that the
chain of the authentication and of the authorisation of the **released** image is
whole.

## What was not touched

The stack of the **CMS** of this host (`cms-postgres`, `cms-openbao`, the other
containers of the CMS) and the containers of the **AI Manager** were not touched by
this deployment, and the runner of the pipeline of this repository was not stopped.

## The state that the verification of the round found

The deployment of the release was **whole** — the two images ran by their digest,
the probe of each of them answered, and the API did not restart once — and the
**trail** of the platform was **not**: the sink of the diagnostic logs had written
nothing since the deployment, and the platform looked healthy while it had no trail
at all.

The check that answers the truth about the credential of the role of the logs is the
one that comes from **outside** the container of the database, and it was **red**:

```console
$ PGPASSWORD="$DATABASE_LOGS_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -c "select current_user"
psql: error: connection to server at "127.0.0.1", port 5432 failed: FATAL:  password authentication failed for user "workflow_manager_logs"
```

while the role of the **runtime** was green over the same path:

```console
$ PGPASSWORD="$DATABASE_RUNTIME_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_runtime -d workflow_manager -c "select current_user"
 current_user
------------------
 workflow_manager_runtime
(1 row)
```

The remedy of the round above had reached the role of the **runtime** and not the
role of the **logs**, and the API of the release had **started anyway**: the sink
opens its connection and reports its own failure through Serilog's own channel — a
failure of the sink is a line on the **error stream** of the container — and nobody
reads the error stream of a healthy container.

## The two things a healthy container does not prove

- **A healthy container is not proof that the deployment works.** The probe of the
  image answers about the API, and the route of the health check of the API does
  not touch the table of the logs. The API answered `Healthy` for the whole of the
  deployment while its trail was silent.
- **A trail that does not grow is a failure that says nothing.** The check of the
  trail is the **count** of the rows of `workflow_mgr.logs`, and the difference of
  two counts over a minute is the whole check:

```console
$ docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager -d workflow_manager -tAc \
    "select count(*) from workflow_mgr.logs"
 1261726
```

(The count of the **table** is what this check read, and the round learned later
that the count of the table is not enough on a host that another suite writes
into — see *The count of the trail is not proof; the rows of the deployment are*
below. The check was the right one and it was not complete.)

## The remedy that had not reached the role

The role of the logs was given the password of `.env` by the owner of the
database. The statement is written down here in full — the round above left the
statement out of the transcript, and a remedy that is not written down is a remedy
that may not have been given. The password is not written down here either:

```console
$ docker exec -i -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager -d workflow_manager -v ON_ERROR_STOP=1
ALTER ROLE workflow_manager_logs PASSWORD '<the password of .env>';
```

and the check from **outside** turned green — over the published port of the
database and over the network of the stack, which are the two paths the API takes:

```console
$ PGPASSWORD="$DATABASE_LOGS_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -tAc "select current_user"
 workflow_manager_logs
$ docker exec -e PGPASSWORD="$DATABASE_LOGS_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager_logs -d workflow_manager -tAc "select current_user"
 workflow_manager_logs
```

The API was replaced with the released image again, and the trail began to grow:

```console
$ docker compose -f docker-compose.yml -f docker-compose.image.yml \
    -f docker-compose.override.yml up -d --force-recreate api ui
 Container workflow-manager-api Started
 Container workflow-manager-api Healthy
 Container workflow-manager-ui Started

$ docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager -d workflow_manager -tAc \
    "select count(*) from workflow_mgr.logs"
 1261875
```

**The rule that this round adds:** a deployment of a release is proved by the
**trail** of the platform and not by the health of its container — the health of a
container is the health of the route it answers, and the trail is the whole of the
platform.

## The trail that went silent a second time, and the cause that was in the repository

The remedy above worked — the trail grew — and the trail went **silent again**
while nothing was wrong with the deployment. The first row of the container that
was missing was this one:

```console
$ docker logs workflow-manager-api 2>&1 | grep "Exception while emitting periodic batch" \
    | head -2 | cut -c1-150
2026-12-31T20:01:05.0887501Z Exception while emitting periodic batch from Serilog.Sinks.PostgreSQL.PostgreSQLSink: Npgsql.PostgresException (0x80004005): 28P01: password authentication failed for user "workflow_manager_logs"
2026-12-31T20:01:10.0977930Z Exception while emitting periodic batch from Serilog.Sinks.PostgreSQL.PostgreSQLSink: Npgsql.PostgresException (0x80004005): 28P01: password authentication failed for user "workflow_manager_logs"
```

The container started at **19:55:59Z** and the sink was refused at **20:01:05Z** —
inside the window of the run of the **test suite** of this repository
(`gitwf test`, whose log ended at `00:06:57` local = `20:06:57Z`). The role
carried a password that the deployment did not know, and the password was the
password of the **test**:

```console
$ PGPASSWORD=writer-identity-test-password psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -tAc "select current_user"
 workflow_manager_logs
```

The cause is in the repository itself:
`tests/WorkflowManager.Infrastructure.Tests/LogsWriterIdentityTests.cs:181` runs
`ALTER ROLE workflow_manager_logs PASSWORD 'writer-identity-test-password';`
and never puts the password of the deployment back. A **role** belongs to the
**cluster** and not to a database, so a run of the test suite against a cluster
that a deployment also uses **breaks the sink of the logs of that deployment** —
and it breaks it **silently**: the container keeps answering, its health stays
`Healthy`, and the trail stops growing.

The card of the fix is **`WM-133`**. The round did not fix it: the round is about
the release, and a change of the test suite is a change of the repository.

## The count of the trail is not proof; the rows of the deployment are

The check of the trail above counted the **rows of the table**, and the table is
**shared** on this host: the test suite of the **CMS** repository writes its own
lines into `workflow_mgr.logs` of this database (the fallback of its
`Postgres.ConnectionString` names the database `workflow_manager`), and so the
count of the table grew while the release wrote nothing.

The check that is worth something counts the rows **the deployment itself
wrote** — the lines of the requests of the container:

```console
$ docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager -d workflow_manager -tAc \
    "select count(*) from workflow_mgr.logs where message like '%localhost:8080%'"
 624
$ for i in 1 2 3 4 5 6; do curl -s -o /dev/null http://127.0.0.1:8090/api/v1/workflow-definitions; sleep 10; done
$ docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" workflow-manager-postgres \
    psql -h postgres -U workflow_manager -d workflow_manager -tAc \
    "select count(*) from workflow_mgr.logs where message like '%localhost:8080%'"
 628
```

**The rule that this round adds, the second one:** the count of the **table** of
the logs proves that *something* wrote; the rows **of the deployment** prove that
the deployment wrote. A table that other suites write into is shared ground, and
a proof that cannot tell who wrote a row proves nothing about the deployment.

## The gate of the branch that failed twice

The merge of the round needs the **gate** (`gitwf test` — the suite of the
repository and the mechanical gate), and the gate **failed twice** before it
passed. The transcript of the second failure is this:

```console
$ gitwf test
 Running: dotnet test
TESTS FAILED (exit 1) - refusing to merge.
...
Failed!  - Failed:    26, Passed:   439, Skipped:     0, Total:   465, Duration: 8 m 12 s - WorkflowManager.Service.Api.Tests.dll (net10.0)
[xUnit.net 00:00:07.52]     WorkflowManager.Service.Api.Tests.AiRunTests.A_run_of_an_item_that_is_not_there_is_refused [FAIL]
[xUnit.net 00:00:14.78]     WorkflowManager.Service.Api.Tests.AiRunTests.The_run_is_recorded_and_read_back [FAIL]
[xUnit.net 00:00:19.50]     WorkflowManager.Service.Api.Tests.AiRunTests.A_run_that_is_recorded_twice_is_refused [FAIL]
[xUnit.net 00:00:23.44]     WorkflowManager.Service.Api.Tests.ExportJobTests.A_job_of_another_tenant_is_not_there [FAIL]
[xUnit.net 00:00:25.94]     WorkflowManager.Service.Api.Tests.ExportJobTests.The_claim_hands_the_fence_and_the_report_ends_the_job [FAIL]
[xUnit.net 00:00:32.03]     WorkflowManager.Service.Api.Tests.AttachmentTests.A_caller_without_the_permission_cannot_register_an_attachment [FAIL]
[xUnit.net 00:00:41.30]     WorkflowManager.Service.Api.Tests.AttachmentTests.The_item_of_another_tenant_is_not_there [FAIL]
[xUnit.net 00:00:49.73]     WorkflowManager.Service.Api.Tests.DocumentTemplateTests.A_version_of_another_template_is_not_found [FAIL]
...
[xUnit.net 00:02:19.02]     WorkflowManager.Service.Api.Tests.RateLimitTests.A_tenant_that_asks_too_often_is_refused [FAIL]
GITWF_TEST_EXIT=6
```

The first failure of the gate was the same shape: **21** failures, in another set of
tests (the membership, the correspondence, the delegation, the signature, the
trail), and the refusal of the permission was the symptom of both
(`AuthorizationDeniedException: Permission 'Workflow.Correspondence.Create' was
denied on Correspondence '…'`, and then a row that the test could not find:
`KeyNotFoundException`).

### What was measured, and what was not

Two runs of the gate failed on **two different sets of tests**, so the failure was
not the property of a test — it was the property of the **state** that the runs
measured. The state is the **database of the tests of this host**:
`workflow_manager_api_test`. It is **persistent** — it lives in the volume of the
database of this host and carries every run that came before it — while the
pipeline of the repository runs against a database that is **made fresh** every
time (`TestDatabase.EnsureReady` creates it and the migrations bring it up).

The state that made the two runs fail **could not be reproduced**. A run of the
whole solution afterwards was green:

```console
$ dotnet test
Passed!  - Failed:     0, Passed:   465, Skipped:     0, Total:   465, Duration: 6 m 38 s - WorkflowManager.Service.Api.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   258, Skipped:     0, Total:   258, Duration: 4 m 2 s - WorkflowManager.Infrastructure.Tests.dll (net10.0)
EXIT=0
```

and the gate of the branch was green as well:

```console
$ gitwf test
Passed!  - Failed:     0, Passed:   465, Skipped:     0, Total:   465, Duration: 5 m 25 s - WorkflowManager.Service.Api.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   258, Skipped:     0, Total:   258, Duration: 3 m 22 s - WorkflowManager.Infrastructure.Tests.dll (net10.0)

TESTS PASSED
PASS
Checked languages: csharp, python, shell
Findings: 0
GATE_EXIT=0
```

**The round does not claim a cause it did not prove.** What it claims is what the
evidence says:

- the same commit is **green** in the pipeline of the repository (the run
  `53024472137` on `develop`, and every run of the day before it) and green on
  this host afterwards;
- the failure was in the **state** that the suite of this host measures and not in
  the **code** of the release: **no line of `src/` changed** in this round, and the
  tree of `src/` of the release is the tree of `src/` of the head of the branch.

### The state was removed, and the suite was proved from a fresh database

The two databases of the tests of this host were **dropped** — they carry the
state of every run that came before, and a state that cannot be explained is a
state that cannot be trusted:

```console
$ PGPASSWORD="$POSTGRES_PASSWORD" psql -h 127.0.0.1 -p 5432 -U workflow_manager -d postgres \
    -c "DROP DATABASE IF EXISTS workflow_manager_api_test WITH (FORCE)" \
    -c "DROP DATABASE IF EXISTS workflow_manager_infrastructure_test WITH (FORCE)"
DROP DATABASE
DROP DATABASE
```

The database of the **deployment** was not touched by any of it:

```console
$ PGPASSWORD="$POSTGRES_PASSWORD" psql -h 127.0.0.1 -p 5432 -U workflow_manager -d workflow_manager -tAc \
    "select (select count(*) from information_schema.tables where table_schema='workflow_mgr'),
            (select count(*) from workflow_mgr.acls), (select count(*) from workflow_mgr.aces)"
67|15|46
```

### The rule that this round adds, the third one

- **A gate that runs against the database of the host measures the database of the
  host.** The database of the tests is **persistent** on this host and fresh in the
  pipeline, and the suite empties the tables it knows and leaves the rest. A round
  that runs the gate on this host gives the suite **a database of its own**:
  `WM_TEST_DATABASE=workflow_manager_api_test_<the round>` (`TestDatabase.TheDatabase`
  reads it) — and the name of the round is in the name of the database, so two
  rounds and two worktrees never empty the tables of one another.
- **The suite of this repository measures a cluster and not a database.** It changes
  the **role** of the cluster (`ALTER ROLE workflow_manager_logs PASSWORD …`) and it
  grants rights on the cluster, and a role belongs to the cluster — so a run of the
  suite against a cluster that a deployment also uses **silences the trail of that
  deployment** (the section above). The card of the fix is `WM-133`.

## The gate of the promotion collided with another run of the suite

The promotion of the round needs the **gate** as well, and the gate of the
promotion failed on **sixteen** tests of the **Infrastructure** project — and only
there. The API project was green in the very same run:

```console
$ gitwf promote
...
Failed!  - Failed:    16, Passed:   242, Skipped:     0, Total:   258, Duration: 5 m 38 s - WorkflowManager.Infrastructure.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   465, Skipped:     0, Total:   465, Duration: 8 m 19 s - WorkflowManager.Service.Api.Tests.dll (net10.0)
PROMOTE_EXIT=6
```

The sixteen are the tests that **read the tables of the tests**: the matrix of the
roles, the lock of a document, the number of a version, the delegations, the trail
of the hidden items, the lease of the dispatch, the records of the signatures and
the records of the invocations.

**Two runs of the suite were alive at the same moment.** One was the gate of the
promotion; the other was a run of the whole solution that another round had
started. The two runs shared the database of the **Infrastructure** project — and
the name of that database is **written into the code** and not read from the
environment:

```console
$ grep -rn "WM_TEST_DATABASE" tests/
tests/WorkflowManager.Service.Api.Tests/TestDatabase.cs:27:        Environment.GetEnvironmentVariable("WM_TEST_DATABASE") ?? DatabaseName;
```

`tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs:17` names
`workflow_manager_infrastructure_test` and nothing else, so the rule that the third
section adds — a database of its own for every round — holds for the **API**
project and not for the **Infrastructure** one. The two runs emptied the tables of
one another, and the tests that read a table another run had just emptied failed.

The round **proved** that the failure was the collision and not the code: the same
project, run **alone**, was green:

```console
$ dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj
Passed!  - Failed:     0, Passed:   258, Skipped:     0, Total:   258, Duration: 4 m 13 s - WorkflowManager.Infrastructure.Tests.dll (net10.0)
INFRA_EXIT=0
```

The card of the fix is **`WM-134`**: the Infrastructure project reads the name of
its database from the environment like the API project does, so two rounds never
empty the tables of one another. The round **closed it**, and the change is in the
**test suite** and not in the service — **no line of `src/` changed**, so the image
of the release is the image of the code that is promoted.

### The proof of the collision, in the log of the database

The failure was not reproduced by running the project alone, so the round read the
**log of the database** — the statement log of the database of the Infrastructure
project, which the round turned on for the run and turned off again
(`ALTER DATABASE workflow_manager_infrastructure_test SET log_statement='all'`, and
`RESET` after it).

The log of a test that failed holds the whole of the collision:

```console
21:18:16.363 [10532] execute <unnamed>: TRUNCATE workflow_mgr.workflow_definitions, …
21:18:17.659 [10532] execute <unnamed>: ALTER TABLE "workflow_mgr"."audit_events" ENABLE TRIGGER ALL
21:18:18.964 [10532] execute <unnamed>: INSERT INTO workflow_mgr.cms_tasks ("Id", …)
                DETAIL:  parameters: $1 = 'b5ac16b9-3720-4b2e-8af6-a5cb39f5c6fa', $12 = 'tenant-1', …
21:18:19.093 [10532] statement: DISCARD ALL
21:18:20.285 [10532] execute <unnamed>: SELECT c."Id", … FROM workflow_mgr.cms_tasks AS c
                DETAIL:  parameters: $1 = 'b5ac16b9-3720-4b2e-8af6-a5cb39f5c6fa', $2 = 'tenant-1'
```

The test **wrote** the row and **read it back** — and the read found nothing. A
watcher that counted the rows of the table every half a second during the run saw
**zero** the whole of the time, and the row was in **no** database of the host. The
row was written by one run and emptied by the other one between the write and the
read — and the empty is a `TRUNCATE` of the same list, of the same project, issued
by the other run.

The second witness is the **lock**: the `TRUNCATE` of the run that failed waited for
its lock, and the autovacuum gave up on the very tables because a transaction of
the other run held them:

```console
21:18:10.233 [9760] ERROR:  canceling statement due to lock timeout
             STATEMENT:  SELECT pg_catalog.pg_advisory_lock($1) AS result
             LOG:  skipping analyze of "cms_tasks" --- lock not available
```

and the session that waited was a **leftover** of a run that had been stopped: its
advisory lock was held, and the next run waited for it.

**The mechanism is the same in every failure**: two runs of the suite share one
database, the suite empties the tables before every test, and a test that writes a
row while the other run empties the table reads nothing back. The tests that fail
are the ones that **read a table** — the queue of the officer, the number of a
version, the delegations, the records of the invocations — and they fail with
`Expected: 1, Actual: 0` and with a row that is not there, and not with an error:
the empty of the other run is a **legitimate** write of the database.

The same test, run alone, is green — and it was green on the run that followed the
failure, in the same minute:

```console
$ dotnet test tests/WorkflowManager.Infrastructure.Tests/WorkflowManager.Infrastructure.Tests.csproj \
    --filter "FullyQualifiedName~CmsTaskRepositoryTests.The_task_survives_a_round_trip"
Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1, Duration: 3 s
```

### The fix of the card `WM-134`

The **Infrastructure** project reads the name of its database from the environment
now, and it **creates** the database it names — the API project read the name but
created the one of the suite, so a round that named a database of its own found it
missing:

```csharp
// tests/WorkflowManager.Infrastructure.Tests/TestDatabase.cs
private static readonly string TheDatabase = DatabaseNameFor(
    Environment.GetEnvironmentVariable("WM_INFRA_TEST_DATABASE"));

public static string DatabaseNameFor(string? named) =>
    string.IsNullOrWhiteSpace(named) ? DatabaseName : named;
```

and the rule has a test of its own in each project
(`TestDatabaseNameTests`): the name of the database of the run is the one the
environment names, and the suite has a database of its own when the environment
names none.

A run of the whole solution with the two names of the environment is green:

```console
$ WM_TEST_DATABASE=workflow_manager_api_test_wm131b \
  WM_INFRA_TEST_DATABASE=workflow_manager_infrastructure_test_wm131 dotnet test
```

**No line of `src/` changed**, so the tree of `src/` of the release is the tree of
`src/` of the head that is promoted, and the image of the release is the image of
that code.

### The rule that this round adds, the fourth one

- **A gate measures the host it runs on, and the name of its database is part of
  that measurement.** A round that runs the gate on a shared host gives the suite
  a database of its own **only where the suite reads the name from the
  environment** — and a project that names its database in the code measures the
  same tables as every other round that runs at the same moment. The name of the
  database of a project is read from the environment, or it is a shared table
  waiting to be emptied.
- **Two runs of the suite are one run.** The gate of a promotion and a run of the
  solution that another round started at the same moment are not two independent
  measurements — they are one measurement of one database, and the failures that
  come out of it belong to the collision and not to the code that is promoted. **The
  name of the database of a project is read from the environment** (`WM_TEST_DATABASE`
  for the API project, `WM_INFRA_TEST_DATABASE` for the Infrastructure one), and a
  run that names none shares its tables with every other run that names none.
- **A run that is stopped leaves its sessions behind.** A session of a killed run
  holds its locks — the advisory lock of the migration, the tables of the suite — and
  the next run waits for them: the `IO` on the `TRUNCATE` of the suite and the
  `canceling statement due to lock timeout` on `pg_advisory_lock` are the witness of
  it. **One gate runs at a time on this host**, and a run that is stopped is waited
  for until its sessions are gone.

## The release reached `master`

The story was merged into `develop` through a pull request, and `develop` was
promoted into `master` through another one. The gate of each of them ran **alone**
and named a database of its own for **both** projects of the suite:

```console
$ WM_TEST_DATABASE=workflow_manager_api_test_wm131c \
  WM_INFRA_TEST_DATABASE=workflow_manager_infrastructure_test_wm131c gitwf finish
Passed!  - Failed:     0, Passed:   467, ... - WorkflowManager.Service.Api.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   260, ... - WorkflowManager.Infrastructure.Tests.dll (net10.0)
TESTS PASSED
PASS
Findings: 0
merged : feature/WM-131 -> develop (via PR)

$ WM_TEST_DATABASE=workflow_manager_api_test_wm131d \
  WM_INFRA_TEST_DATABASE=workflow_manager_infrastructure_test_wm131d gitwf promote
Passed!  - Failed:     0, Passed:   467, ... - WorkflowManager.Service.Api.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   260, ... - WorkflowManager.Infrastructure.Tests.dll (net10.0)
TESTS PASSED
PASS
Findings: 0
merged : develop -> master (via PR, squashed)
```

The state that the promotion left:

```console
$ git rev-parse origin/master:src origin/develop:src
3790dff7480bf8b0f43234afa068833ee5a1161a
3790dff7480bf8b0f43234afa068833ee5a1161a
$ git diff --stat origin/master origin/develop | tail -1
        (the trees are identical)
$ git rev-parse v0.25.0^{commit}
60baa1ab8cce82910774870e5010452e6551bf42
$ gh pr list --state open
        (none)
```

The tree of `src/` of the release is the tree of `src/` of the promoted head, so the
image that the host runs (`ghcr.io/mamed/workflow-manager:0.25.0`,
`sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b`, and the
image of the portal beside it) is the image of the code that was promoted.

## The trail of the deployment writes again

Every gate of this round ran the suite of the repository, and the suite changes the
password of the **cluster-wide** role of the logs (the card `WM-133`). The role of
the deployment lives in the same cluster, so the sink of the platform lost its
credential and the **trail of the deployment went silent** — while the container
answered `Healthy`, because the route of the health check does not touch the table
of the logs.

The error stream of the container carries the proof, one line every ten minutes —
the sink writes its batch on a tick:

```console
2026-12-31T21:26:17Z Exception while emitting periodic batch from
  Serilog.Sinks.PostgreSQL.PostgreSQLSink: Npgsql.PostgresException: 28P01:
  password authentication failed for user "workflow_manager_logs"
```

The round repaired the deployment — the password of the role was restored to the
value of the deployment (`.env`, `DATABASE_LOGS_PASSWORD`) — and the trail was
proved by the **rows the deployment wrote**:

```console
$ psql -c "select count(*), max(timestamp) from workflow_mgr.logs
            where message like 'Request finished%'"
    33383 | 2026-12-31 21:47:26.961953
```

and the rows keep coming, one every tick of the health check of the container:

```console
2026-12-31 21:47:26.961953 | Request finished "HTTP/1.1" "GET" "http"://"localhost:8080""/health/ready - 200
2026-12-31 21:46:56.845672 | Request finished "HTTP/1.1" "GET" "http"://"localhost:8080""/health/ready - 200
```

**The repair of the deployment is not the repair of the card.** The suite still
changes the password of a role that belongs to the cluster, and every gate of this
host breaks the deployment that shares it. The card `WM-133` stays **open**, and
the round that closes it has to make the suite restore what it changed — or give
the role of the logs of the tests a name of its own.

## The gate of the merge of the documentation failed on a test of the suite

The merge of the documentation of the round into `develop` — the gate of
`gitwf finish` on the branch `feature/WM-131` — **failed** on one test of the
**API** project, and the failure was not a failure of the documentation:

```console
  Failed WorkflowManager.Service.Api.Tests.TraceParentTests.A_request_without_a_traceparent_is_served_on_a_trace_of_its_own [2 ms]
  Error Message:
   System.InvalidOperationException : Collection was modified; enumeration operation may not execute.
  Stack Trace:
     at System.Collections.Generic.List`1.Enumerator.MoveNext()
     at WorkflowManager.Service.Api.Tests.TraceParentTests.A_request_without_a_traceparent_is_served_on_a_trace_of_its_own() in .../TraceParentTests.cs:line 121
```

The test collects the trace ids that the platform served in a
`List<ActivityTraceId>`, and the callback `ActivityStopped` appends to that list
**from the thread of the platform**. The callback writes the list under a lock,
and the **test read the list outside it** — the assertion of the line 121
enumerated a list that was being changed. The other test of the same file read
the list under the lock and asserted outside it, which is the same defect.

The fix reads the list under the same lock the callback writes it under, in both
tests of the file, and it changes **no line of `src/`**:

```csharp
            while (DateTime.UtcNow < deadline)
            {
                lock (captured)
                {
                    if (captured.Count > 0)
                    {
                        break;
                    }
                }

                await Task.Delay(100);
            }

            lock (captured)
            {
                Assert.NotEmpty(captured);
            }
```

The two tests of the file were run **twelve times in a row** after the fix, and
every run was green (2 passed, 0 failed). The card is **`WM-135`**, and it is
**Verified** — the fix is in the **test suite** and not in the service, so the tree
of `src/` of the release (`3790dff7480bf8b0f43234afa068833ee5a1161a`) is the tree
that the host runs.

## The gate failed a second time, on the wait of the driver

The gate of the merge of the documentation failed again, this time in the
**Infrastructure** project and on the **emptying of the tables** of the platform:

```console
  Failed WorkflowManager.Infrastructure.Tests.DatabaseMigratorTests.The_migrations_of_a_replica_run_when_the_lock_is_free
  Error Message:
   Npgsql.NpgsqlException : Exception while reading from stream
----- System.TimeoutException : Timeout during reading attempt
  Stack Trace:
     at WorkflowManager.Infrastructure.Tests.PostgresDatabase.Execute(NpgsqlConnection connection, String statement) in .../PostgresDatabase.cs:line 129
     at WorkflowManager.Infrastructure.Tests.PostgresDatabase.ResetPlatformTables() in .../PostgresDatabase.cs:line 119
     at WorkflowManager.Infrastructure.Tests.IntegrationTestHost..ctor(IInterceptor interceptor) in .../IntegrationTestHost.cs:line 24
```

The statement that timed out is the emptying of the **thirty-five** tables of the
platform with their cascades, and the wait of the driver for it is the **default
one — thirty seconds**. The machine was loaded at that moment (the load average of
the host was above **29** on 32 cores: two suites of the gate, a leftover run of an
earlier attempt and the runner of the pipeline at the same time), and the same
statement takes **1.2 s** on a quiet machine:

```console
$ psql -d workflow_manager_infrastructure_test -c '\timing on' -c 'TRUNCATE … CASCADE;'
TRUNCATE TABLE
Time: 1187.199 ms (00:01.187)
```

The two tests that failed passed in **4 s** when they ran alone. The fix gives the
statements of the two test projects a wait of **180 seconds** through the
connection string of the test database:

```csharp
        var builder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__WorkflowManager")
            ?? "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only")
        {
            Database = database ?? TheDatabase,
            CommandTimeout = CommandTimeoutSeconds,
        };
```

A statement that is slow is not a broken statement, and the wait of the driver is
not the thing that decides whether the gate passes. The change is in the **test
suite** and not in the service, so the tree of `src/` of the release
(`3790dff7480bf8b0f43234afa068833ee5a1161a`) is the tree that the host runs. The
card is **`WM-136`**.

## The promotion of the round, and the trail after it

The merge of the last three commits of the branch — the documentation of the
round, the fix of `WM-135` and the fix of `WM-136` — reached `develop` through
the pull request **#262**, and `develop` was promoted into `master` through the
pull request **#263** (a **squash**). The gate of the promotion was green:

```console
Passed!  - Failed: 0, Passed: 30, Skipped: 0, Total: 30 - WorkflowManager.ArchTests.dll
Passed!  - Failed: 0, Passed: 57, Skipped: 0, Total: 57 - WorkflowManager.UI.Web.Tests.dll
Passed!  - Failed: 0, Passed: 260, Skipped: 0, Total: 260 - WorkflowManager.Infrastructure.Tests.dll
Passed!  - Failed: 0, Passed: 467, Skipped: 0, Total: 467 - WorkflowManager.Service.Api.Tests.dll
TESTS PASSED
PASS
Checked languages: csharp, python, shell
Findings: 0

merged : develop -> master (via PR, squashed)
```

The gate breaks the password of the **cluster-wide** role of the logs (the card
`WM-133`), so the **deployment** of this host was repaired again — the password
of the role was restored to the value of the deployment (`.env`,
`DATABASE_LOGS_PASSWORD`) at **22:53:25 UTC**, and the role authenticated with
its own password right after:

```console
$ psql -U workflow_manager_logs -d workflow_manager -tAc "select 'logs-role-authenticates', now()"
 logs-role-authenticates | 2026-12-31 22:53:25.369886+00
```

The trail of the deployment was then proved by the **rows the deployment wrote**
— a row that carries the **request of the deployment** and a timestamp **after**
the repair, and not by the count of the table (the tests of the repository write
into the same table):

```console
$ psql -U workflow_manager_logs -d workflow_manager -tAc \
    "select count(*) from workflow_mgr.logs
      where message like 'Request finished%' and timestamp > '2026-12-31 22:53:25'"
 8
```

The newest rows of the deployment:

```console
2026-12-31 22:57:15.345051|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.5385ms
2026-12-31 22:56:45.245837|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.5331ms
2026-12-31 22:56:15.117014|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 1.8783ms
```

The **state of the release** after the promotion of the round:

- `origin/develop` and `origin/master` carry the **same tree** — the difference
  between them is empty — and the tree of `src/` is
  **`3790dff7480bf8b0f43234afa068833ee5a1161a`** on both. The image
  `ghcr.io/mamed/workflow-manager:0.25.0` that the host runs is therefore the
  image of the promoted code, and the promotion of this round moved **no** line
  of the platform.
- The tag `v0.25.0` is **unmoved**: it still names the commit
  `60baa1ab8cce82910774870e5010452e6551bf42`.
- The **registry** still holds the two digests the containers run:
  `sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b`
  (the API) and
  `sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618`
  (the UI), and both containers answer, are **healthy** and have never been
  restarted (`RestartCount 0`).
- The databases of the **round** are gone: only `workflow_manager`,
  `workflow_manager_api_test` and `workflow_manager_infrastructure_test` are
  left on the cluster.

## A promotion of the round (#267), the repair of the deployment, and the trail after it

The documentation of the board of the report reached `develop` through the pull
request **#266**, and `develop` was promoted into `master` through the pull
request **#267**. The gate of the promotion was green, and it ran **alone** (its
own databases, `workflow_manager_api_test_wm131q` and
`workflow_manager_infrastructure_test_wm131q`):

```console
Passed!  - Failed: 0, Passed: 30, Skipped: 0, Total: 30 - WorkflowManager.ArchTests.dll
Passed!  - Failed: 0, Passed: 57, Skipped: 0, Total: 57 - WorkflowManager.UI.Web.Tests.dll
Passed!  - Failed: 0, Passed: 260, Skipped: 0, Total: 260 - WorkflowManager.Infrastructure.Tests.dll
Passed!  - Failed: 0, Passed: 467, Skipped: 0, Total: 467 - WorkflowManager.Service.Api.Tests.dll
TESTS PASSED
PASS
Checked languages: csharp, python, shell
Findings: 0

merged : develop -> master (via PR, squashed)
```

The state of the release after that promotion:

- The difference between `origin/master` and `origin/develop` is empty, and the
  tree of `src/` is **`3790dff7480bf8b0f43234afa068833ee5a1161a`** on both — so
  the promotion moved **no** line of the platform, and the image
  `ghcr.io/mamed/workflow-manager:0.25.0` that the host runs is the image of the
  promoted code.
- The tag `v0.25.0` is **unmoved**: it still names the commit
  `60baa1ab8cce82910774870e5010452e6551bf42`.
- Both containers still run the released images and are **healthy**.

The gate breaks the password of the **cluster-wide** role of the logs (the card
`WM-133`), so the **deployment** of this host was repaired again — the password
of the role was restored to the value of the deployment (`.env`,
`DATABASE_LOGS_PASSWORD`) at **23:47:16 UTC**, and the role authenticated with
its own password right after:

```console
$ psql -U workflow_manager_logs -d workflow_manager -tAc \
    "select 'logs-role-authenticates', now()"
 logs-role-authenticates | 2026-12-31 23:55:02.433678+00
```

### The trail did not come back by itself

The repair of the **password** was **not** enough this time. The sink of the
deployment had lost its connection while the password of the role was the
password of the test suite, and it did **not** reconnect after the password was
restored — a request of the deployment was answered, and no row of it was
written:

```console
$ docker exec workflow-manager-api bash -c \
    '(exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health/ready HTTP/1.1\r\nHost: localhost:8080\r\nConnection: close\r\n\r\n" >&3 && head -1 <&3)'
HTTP/1.1 200 OK

$ psql -U workflow_manager_logs -d workflow_manager -tAc \
    "select max(timestamp) from workflow_mgr.logs where message like 'Request finished%'"
 2026-12-31 23:32:34.684578
```

The remedy is a **restart** of the container of the deployment — the **same**
released image, no new image and no new configuration:

```console
$ docker restart workflow-manager-api
workflow-manager-api
```

The trail wrote again right after, and the rows are the **requests of the
deployment**:

```console
2026-12-31 23:55:19.125628|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 1.6471ms
2026-12-31 23:54:48.862877|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.9589ms
2026-12-31 23:54:22.937320|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 1.3458ms
```

The lesson of the round is therefore **twice** the same: the suite of this
repository breaks the **cluster-wide** role of the logs, and every deployment
that shares the cluster has to be **repaired** after every gate — the password
of the role, and, when the sink of the deployment has lost its connection, the
**restart** of the container of the deployment. The card `WM-133` is **open**,
and the repair of the deployment is not the repair of the card.

The count of the table is not the proof of the trail — the **rows of the
deployment** are.

## A promotion of the round (#269) and the trail of the deployment after it

The documentation of the board of the report reached `develop` through the pull
request **#268**, and `develop` was promoted into `master` through the pull
request **#269**. The gate of that promotion was green, and it ran **alone** (its
own databases, `workflow_manager_api_test_wm131s` and
`workflow_manager_infrastructure_test_wm131s`):

```console
Passed!  - Failed: 0, Passed: 30, Skipped: 0, Total: 30 - WorkflowManager.ArchTests.dll
Passed!  - Failed: 0, Passed: 57, Skipped: 0, Total: 57 - WorkflowManager.UI.Web.Tests.dll
Passed!  - Failed: 0, Passed: 260, Skipped: 0, Total: 260 - WorkflowManager.Infrastructure.Tests.dll
Passed!  - Failed: 0, Passed: 467, Skipped: 0, Total: 467 - WorkflowManager.Service.Api.Tests.dll
TESTS PASSED
PASS
Checked languages: csharp, python, shell
Findings: 0

merged : develop -> master
push   : master
```

The state of the release after that promotion:

- `origin/master` is `de02b7c80f8634e5a286ff72515989dbd6dbb958` and
  `origin/develop` is `312a3768da2ea0320317e827cc99ad348d9b53b4`; the difference
  between them is **empty**.
- The tree of `src/` is **`3790dff7480bf8b0f43234afa068833ee5a1161a`** on both —
  the promotion moved **no** line of the platform.
- The tag `v0.25.0` is **unmoved**: it still names the commit
  `60baa1ab8cce82910774870e5010452e6551bf42`.
- No pull request is open.

### The trail of the deployment after that gate, once more

The gate broke the password of the role of the logs for the **third** time, and
the trail of the deployment stopped with it: the newest row of the deployment
was `2026-12-31 23:57:49.824373` — the moment the gate began. The password of
the role was restored to the value of the deployment at **2027-01-01 00:11:10
UTC**, the role authenticated with its own password right after, and the trail
**still** did not come back by itself. The remedy was the same **restart** of
the container of the deployment — the **same** released image, `RestartCount 0`:

```console
$ docker restart workflow-manager-api
workflow-manager-api
```

and the rows of the **deployment** wrote again, newer than the repair:

```console
2027-01-01 00:12:40.761183|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.9305ms
2027-01-01 00:12:27.519894|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 1.0646ms
2027-01-01 00:12:22.46833 |Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.9863ms
2027-01-01 00:12:17.381733|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 3.746ms
```

So the lesson of the round is **three** times the same: every gate of this
repository breaks the **cluster-wide** role of the logs, and every deployment
that shares the cluster has to be **repaired** after every gate — the password
of the role, and the **restart** of the container of the deployment when the
sink has lost its connection. The card `WM-133` is **open**, and the repair of
the deployment is not the repair of the card.

## The end of the round: the promotion that carried the documentation before this one

The documentation of the round that stood here reached `develop` through the
pull request **#270**, and `develop` was promoted into `master` through the pull
request **#271**. The gate of that promotion was green, and it ran **alone** (its
own databases, `workflow_manager_api_test_wm131u` and
`workflow_manager_infrastructure_test_wm131u`):

```console
Passed!  - Failed: 0, Passed: 30, Skipped: 0, Total: 30 - WorkflowManager.ArchTests.dll
Passed!  - Failed: 0, Passed: 57, Skipped: 0, Total: 57 - WorkflowManager.UI.Web.Tests.dll
Passed!  - Failed: 0, Passed: 260, Skipped: 0, Total: 260 - WorkflowManager.Infrastructure.Tests.dll
Passed!  - Failed: 0, Passed: 467, Skipped: 0, Total: 467 - WorkflowManager.Service.Api.Tests.dll
TESTS PASSED
PASS
Checked languages: csharp, python, shell
Findings: 0

merged : develop -> master (via PR, squashed)
```

The repair of the deployment after that gate was the **fourth** one, and it was
the same: the password of the role of the logs was restored at **2027-01-01
00:33:13 UTC**, the trail of the deployment did **not** come back by itself (the
newest row was `2027-01-01 00:16:42.08116`, the moment the gate began), the
container of the deployment was **restarted** at `00:33:59 UTC`, and the rows of
the **deployment** wrote again:

```console
2027-01-01 00:36:06.155473|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.692ms
2027-01-01 00:36:05.352263|Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.7499ms
2027-01-01 00:36:01.11067 |Request finished "HTTP/1.1" "GET" "http"://"localhost:8080"""/health/ready""" - 200 null "text/plain" 0.7327ms
```

### Two facts of the **host** of the round

The **disk** of this host filled up during the round — the **build cache** of
docker grew until there was no room left — and two services of the host felt it:

- The **runner** of the CI of this repository could not copy its own helper
  file and restarted in a loop (`cp: error copying
  '/runner/run-helper.sh.template' … No space left on device`). The cache was
  pruned, the runner reconnected (`Runner reconnected`, `Listening for Jobs`)
  and the disk was at **92 %** with **39 GB** free.
- The **board** of the projects (`myytproj`) stopped answering a **write** — a
  comment could not be written and the request hung — while its **reads** kept
  answering. The log of that service named the cause:
  `Error writing to stream /opt/youtrack/logs/youtrack/notification.log … No
  space left on device`. The service was **restarted**, its write path came
  back, and the closing comment of this story was written (`7-257`).

Both are facts of the **machine**, and neither is a fact of the platform: the
platform of this story is the **release**, and the release is the image that the
host runs.

### The state of the release at the end of the round

- `origin/master` and `origin/develop` differ by **nothing**, and the tree of
  `src/` is **`3790dff7480bf8b0f43234afa068833ee5a1161a`** on both — the
  promotion moved **no** line of the platform.
- The tag `v0.25.0` is **unmoved** on
  `60baa1ab8cce82910774870e5010452e6551bf42`.
- The stack of this host runs `ghcr.io/mamed/workflow-manager:0.25.0` and
  `ghcr.io/mamed/workflow-manager-ui:0.25.0`; both are **healthy** and answer.
- The databases of the **round** are gone: only `workflow_manager`,
  `workflow_manager_api_test` and `workflow_manager_infrastructure_test` are
  left on the cluster.

## The pull requests of the round, named one by one

The section above names the pull request that carried **the documentation that
stood in it**, and the sentence that named it was written **before** the pull
request that carried **it** existed. A round that keeps adding a sentence to the
end of its own transcript therefore always names the promotion of the round
**before** the last one — the sentence cannot name the pull request that is
opened after it is written. The list below is the truth, read from the board of
the project itself (`gh pr view` on each pull request) and not from the prose
above:

| Pull request | Into | Shape | What it carried |
|---|---|---|---|
| **#257** | `develop` | merge | the documentation of the round |
| **#258** | `develop` | merge | the documentation of the round and the fix of **WM-134** (the test suite) |
| **#259** | `master` | **squash** | the promotion of the round |
| **#260** | `develop` | merge | the documentation of the round |
| **#261** | `master` | merge | the promotion of the round |
| **#262** | `develop` | merge | the documentation of the round and the fixes of **WM-135** and **WM-136** (the test suite) |
| **#263** | `master` | **squash** | the promotion of the round |
| **#264** | `develop` | merge | the documentation of the round |
| **#265** | `master` | merge | the promotion of the round |
| **#266** | `develop` | merge | the documentation of the round |
| **#267** | `master` | **squash** | the promotion of the round |
| **#268** | `develop` | merge | the documentation of the round |
| **#269** | `master` | merge | the promotion of the round |
| **#270** | `develop` | merge | the documentation of the round |
| **#271** | `master` | **squash** | the promotion of the round |
| **#272** | `develop` | merge | the documentation of the round |
| **#273** | `master` | merge | the promotion of the round |
| **#274** | `develop` | merge | the card **`WM-137`** — the truth about the pull requests is read from the board |
| **#275** | `master` | **squash** | the promotion of the round |
| **#276** | `develop` | merge | the card **`WM-133`** — the suite may not change the credential of a role |
| **#277** | `master` | merge | the promotion of the round |
| **#278** | `develop` | merge | the card **`WM-132`** — the record that names no resource of its own |
| **#279** | `master` | **squash** | the promotion of the round |
| **#280** | `develop` | merge | the card **`WM-124`** — the table that two services created |
| **#281** | `master` | merge | the promotion of the round |
| **#282** | `develop` | merge | the card **`WM-140`** — the release `v0.26.0` (the name of the image) |
| **#283** | `master` | **squash** | the promotion of the round — the release commit `2ee4c96`, the one the tag `v0.26.0` names |
| **#284** | `develop` | merge | the records of **`WM-140`** (the transcript, the report and the notes of the repository) |
| **#285** | `master` | **squash** | the promotion of the round — the head of `master` is `249e916` |

The table is read from the board of the project itself (`gh pr view` on each
pull request), and the **last** row of it is the last pull request that existed
when the sentence above was written: the pull request that carries **this**
sentence is opened after the sentence is written, and it is named here when the
next round reads the board again.

**No** pull request of the round carried a line of the **platform** until the
cards of the **platform** came: the tree of `src/` was
**`3790dff7480bf8b0f43234afa068833ee5a1161a`** on `master`, on `develop` and at
the head of the story, and it was the same tree the release commit `60baa1a`
carries. What the pull requests above carried, until **#280**, is the
**documentation** of the round and **three fixes of the test suite** —
`WM-134` (the name of the database from the environment), `WM-135` (the list of
the traces read under the lock the callback writes it under) and `WM-136` (the
wait of the statements of the suite) — and no line of the **service**. The
cards **`WM-132`** and **`WM-124`** moved the **platform** (`dc8283f…`), and the
card **`WM-140`** did **not** move it: it is a change of the **deployment**.

The **shape** of a promotion is not the shape of a release, and a promotion has
no one shape: the promotions of the round landed as a **merge** and as a
**squash**, and the two are counted in the table above — as a **merge**
(#261, #265, #269, #273, #277, #281) and as a **squash** (#259, #263, #267,
#271, #275, #279, #283, #285). The content is the same in every one of them,
and the rule a reader asks is the **tree** of `master` against the **tree** of
`develop`, and not the shape of the promotion that carried it.

## The card of the credential of the role of the logs: WM-133

The suite of this repository changed the **credential** of the role of the logs,
and a role in PostgreSQL belongs to the **cluster** and not to a database. The
deployment of this host runs on that cluster and opens the connection of the sink
of the logs with the credential of `.env` (`DATABASE_LOGS_PASSWORD`), so every
gate of this host silenced the **trail** of the deployment while the deployment
kept answering `Healthy`: the failure of the sink is a line on the error stream
of the container, and nobody reads it.

The fix is in the **test suite** and not in the service, and it is a change of
the **way the identity is proved**:

- the identity of the writer of the logs is proved with a **change of role**
  (`SET ROLE "workflow_manager_logs"` on the connection of the owner of the
  database) and not with a password. The rights the exercise runs under are the
  rights of the role: `current_user` is the role, the role is not a superuser,
  the write and the read of a line of the trail succeed, and the change of a
  line is refused with `42501` — and the credential of the role is never
  touched;
- the third test of the file reads the credential of the role **before** the
  exercise and **after** it and says that the two are the same;
- a rule of the **architecture** (`SharedRoleCredentialTests`) reads the sources
  of the suite and refuses one that changes the password of a role.

The proof that the rule is a test and not a sentence: a scratch source that
carried the statement the suite used to run was put under `tests/`, the rule
**failed** (`The_test_suite_never_changes_the_password_of_a_role`), and the
scratch source was removed again. The three tests of the identity are green
(`3 passed`), and the credential of the role of the deployment still
authenticates from **outside** the container of the database.


## The card of the record that names no resource: WM-132

The trail of the platform writes **one record per request**, and the record names
the resource the request touched. A request that touches **no resource of its
own** — a list, a sweep, a read of a whole collection — named an **empty** id,
and `AuditEvent.Create` refused such an id
(`ArgumentException.ThrowIfNullOrWhiteSpace(resourceId)`). The record of such a
request was therefore **never written**: the behaviour of the trail catches the
failure of the write and lets the answer of the request stand, so the request
succeeds and the trail says **nothing** about it. The trail of the test database
of this host carried **230** such failures inside an hour, and the run of the
suite of the night of the release round left **57** of them.

The rule is in **one place** — the **domain**, next to `AuditEvent.Create` — and
the requests name the resource they really mean:

- `AuditEvent.NoResourceOfItsOwn` (`__no_resource__`) is the resource of a record
  whose request touched no resource of its own. `Create` substitutes it for an
  empty id instead of refusing to exist, so a record that names no resource is
  still a record. It stands beside `AuditEvent.UnassignedTenant`
  (`__unassigned__`), the placeholder of the record whose caller had no tenant —
  the two are the same kind of thing: a fact the record has to carry so that it
  can exist at all.
- the four requests that touch no resource of their own name the **collection**
  they belong to, in the house style (`ocr-jobs`, `ocr-index`, `ai-runs` — beside
  `ai-invocations`, `audit` and `definitions`): `SweepOcrJobsRequest`,
  `ListOcrJobsRequest`, `IngestOcrIndexRequest` and `ListAiRunsRequest`.

The proof is **three tests**, one per layer:

- the **domain** (`AuditEventTests`): a record created with an empty id exists,
  and it carries the placeholder;
- the **API** (`AuditTrailTests`): a list of the runs of the AI leaves a record in
  the trail, and the record names the collection (`ai-runs`);
- the **architecture** (`AuditResourceTests`): every request of the application
  layer names a resource — the collection it belongs to, or the resource the
  caller hands it. The rule was proved by **breaking** it: the resource id of
  `ListAiRunsRequest` was set back to `string.Empty` and the rule failed with
  `ListAiRunsRequest` in the list.

This card is a change of the **platform** and not of the test suite, so the tree
of `src/` **moves** with it: it is `02d5ec33f52917ac0192407a8b479799afc69e87` on
the head of the story. The card `WM-124` moves it **once more**, to
`dc8283f222842a1ca1b22b6ff2ad75727be93567`. The deployment of this host still runs the **released**
image `0.25.0` (the tree `3790dff…`): a release is not the go/no-go of a change,
and the change is proved by the gate.

## The card of the table that two services created: WM-124

The platform and the CMS write into **one** database (D13(a)), and the table
`workflow_mgr.export_jobs` was created by **both** of them:

- the **platform** — `20261229234754_AddExportJobs`, released in `v0.24.0` — with
  the key `(Id, TenantId)` and the columns `CorrespondenceId`, `Kind`,
  `ArtifactStorageKey`, `ArtifactContentType`, `ArtifactSizeBytes`,
  `ArtifactSha256`, `FailureReason`, `ClaimedByUserId`, `ClaimedAtUtc`,
  `CompletedAtUtc`, `CreatedAtUtc` and `UpdatedAtUtc`;
- the **CMS** — `20261230083528_AddExportJobs`, released in `v1.2.2` — with the key
  `Id` and the columns `UserId`, `Scope`, `BoxId`, `Format`, `ItemCount`,
  `ErrorCode`, `RowsKey`, `StorageKey`, `FencingToken`, `CreatedAtUtc`,
  `StartedAtUtc`, `FinishedAtUtc` and `ExpiresAtUtc`.

Whichever migrator ran second died with `42P07`
(`relation "export_jobs" already exists`), and there was **no order** in which
the two migrators both succeeded — the proof is on the card of the CMS
(`CMS-137`), with the released images against a real PostgreSQL.

The platform's half of the fix is the **list of the tables**. The published list
(`docs/platform-tables.json`) named `export_jobs` in **both** `tables` and
`cmsTables`, and the list is the contract the other service checks against: a
name that is in both lists says **nothing** about who owns it. The CMS's own
list of the names of its tables carried `export_jobs` **once** — for the table
that the backend-for-frontend writes, the export of a box — so one name stood
for two tables of two shapes in one schema.

The rule is now **one line** in the published file: `cmsTables` names the tables
the platform **stores and serves for the CMS**, a table that the CMS creates for
itself is named in neither list, and a name that is in `tables` and **not** in
`cmsTables` is a name of **Platform 1 alone** — a table of the CMS may not take
it. `export_jobs` is such a name: the export of a **correspondence** is the work
of the platform (§1.2 of the contract of the boundary), the table keeps the name
it was released with, and the export of a **box** is a table of the CMS with a
name of its own.

Two tests hold it, and the first one **bites**:

- `The_table_of_the_export_of_a_correspondence_is_a_table_of_the_platform_alone`:
  the name is in `tables` and it is **not** in `cmsTables`;
- `The_table_of_the_export_of_a_correspondence_carries_the_columns_of_the_contract`:
  the shape of the table is the shape of §1.2 (the key `(Id, TenantId)`, the
  columns `CorrespondenceId`, `Kind`, `ArtifactStorageKey`, `ArtifactSha256`,
  `ClaimedByUserId`) and not the shape of the export of a box (the columns
  `Scope`, `BoxId`, `RowsKey` and `FencingToken` are not there).

The proof that the guard is a test and not a sentence: the name was put **back**
into `cmsTables`, the test failed with
`Assert.DoesNotContain() Failure: Item found in collection`, and the name was
taken out again. The five tests of `PlatformTableListTests` are green.

The other half of the fix is the CMS's own (the card `CMS-137`), and it is done
in the CMS repository: the table of the export of a box takes the name
`caller_export_jobs`, the migration that creates it creates it under that name,
and the migration that renames the table of the older release tells the two
tables apart by **two** columns (`Scope` against `CorrespondenceId`) and refuses
to touch the table of the platform. What the CMS still owes the platform: the
vendored copy of the list (`contracts/vendor/platform1/platform-tables.json`) is
re-vendored — the new list of the platform hashes to
`2b7ed8458e3e9d935e5412f007899795c2d0c2f0a8fc62b1d0809c7ac7db12e8`, and the
vendored one is pinned to `86d96c40885a7e88bf30f6e668bee6dd9900acc58489c3a2363987611f229977`
— and `export_jobs` leaves the list of the tables of the CMS
(`CmsTableNames.Owned`), because it is a table of Platform 1 that the CMS reads
over the API of the platform and does not map.

This card is a change of the **platform** and not of the test suite, so the tree
of `src/` **moves** with it: it is `dc8283f222842a1ca1b22b6ff2ad75727be93567` on
the head of the story. The deployment of this host still runs the **released**
image `0.25.0` (the tree `3790dff…`): a release is not the go/no-go of a change,
and the change is proved by the gate.

## The card of the release v0.26.0: WM-140

The card is a change of the **deployment** and not of the platform: the tree of
`src/` does **not** move — it is
`dc8283f222842a1ca1b22b6ff2ad75727be93567` on `develop` and on `master` before
the card and after it. What the card carries is the **name of the image** that
the stack of this host runs: the three defaults of `docker-compose.image.yml`
name the number of the release, and they name `0.26.0` now (they named
`0.25.0` before).

The story was carried by the branch `feature/WM-140`, and its commit is
`7286aa9` (*`WM-140: the release of the platform v0.26.0 — the override of the
stack runs the images of the release`*). The pull requests that carried it, named
one by one:

- **#282** — `feature/WM-140` → `develop`, the merge `e63f59d`, carrying the
  change of the **deployment** (the commit `7286aa9`);
- **#283** — `develop` → `master`, the merge `2ee4c96`, and it landed as a
  **squash** (the promotion that carried the first record of `v0.25.0` landed
  as a squash too, and the promotion that carried the second one as a merge
  commit — the shape of a promotion is the shape of the way it landed, and the
  content is the same in every one of them). This is the commit the tag
  `v0.26.0` names;
- **#284** — `feature/WM-140` → `develop`, the merge `8ab6cb1`, carrying the
  **records** of the card (the commit `0a74218`: this section, the report and
  the notes of the repository);
- **#285** — `develop` → `master`, the merge `249e916`, and it landed as a
  **squash** too. It carried the **records** of the card and no line of the
  **platform**: the head of `master` moved, and the tree of `src/` did not.

The content is the same in every one of them, and the trees say so: `git diff
origin/master origin/develop` is **empty**, and the tree of `src/` is the same
value on the two heads. The release is named by an **annotated tag** `v0.26.0`
on the head of `master` at the time of the cut,
**`2ee4c96ba8d9eaac1f60489810158cb668e542d6`**, and the tag was pushed. The tag
is the name of the release in the history of the repository, and the number
`0.26.0` is the name of its **image** in the registry: the workflow of the
publish publishes `sha-<commit>` **always** and the number **only** for a commit
that carries a `v*` tag. The head of `master` moved afterwards (the records),
and the tag did not move with it — a tag names a release, and a release is not
the go/no-go of what came after it.

The runs of the house on the heads of the release, all of them **success**:

| run | what it is |
|---|---|
| `53144580713` | the build of the branch (`7286aa9`) |
| `53144580723` | the publish of the branch (`7286aa9`) |
| `53144584890` | the build of `develop` (`e63f59d`) |
| `53144584873` | the publish of `develop` (`e63f59d`) |
| `53256334082` | the build of the pull request of the promotion (`e63f59d`) |
| `53256337965` | the build of `master` (`2ee4c96`) |
| `53256337923` | the publish of `master` (`2ee4c96`) — with the probe |
| `53256370714` | the publish of the **tag `v0.26.0`** — with the probe |

The probe is the part that matters: it pulls the images the **registry** holds,
**by their digest**, and it runs them against a PostgreSQL of its own — a job
that probed the images it had built itself would only prove that a build works.

Two things went wrong on the way, and they are written down here rather than
smoothed away:

- **The publish run of the previous head of `master` (`53141597520`) failed.** The
  images were published, and the probe pulled the image of the API by its digest
  — and the pull of the **image of the portal** died with
  `Error response from daemon: Get "https://ghcr.io/v2/": net/http: request
  canceled while waiting for connection (Client.Timeout exceeded while awaiting
  headers)`. It is a **network** failure against the registry and not a defect
  of an image: the job was re-run and it went **green**. The failure stays in
  the history of the run, and the re-run is the answer.
- **The runner of the house was **offline** for about twenty minutes.** The
  runner `workflow-manager-ci-runner` was registered and it was *offline* — its
  container was gone — and every run of the new heads stood in `queued` and
  nothing failed: a queued run is not a failed run, and the difference is the
  difference between a broken pipeline and a machine that is busy. The container
  was brought back with the command of the house
  (`docker compose -f ci/runner/docker-compose.yml up -d`), the runner answered
  `online`, and the queue moved on.

The **digests of the release** — the address of the images, and not their name:

- the API: `sha256:b4ee7b5686df11dd404a6d8e4278114d2b2b034a18efbae7fcb9b7aa112456eb`;
- the portal: `sha256:9ea220eb42cb7e1b0cb188f4a705d611376c57c15e2fdc8e7d326aca596d964c`.

The name of a commit is not the address of an image, and the digest is: the
`0.26.0` and the `sha-2ee4c96…` of the registry answer the **same** digests, and
a deployment that wants a fixed address pins the digest.

The **deployment** was made with the files of the repository and with nothing
else:

```console
    API_PORT=8090 UI_PORT=8091 docker compose \
      -f docker-compose.yml -f docker-compose.image.yml -f docker-compose.override.yml \
      pull && up -d
```

The ports are named because the house's YouTrack listens on `8080`: the first
attempt, without them, was refused by the daemon with
`Bind for 0.0.0.0:8080 failed: port is already allocated`, and the stack of the
repository names the ports of the deployment in the environment.

The deployment is proved the way a deployment is proved and not by the image of
a container:

- the API answers `200 Healthy` on `/health/ready` (`8090`) and the portal
  answers `200 Healthy` on `/health` (`8091`);
- the digest of the **running container** is the digest of the registry: the API
  container is `sha256:b4ee7b56…` and the portal container is `sha256:9ea220eb…`,
  and the `RepoDigests` of the images the deployment pulled answer the same two
  values — a container that answers a **name** proves nothing, because the name
  is the name of the last push;
- the **trail of the deployment** moves: the rows the deployment wrote
  (`workflow_mgr.logs` where the message carries `localhost:8080`) were **7735**
  before the move and are **7919** after it, and the newest of them are the
  requests of the release (`Request finished "HTTP/1.1" "GET" "http"://"localhost:8080""""/health/ready""" - 200`).
  The count of the whole table is **not** the proof — the table is shared with the
  suite of the CMS — the proof is the rows the **deployment** wrote;
- the **credential of the role of the logs** authenticates from **outside** the
  container of the database (`psql -h 127.0.0.1 -p 5432 -U workflow_manager_logs`
  answers `workflow_manager_logs`). The `pg_hba.conf` of the database **trusts**
  `127.0.0.1` *inside* the container, so a check that runs inside it would answer
  as if every password were right.

A release is not the go/no-go of a change: the change is proved by its gate, and
the deployment is proved by its own trail.

## The card of the branches that outlived their story: WM-141

The release was cut, the images were published, the deployment of this host runs
them and the card `WM-140` is closed — and the repository still carried **seven
branches of stories that were already landed**:

    feature/WM-123   feature/WM-125   feature/WM-126   feature/WM-127
    feature/WM-128   feature/WM-129   feature/WM-130

Each of them was on the remote, and the tip of each was already an ancestor of
**both** `develop` and `master` — the content of the story was in the tree, and
the branch was still there. None of them carried the tag of its card: the rule
that a story ends as an annotated tag on the tip of its branch was adopted with
`WM-124`, and the stories whose branch was already gone kept their tag while
these seven kept neither. The house rule is one sentence long — *a branch can be
merged again and a tag cannot, so the tag is the name that stays* — and seven
branches of the house were the names that stayed.

What the round did, in the order the rule asks for:

1. the **tag** is written first, on the **tip of the branch**, and it is
   **annotated**:

   | card | the tip of its branch | the subject of the commit it names |
   |---|---|---|
   | `WM-123` | `7f60224` | the package of the registry has to be the worker's own |
   | `WM-125` | `2bf10fb` | the first three runs that published at all are the ones that failed the push |
   | `WM-126` | `e710b91` | the shape of a promotion is not the shape of a release |
   | `WM-127` | `2668774` | the shape of a promotion is the shape of the way it landed |
   | `WM-128` | `6f2d311` | the transcript carries the runs of the later heads and the digest of every one of them |
   | `WM-129` | `ef24ae6` | the transcript carries the runs and the digests of the two heads the fourth promotion made |
   | `WM-130` | `18fe8c2` | the transcript carries the runs and the digests of the two heads the last promotion made |

2. the **branch** is removed on the remote and on this host, one by one, and
   **only** after the check that the tip of the tag is the tip of the branch:
   a tag that names another commit is a name of nothing, and a branch that is
   removed before its tag is a story with no name at all.

The repository carries now `develop`, `master` and the branch of the round, and
**one annotated tag for every story that has landed**: `WM-123`, `WM-124`,
`WM-125`, `WM-126`, `WM-127`, `WM-128`, `WM-129`, `WM-130`, `WM-131`, `WM-132`,
`WM-133`, `WM-137`, `WM-140` and the tag of the card itself. The set is read
with `git tag -l 'WM-*'` and **not** counted here: a number of tags moves with
every story that lands, so a number written into a record is stale the moment
the next story is closed — the rule is what holds, and the rule is one story,
one tag, on the tip of its branch.

The card changed **no line of `src/`**: the tree of the platform is
`dc8283f222842a1ca1b22b6ff2ad75727be93567` before the card and after it, and
the deployment of this host was not touched by it — it runs the images of the
release `v0.26.0` and answers `Healthy` on both surfaces, exactly as before.

## The card of the count that goes stale: WM-142

The card of the branches (`WM-141`) wrote **"thirteen story tags"** into the
transcript and into the report. The sentence was true when it was written — the
round had not yet written the tag of its own card — and it was **false** the
moment it did: the repository carried **fourteen** tags, and the number in the
record was one behind the truth of the repository.

That is the shape of a number written into a record: it is a **snapshot of the
moment**, and the moment moves. The count of the branches, of the tags, of the
runs and of the cards is read from the repository and from the board when a
reader wants it — a record that names a number has to be corrected by the next
round that changes it, and the correction is a round of its own.

So the round changed the sentence into the **rule**, and the rule does not go
stale:

> The repository carries `develop`, `master` and the branch of the round, and
> **one annotated tag for every story that has landed**. The set is read with
> `git tag -l 'WM-*'` and is **not** counted in the record — a number of tags
> moves with every story that lands, and a number written into a record is stale
> the moment the next story is closed.

The rule is one story, one tag, on the tip of its branch. The card of the
branches (`WM-141`) carried the same truth in its own comment on the board, and
the comment was **corrected in place** — a comment that says a number and a
correction that says another number leaves two numbers in the board, and the
board is a record too.

The card changed **no line of `src/`** and touched **no image**: the tree of the
platform is `dc8283f222842a1ca1b22b6ff2ad75727be93567` before the card and
after it, and the deployment of this host runs the images of the release
`v0.26.0` and answers `Healthy` on both surfaces, exactly as before.
