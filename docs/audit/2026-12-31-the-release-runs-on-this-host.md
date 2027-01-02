# The release of the platform runs on the containers of this host — 2026-12-31

## What the round did

The release of the platform of the day (`v0.25.0`) was an **image** in the registry
and nothing else: the images were published and they were proved by the probe of
the workflow, and the stack of **this host** was still running the images of the
**previous** release (`0.24.0`). A release that nothing runs is a tag in a
registry, and the point of an image is that it can be run **somewhere else** —
so this round runs the release on this host and proves it there.

The stack of this host now runs the images of the release of the day, and it runs
them **by their digest**: the digest of the API container is
`sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b` and the
digest of the portal container is
`sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618` — the
digests of the run of the tag `v0.25.0`, unchanged.

The deployment was made with the **files of the repository** and not with a file
of a person: `docker-compose.yml` (the stack), `docker-compose.image.yml` (the
override of the published images, `build: !reset null` and the number of the
release) and `docker-compose.override.yml` (the overlay of the local stack — the
symmetric key of the development mode and the token of the portal). The stack of
the repository is therefore the deployment of the release, and a deployment that
runs the release **pulls** it and builds nothing.

## The failure that the deployment found

The API of the platform was in a **crash loop** before this round — **512**
restarts — and it died at startup on the connection of the sink of the diagnostic
logs:

```console
    Severity: FATAL
    SqlState: 28P01
    MessageText: password authentication failed for user "workflow_manager_logs"
```

The cause was **not** in the platform and **not** in the image: it was in the
**state** of the database of this host. The scripts of the initialisation of the
database run **once**, on the first start of an **empty** volume, and they created
the roles of the split with the passwords of the environment of that day
(`docker/postgres/init/02-create-runtime-roles.sql`). The volume of this host was
created on **2026-12-17**, the password of the role of the logs was **changed** in
`.env` afterwards, and the role kept the password of the day of its creation. The
repository says the rule in one line — **a password that was changed is changed by
the deployment itself** (`ALTER ROLE`) — and the deployment had not changed it.

### The check that was green and was worth nothing

The cause was nearly missed, because the **first** check of the credentials looked
perfect:

```console
$ docker exec -e PGPASSWORD="$DATABASE_LOGS_PASSWORD" workflow-manager-postgres \
    psql -U workflow_manager_logs -d workflow_manager -c "select current_user"
     current_user
----------------------
 workflow_manager_logs
(1 row)
```

That check runs **inside** the container of the database, and the `pg_hba.conf` of
that database **trusts the loopback** — so the password was never asked. The API
connects over the **network** of the stack (`Host=postgres`), and the last line of
the `pg_hba.conf` is the only one that asks the password:

```
host all all all scram-sha-256
```

The check that answers the truth comes from **outside** the container of the
database, and it is the one that failed:

```console
$ PGPASSWORD="$DATABASE_LOGS_PASSWORD" psql -h 127.0.0.1 -p 5432 \
    -U workflow_manager_logs -d workflow_manager -c "select current_user"
psql: error: connection to server at "127.0.0.1", port 5432 failed: FATAL:  password authentication failed for user "workflow_manager_logs"
```

**The rule of the check of a credential of a database is the path it comes from:**
a check over the loopback of the container of the database asks the `trust` lines
of its `pg_hba.conf` and not the password, and a check that asks the `trust` lines
proves **nothing** about the password.

The remedy is the one the repository names: the role was given the password of
`.env` by the owner of the database (`ALTER ROLE … PASSWORD`), and the API of the
platform started.

## The proof of the deployment

| What | How it was asked | What it answered |
|---|---|---|
| the API of the **released** image | `GET http://127.0.0.1:8090/health/ready` | `Healthy` |
| the portal of the **released** image | `GET http://127.0.0.1:8091/health` | `Healthy` |
| the digest of the API container | `docker inspect workflow-manager-api --format '{{.Image}}'` | `sha256:e62e221b…` — the digest of the run of the tag |
| the digest of the portal container | `docker inspect workflow-manager-ui --format '{{.Image}}'` | `sha256:c3102f29…` — the digest of the run of the tag |
| the schema of the platform | the tables of `workflow_mgr` | **67** — the schema of this host, carried by the migrations of the release of the day |
| the migrations of the release | the run of the migrator, **inside the image** | the schema is up and the roles of the split are granted |
| the authorisation of the release | a call with the token of the development mode | `PermissionDenied` — the chain of the authentication and of the authorisation is whole |
| the **trail** of the release | the count of the rows of `workflow_mgr.logs` **that the deployment wrote**, twice | it **grew** — the sink of the logs writes, and it does not write when the credential of its role is broken |

The number of the tables of the schema of **this host** is **67** and the number of
the probe of the release is **61**: the probe starts from an **empty** volume, and
this host carries the tables of the **CMS Phase 1** baseline and the **monthly
partitions** of the trail of the audit. The two numbers are numbers of two
different schemas and neither of them is wrong.

## The second failure the round found: a healthy container with no trail

The deployment of the release was whole on the first day of it, and the **trail**
of the platform was not: the sink of the diagnostic logs had written **nothing**
since the deployment, and the platform looked healthy while it had no trail at all.

The cause was the **credential of the role of the logs** — the remedy of the day had
reached the role of the **runtime** and not the role of the **logs** — and the
platform **started anyway**: the sink opens its connection and reports its own
failure through Serilog's own channel (a line on the error stream of the
container), and nobody reads the error stream of a healthy container.

Two rules came out of it:

- **A healthy container is not proof that the deployment works.** The probe of the
  image answers about the API, and the route of the health check of the API does
  not touch the table of the logs. The API answered `Healthy` for the whole of the
  deployment while its trail was silent.
- **A deployment is proved by the trail** — the count of the rows of
  `workflow_mgr.logs`, twice, and the difference of the two counts. A trail that
  does not grow is a failure that says nothing: the platform is healthy and it has
  no trail.
- **The rows of the deployment prove more than the rows of the table.** The table
  of the logs is **shared** on this host — the test suite of the CMS repository
  writes its own lines into it — so the count of the table grows while the
  deployment writes nothing. The proof counts the rows **the deployment wrote**
  (the lines of its own requests).
- **The trail of a deployment may be broken by the test suite of the
  repository.** A run of the suite changed the password of the **cluster-wide**
  role of the logs and silenced the trail of the running deployment, silently:
  the container stayed `Healthy` and its trail stopped. The card of the fix is
  **`WM-133`**.

The remedy is the one the repository names — the role was given the password of
`.env` by the owner of the database (`ALTER ROLE … PASSWORD`), the check from
**outside** the container of the database turned green over both paths (the
published port and the network of the stack), the API was replaced with the
released image again, and the trail began to grow.

It went **silent again**, and the cause was **in this repository**: the run of the
test suite (`gitwf test`) executes
`ALTER ROLE workflow_manager_logs PASSWORD '…'` in
`tests/WorkflowManager.Infrastructure.Tests/LogsWriterIdentityTests.cs:181` and
never restores the password of the deployment. A role belongs to the **cluster**,
so the suite broke the sink of the logs of the running deployment — at
**20:01:05Z**, five minutes after the container had started. The card of the fix
is **`WM-133`**, and the round did not fix it: a change of the test suite is a
change of the repository, and this round is about the release.

The trail was given its password again and the rows of the deployment began to
grow again — **624 → 628** over six requests of the caller.

Three rules came out of the second silence as well:

- **A healthy container is not proof that the deployment works.**
- **A deployment is proved by the trail**, and by the rows **of the deployment**:
  the table of the logs is shared on this host (the suite of the CMS repository
  writes into it), so the count of the table grows while the deployment writes
  nothing.
- **The trail of a deployment may be broken by the test suite of the repository**,
  and it breaks it **silently**: the container stays healthy and its trail stops.

## The gate of the branch that failed twice

The merge of the round needs the **gate** (`gitwf test`), and the gate **failed
twice** before it passed: **21** failures and then **26**, every one of them in the
project of the tests of the API, and every one of them a **refusal of a permission**
(`403`, `Permission 'Workflow.Correspondence.Create' was denied on Correspondence
'…'`) or a row that the test could not find afterwards. The two runs failed on
**two different sets of tests**, so the failure was the property of the **state**
that the runs measured and not the property of a test.

The state is the **database of the tests of this host** (`workflow_manager_api_test`):
it is **persistent** — it lives in the volume of the database of this host — while
the pipeline of the repository runs against a database that is **made fresh** every
time.

The state **could not be reproduced**: a run of the whole solution afterwards was
green (`465` of the API, `258` of the infrastructure, **0** failures) and the gate
was green as well (`TESTS PASSED`, `codecheck` **0** findings). **The round does
not claim a cause it did not prove.** What the evidence says is this:

- the same commit is **green** in the pipeline of the repository (the run
  `53024472137` on `develop`) and green on this host afterwards;
- the failure was in the **state** that the suite of this host measures and not in
  the **code** of the release — **no line of `src/` changed** in this round;
- the two databases of the tests of this host were **dropped** afterwards, so the
  next run of the suite starts from a fresh database — the state of the pipeline —
  and the database of the **deployment** was not touched (`67` tables, `15` lists,
  `46` entries).

Three rules came out of it:

- **A gate that runs against the database of the host measures the database of the
  host.** A round that runs the gate on this host gives the suite **a database of
  its own** — `WM_TEST_DATABASE=workflow_manager_api_test_<the round>` — so that
  two rounds and two worktrees never empty the tables of one another.
- **The suite of this repository measures a cluster and not a database.** It changes
  the **role** of the cluster (`ALTER ROLE workflow_manager_logs PASSWORD …`), and a
  role belongs to the cluster: a run of the suite against a cluster that a
  deployment also uses **silences the trail of that deployment**, silently. The
  card of the fix is `WM-133`.
- **The trail of a deployment is proved by the rows the deployment wrote** and not by
  the rows of the table: the table of the logs is shared on this host.

## The collision of two runs, and the card that closes it

The **promotion** of the round needs the gate as well, and its gate failed on
**sixteen** tests of the **Infrastructure** project — and only there; the API project
was green in the very same run. The round read the **log of the database** and
proved the cause: the row that the test wrote was **emptied by another run** between
the write and the read, and the empty of the other run is a legitimate write of the
database — so the test failed with `Expected: 1, Actual: 0` and with no error at
all. The whole of the proof is in the transcript of the release, the section *The
gate of the promotion collided with another run of the suite*.

The **Infrastructure** project named its database **in the code**
(`workflow_manager_infrastructure_test`) while the **API** project read the name
from the environment (`WM_TEST_DATABASE`) — so the rule that the section above adds
held for one project and not for the other, and two runs of the suite shared the
tables of one project. The card of the fix is **`WM-134`**.

**The round closed the card.** The **Infrastructure** project reads the name of its
database from the environment now (`WM_INFRA_TEST_DATABASE`), and **both** projects
**create** the database they name — the API project read the name but created the
one of the suite, so a round that named a database of its own found it missing. The
rule has a test of its own in each project (`TestDatabaseNameTests`).

The change is in the **test suite** and not in the service: **no line of `src/`
changed**, so the tree of `src/` of the release is the tree of `src/` of the head
that is promoted, and the image of the release is the image of that code.

Two more rules came out of it:

- **the name of the database of a test project is read from the environment, or it is
  a shared table waiting to be emptied**: the suite empties the tables of the
  platform before every test, so two runs at the same moment empty the tables of one
  another, and the failure is reported by the test and not by the run that caused
  it. A round that runs the gate of this host names **both** databases.
- **two runs of the suite are one run**, and **a run that is stopped leaves its
  sessions behind**: a session of a killed run holds its locks — the advisory lock
  of the migration, the tables of the suite — and the next run waits for them. **One
  gate runs at a time on this host.**

## The limits of this round

- **The gate of the branch failed twice and the state that made it fail was not
  reproduced.** The section above tells the whole of it. A reader who wants to know
  whether the code of the release is sound may ask the **pipeline** (the run
  `53024472137`, green) and the **tree of `src/`** (unchanged by this round) — and
  the reader who wants to know why the gate of this host failed twice has to read
  the state of the database of the tests, which is gone now.

- **No line of `src/` changed.** The cause of the crash loop was in the state of
  the database of this host, and the remedy was an operation of the deployment
  (`ALTER ROLE`). The state of the platform is the state of the release.
- **The stack of the CMS of this host was not touched**, and neither were the
  containers of the AI Manager nor the runner of the pipeline of this repository.
- **A defect of the trail was found by the round and was not fixed by it.** The
  trail of the test database carries the failures of the write of an audit
  record: `AuditEvent.Create` refuses an empty id
  (`src/WorkflowManager.Core/Auditing/AuditEvent.cs:54`), and the requests that
  touch no resource of their own name one (`SweepOcrJobs`, `CreateOcrJob`,
  `IngestOcrIndex`, `AiRuns`). The record of such a request is therefore never
  written, and the answer of the request stands — the request succeeds and the
  trail says nothing about it. The run of the suite of the night of the round
  left **57** of those failures in the trail of the test database, between
  `00:09:06` and `00:35:59` — one per request that named no resource. The round
  wrote it down and left it alone: the fix is the card **`WM-132`**, and a story
  that changes the platform is not this one. The card is **Verified** now — the
  rule is in the **domain** (`AuditEvent.NoResourceOfItsOwn`), so a record that
  names no resource still exists, and the four requests name the collection they
  really mean.
- **The deployment of this host is a deployment of a development stack**: it runs
  the mode of the development of the platform, because this host has no identity
  provider. The release image refuses a symmetric key outside that mode, and a
  deployment with an identity provider names its authority and its audience in the
  environment and drops the overlay of the local stack.
- **The number of the release is the name of the images, and the digest is their
  address.** A deployment that wants a fixed address pins the digest
  (`WORKFLOW_MANAGER_IMAGE=ghcr.io/mamed/workflow-manager@sha256:…`), and the
  number of the release answers the digest of the **last** push under that name.
- **A volume of a database carries the state of the day it was made.** A password
  that is changed afterwards is changed by the deployment itself, and a
  deployment that cannot change it starts from an empty volume
  (`docker compose down -v`).

## The state of the board

The issue of the round is **WM-131**, and the branch was `feature/WM-131`. **No**
pull request of the round carried a line of the **platform**: the tree of
`src/` is the tree of the release commit before the round and after it, and
what the pull requests carried is the **documentation** of the round and
**three fixes of the test suite** — `WM-134` in **#258**, and `WM-135` and
`WM-136` in **#262**. The pull requests that carried the **documentation** into
`develop` are **#257**, **#258**, **#260**, **#262**, **#264**, **#266**,
**#268**, **#270** and **#272**, and the pull requests that promoted them into
`master` are **#259** (a **squash**), **#261**, **#263** (a **squash**),
**#265**, **#267** (a **squash**), **#269**, **#271** (a **squash**) and
**#273**. The list one by one, with the shape of every one of them, is in the
transcript of the round, in the section *The pull requests of the round, named
one by one*. The content of `master` and of `develop` is **the same**. The
transcript of the round is
`docs/evidence/2026-12-31-the-release-on-this-host.md`, and the report of the round
that made the release an image is
`docs/audit/2026-12-31-the-release-of-the-platform-is-an-image.md`.

The **tree** of `src/` was **`3790dff7480bf8b0f43234afa068833ee5a1161a`** on
`master`, on `develop` and on the head of the story when this round was written,
and it **moves** with the card **`WM-132`** and with the card **`WM-124`**: those
cards are changes of the
**platform** and not of the test suite, and the tree of `src/` they carry is
**`dc8283f222842a1ca1b22b6ff2ad75727be93567`**. The image
`ghcr.io/mamed/workflow-manager:0.25.0` that the host ran when this round was
written is the image of the **release**, and a release is not the go/no-go of a
change: the change is proved by the gate, and the deployment of the host is
proved by its own trail. **The host runs the image `0.26.0` now** — the card
`WM-140` moved the stack of this host onto the release of the day, and the
digests of the two containers are the digests of the registry (the bullet of
`WM-140` below).

The round left **six** cards behind. **All of them are closed** — three by the
round itself, one (`WM-133`) by the round that carried the fix of the
credential of the role of the logs, one (`WM-132`) by the round that carried
the rule of the record that names no resource, and one (`WM-124`) by the round
that carried the rule of the table that two services created. A **seventh** card
(`WM-140`) is the release of the platform as the image `0.26.0` and the move of
the deployment of this host onto it:

- **`WM-132`** — the audit record of a request that names no resource of its own is
  lost (`AuditEvent.Create` refuses an empty id, and the requests that touch no
  resource of their own name one). **Closed by the round that carried the fix**:
  the rule is in the **domain** (`AuditEvent.NoResourceOfItsOwn`, `__no_resource__`,
  beside `AuditEvent.UnassignedTenant`), so a record that names no resource still
  exists, and the four requests that touch no resource of their own name the
  collection they really mean (`ocr-jobs`, `ocr-index`, `ai-runs`). Three tests
  hold it: the domain (a record with an empty id carries the placeholder), the
  API (a list of the runs of the AI leaves a record that names the collection),
  and the **architecture** (every request of the application layer names a
  resource — the collection it belongs to, or the one the caller hands it). The
  rule was proved by breaking it: the resource id of `ListAiRunsRequest` was set
  back to `string.Empty` and the rule failed with `ListAiRunsRequest` in the
  list. This card is a change of the **platform**, so the tree of `src/` moved
  with it. The card is **Verified**.
- **`WM-133`** — the test suite of this repository changes the password of the
  **cluster-wide** role of the logs and breaks every deployment that shares the
  cluster. **Closed by the round**: the identity of the writer of the logs is
  proved with a **change of role** (`SET ROLE "workflow_manager_logs"` on the
  connection of the owner of the database) and not with a password, so the rights
  the test runs under are the rights of the role — the write and the read of a
  line of the trail succeed and the change of a line is refused with `42501` —
  and the credential of the role is never touched. A third test reads the
  credential of the role before the exercise and after it and says that the two
  are the same, and a rule of the **architecture** (`SharedRoleCredentialTests`)
  refuses a source of the suite that changes the password of a role. The change
  is in the **test suite** and not in the service, so no line of `src/` moved.
  The card is **Verified**.
- **`WM-134`** — the **Infrastructure** project of the test suite named its own
  database in the code and did not read the name from the environment, so two runs
  of the suite that are alive at the same moment empty the tables of one another.
  The gate of the promotion of this round failed on sixteen tests of that project for
  that reason, and the same project was green when it ran alone. **Closed by the
  round**: the project reads `WM_INFRA_TEST_DATABASE` now, both projects create the
  database they name, and the rule has a test of its own in each project. The card is
  **Verified**.
- **`WM-135`** — the test of the **traceparent** of the API collects the trace ids
  that the platform served in a list that the callback `ActivityStopped` appends to
  from the thread of the platform, and it read the list **outside** the lock: the
  assertion enumerated a list that was being changed, and the gate of the merge of
  the documentation of this round failed with `Collection was modified; enumeration
  operation may not execute`. **Closed by the round**: both tests of the file read
  the list under the same lock the callback writes it under, the twelve runs of the
  two tests in a row are green, and the change is in the **test suite** and not in
  the service. The card is **Verified**.
- **`WM-136`** — the wait of the driver of the test suite for a statement is the
  default one (**thirty seconds**), and the suite empties the tables of the platform
  before every test — thirty-five tables with their cascades. The gate of the merge
  of the documentation failed on that emptying with `Npgsql: Exception while reading
  from stream` and `System.TimeoutException: Timeout during reading attempt`, while
  the machine was loaded (the load average of the host was above **29** on 32 cores);
  the same statement takes **1.2 s** on a quiet machine, and the two tests that
  failed passed in **4 s** when they ran alone. **Closed by the round**: the two test
  projects give their statements a wait of **180 seconds** through the connection
  string of the test database, and the change is in the **test suite** and not in
  the service. The card is **Verified**.
- **`WM-124`** — the table `workflow_mgr.export_jobs` is created by the **platform**
  (`20261229234754_AddExportJobs`, released in `v0.24.0`) **and** by the **CMS**
  (`20261230083528_AddExportJobs`, released in `v1.2.2`), with **two different
  shapes**, and the two services write into **one** database: whichever migrator
  ran second died with `42P07`, and there was **no order** in which both
  succeeded. **The platform's half is closed by the round**: the published list
  (`docs/platform-tables.json`) named `export_jobs` in **both** `tables` and
  `cmsTables`, and the list is the contract the other service checks against —
  a name in both lists says nothing about who owns it. The name leaves
  `cmsTables` (it is a table of **Platform 1**: the export of a correspondence is
  the work of the platform, §1.2, and the export of a box is a table of the CMS
  with a name of its own), the rule of the two lists is written down in the file
  itself, and the shape of the platform's table is pinned by a test (the columns
  of §1.2 are there and the columns of the export of a box are not). The guard
  was proved by **breaking** it: the name was put back into `cmsTables` and the
  test failed with `Assert.DoesNotContain() Failure: Item found in collection`.
  The **other** half is the CMS's own and it is done there (`caller_export_jobs`,
  and the migration that tells the two tables apart by `Scope` against
  `CorrespondenceId`); what the CMS still owes the platform is the re-vendor of
  the list and `export_jobs` leaving `CmsTableNames.Owned` (the card
  `CMS-137`). This card is a change of the **platform**, so the tree of `src/`
  moved with it. The card is **Verified**.
- **`WM-140`** — the release of the platform of the day was a **tag** and a pair of
  images in a registry, and the stack of this host was still running the images of
  the **previous** release. **Closed by the round**: the release is named by the
  annotated tag **`v0.26.0`** on the head of `master`
  (`2ee4c96ba8d9eaac1f60489810158cb668e542d6`, the pull request **#283**; the
  pull requests that carried the card are **#282** and **#284**, and the
  promotions of the round are **#283** and **#285** — the truth about them is
  read from the board), the
  images of the release are the ones the workflow of the publish published under
  the number of the release, and the deployment of this host **runs** them now:
  the API container is `sha256:b4ee7b5686df11dd404a6d8e4278114d2b2b034a18efbae7fcb9b7aa112456eb`
  and the portal container is
  `sha256:9ea220eb42cb7e1b0cb188f4a705d611376c57c15e2fdc8e7d326aca596d964c` —
  the digests of the registry, unchanged. The card is a change of the
  **deployment** and not of the platform: the tree of `src/` does **not** move
  (`dc8283f222842a1ca1b22b6ff2ad75727be93567` on `develop` and on `master` before
  the card and after it), and what the card carries is the **name of the image**
  that the stack of this host runs — the three defaults of
  `docker-compose.image.yml` name `0.26.0` now. The deployment is proved by its
  **own trail** (the rows it wrote grew from **7735** to **7919**), by the
  **digest of the running container** against the digest of the registry, and by
  the health of the two surfaces (`/health/ready` → `Healthy` on `8090`,
  `/health` → `Healthy` on `8091`). Two failures of the way are written down in
  the transcript and not smoothed away: the probe of the publish run of the
  previous head of `master` (`53141597520`) died on a **network** timeout while
  it pulled the image of the portal by its digest (the job was re-run and it went
  green), and the **runner of the house was offline** for about twenty minutes
  (its container was gone, so the runs of the new heads stood in `queued` — a
  queued run is not a failed run). The card is **Verified**.
- **`WM-141`** — the release was cut and the deployment of this host runs it, and
  the repository still carried **seven branches of stories that were already
  landed** (`feature/WM-123`, `feature/WM-125` … `feature/WM-130`): the tip of
  each was already an ancestor of **both** `develop` and `master`, and none of
  them carried the tag of its card — the rule that a story ends as an annotated
  tag on the tip of its branch was adopted with `WM-124`, and these seven were
  left behind by it. **Closed by the round**: each of them now carries an
  **annotated tag** named after its card, on the tip of its own branch
  (`WM-123` on `7f60224`, `WM-125` on `2bf10fb`, `WM-126` on `e710b91`,
  `WM-127` on `2668774`, `WM-128` on `6f2d311`, `WM-129` on `ef24ae6`, `WM-130`
  on `18fe8c2`), and the branch is deleted on the remote and on this host — the
  tag is written **first** and the tip of the tag is **the tip of the branch**,
  because a tag that names another commit is a name of nothing. The repository
  carries now `develop`, `master` and the branch of the round, and **one
  annotated tag for every story that has landed** — the set is read with
  `git tag -l 'WM-*'` and is **not** counted here, because a number of tags
  moves with every story that lands and a number written into a record is stale
  the moment the next story is closed. The card changed **no line of `src/`** (the tree of the platform
  is `dc8283f222842a1ca1b22b6ff2ad75727be93567` before and after) and did not
  touch the deployment of this host: it runs the images of the release `v0.26.0`
  and answers `Healthy` on both surfaces, exactly as before.
- **`WM-142`** — the card of the branches wrote **"thirteen story tags"** into the
  transcript and into the report, and the sentence was **one behind the truth**
  the moment the round wrote the tag of its own card: a number written into a
  record is a **snapshot of the moment**, and the moment moves. **Closed by the
  round**: the sentence was changed into the **rule** — *one annotated tag for
  every story that has landed*, the set read with `git tag -l 'WM-*'` and **not
  counted in the record** — and the comment of `WM-141` on the board was
  **corrected in place**, because a comment that says a number and a correction
  that says another number leave two numbers in the board. The card changed
  **no line of `src/`** and touched **no image**: the tree of the platform is
  `dc8283f222842a1ca1b22b6ff2ad75727be93567` before and after, and the
  deployment of this host runs the images of the release `v0.26.0` and answers
  `Healthy` on both surfaces, exactly as before.
