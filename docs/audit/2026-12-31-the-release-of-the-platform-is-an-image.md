# The release of the platform is an image — 2026-12-31

## What was missing

A release of this platform was a **tag**: an annotated tag `v<major>.<minor>[.<patch>]`
on the release commit of `master`. The tag names a release in the history of the
repository, and the tag does not travel — a deployment that wants the release of
the day has to build it from the tree, and a tree that a deployment builds is a
tree that the deployment owns.

The repository carried the two `Dockerfile`s of the platform since the containerization
of Phase 8, and **no** workflow that published an image. The images of the release of
the day existed only in the registry of the owner of the repository because a person
pushed them by hand.

## What was added

- **`.github/workflows/publish.yml`** — the workflow of the publish. Two jobs, and the
  order of them is the order of the proof:
  1. **publish** — the **two** images of the platform are built and pushed to the
     registry of the owner of the repository (GHCR). A pull request pushes nothing:
     the image of a pull request is not a release, and a registry that holds it may
     be mistaken for one.
  2. **probe** — the images that were **pushed** are pulled again **by their digest**
     and answered against a live PostgreSQL. A job that probes the images it built
     itself proves that a build works; a job that probes the images the **registry**
     holds proves that the registry holds them.
- **`docker-compose.image.yml`** — the override for a deployment that runs the
  **published** images. The three programs of the stack that carry the application
  (the run that brings the schema up, the API and the portal) name the images of the
  registry and build nothing (`build: !reset null`): without the reset, compose would
  build the image from the source and tag it under the name of the published image, and
  the image that runs would not be the image that was published.
- **`tests/WorkflowManager.ArchTests/ReleaseImageContractTests.cs`** — the rule of the
  **files** of the release: the names of the images, the runner that builds them, the
  name of a release and the fact that the override runs what the workflow publishes.
  Two files that name two different images are two files that describe two releases,
  and the one of them that is wrong is the one a deployment reads.

## The names

- `sha-<commit>` — the image of **one** commit, always published. It is the name of a
  tree, and it never moves.
- The **number** of the release (`<major>.<minor>[.<patch>]`) — the image of the
  **release**, published only for a commit that carries a release tag. The tag of a
  release of this platform is `v<major>.<minor>[.<patch>]` and the image of that release
  carries the number alone: the tag names the release in the history of the repository,
  and the number names the image of it in the registry. The tree of the platform carries
  no version string of its own — there is no `<Version>` in any `*.csproj` of this
  repository — so the number of the release is read from the **tag**, and the two
  cannot drift apart.

## The package of the registry has to be the worker's own

The token of the workflow is the token of the **repository**, and it may write a
package that the **workflow itself created**. The two packages of the platform
(`ghcr.io/mamed/workflow-manager` and `ghcr.io/mamed/workflow-manager-ui`) were
created by the **hand** of the owner — the images of the release of the day were
pushed by a personal token and not by a workflow — and the push of the workflow
was refused:

```console
ERROR: failed to push ghcr.io/mamed/workflow-manager:sha-0dc12984b9fd2f760f4bef263e53eb36b9ebd0ef: denied: permission_denied: read_package
```

The refusal names `read_package`: the token of the workflow may not **read** the
package of the owner, and a token that may not read a package may not push into
it. The package of the AI Manager (`ghcr.io/mamed/ai-manager`) carries the same
token and no refusal, and the difference is measured and simple: **the workflow
created it** (2026-12-31T07:19:42Z), while the two packages of the platform were
created by a **personal token** (2026-12-31T07:54:38Z).

Two things were tried before the cause was measured, and both are written down
here, because a reader of this report should not repeat them:

- **the link of the source** — an image that carries the label
  `org.opencontainers.image.source` links its package to the repository the
  label names. The two packages were linked that way (by hand, with the token of
  the owner), the registry answered `repository: mamed/WorkflowManagerService` for
  both of them, and the push of the workflow was **still** refused
  (`denied: permission_denied: read_package` — the run of `develop` of
  2026-12-31 at 09:42Z). A link that names the repository is not a grant of the
  token.
- **the API of the registry** — the endpoint that grants a repository access to a
  package (`PUT /user/packages/container/{package}/repositories/{repository_id}`)
  exists **for organizations only**. For a personal account every variant of it
  answers **404** (`/user/…`, `/users/mamed/…`, `/orgs/mamed/…` and the
  `actions/repositories` variant). The grant of the **UI** ("Manage Actions
  access") is the only route of a personal account.

The remedy that GitHub itself documents is the one that was applied: **the
manually-pushed package is deleted, and the first successful workflow run
creates it, which links it automatically.** The images of the release of the day
were not lost by it — they were copied into holding packages with their digests
**unchanged** (`ghcr.io/mamed/wm-hold-api:0.24.0` →
`sha256:d7f9f755dddd67184c1d45205e59819bc2464c560d4eef937bb96696e34c98ac`,
`ghcr.io/mamed/wm-hold-ui:0.24.0` →
`sha256:ee44423aab74e8dafc19736efbe8336991a0229d8840d8b1ec7bb5b9f0b8950e`),
and they were restored into the packages of the platform under the **same
digests** afterwards. The packages that the workflow created are **new** packages
(`18575893` and `18575906`, created 2026-12-31T10:01:31Z and 10:01:59Z) and they
are linked to `mamed/WorkflowManagerService` by the registry itself.

The rule is the rule of the whole of this repository: **the thing that publishes
a release is the thing that owns the name of it.** A package that a person pushed
by hand is a package of a person, and the release of the platform is published by
the workflow, so the package of the platform is published by the workflow too.

## The probe found a defect of the workflow that wrote it

The first run of the publish that the workflow's own token carried pushed the
two images and **failed in the probe**, and the probe found it:

```console
docker: 'docker run' requires at least 1 argument
```

The cause was in the workflow and not in the images. The comment that explains
the identity provider of the probe stood **inside** a command that was continued
with a backslash, and a `#` that follows a line continuation is a comment of the
**whole** command: it swallowed the name of the image, and `docker run` was left
with the options of the environment and with no image at all. The comment now
stands **above** the command, and the probe of the run after the fix named the
image of the registry with its digest:
`ghcr.io/mamed/workflow-manager@sha256:e6bf15547ffda252e38cc1bde614a7ac19f5e9bfa7da062457a79def78f080f8`.


## The guard of the probe
The probe runs the **migrations of the image inside the image**: a schema that the
image cannot migrate is a schema that the image cannot use. The roles of the database
are **not** in the image — they belong to the deployment that owns the database — so
the probe applies the scripts of the roles of the repository (`docker/postgres/init/`)
before the run of the image.

The API and the portal are asked **without a token**: the probe asks the platform
whether it is *ready* and the portal whether it is *alive*. Both refuse to start
outside the development mode without an identity provider, and the symmetric key of
the development mode is refused there too, so the probe names an authority that
answers nothing and turns the metadata of it off (`RequireHttpsMetadata=false`).

## The release of the day

The tag `v0.25.0` was cut on the release commit of `master`
(`60baa1ab8cce82910774870e5010452e6551bf42`, the merge of `develop` into `master`
through the pull request **#243**), and the push of the tag is the run
`52951632904` — the run that publishes the **number** of the release beside the
name of the commit:

```console
the image of the API is ghcr.io/mamed/workflow-manager:sha-60baa1ab8cce82910774870e5010452e6551bf42,ghcr.io/mamed/workflow-manager:0.25.0
the digest of the API is sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
the image of the portal is ghcr.io/mamed/workflow-manager-ui:sha-60baa1ab8cce82910774870e5010452e6551bf42,ghcr.io/mamed/workflow-manager-ui:0.25.0
the digest of the portal is sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618
```

The **first** attempt of that run failed — and it failed in the **probe**, after
the publish had already succeeded — because the network of the runner reached
the registry no more:

```console
Error response from daemon: Get "https://ghcr.io/v2/mamed/workflow-manager/manifests/sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b": Get "https://ghcr.io/token?account=mamed&scope=repository%3Amamed%2Fworkflow-manager%3Apull&service=ghcr.io": context deadline exceeded
```

The push of `master` that carried the same commit failed the same way, and it
failed in the **same** place — the network of the runner and not the code:

```console
Error response from daemon: Get "https://ghcr.io/v2/mamed/workflow-manager/manifests/sha256:bdae3e494721a0accb6d6e340e469df125854e87e1aa8e3fb763b44651d21b19": dial tcp 20.233.83.147:443: i/o timeout
```

The route of the runner to the registry failed **four** times before it
answered, and the registry itself was never at fault: the runner reaches
`ghcr.io` in a third of a second when the route holds.

```console
$ docker exec workflow-manager-ci-runner sh -c 'curl -s -o /dev/null -w "http=%{http_code} t=%{time_total}s ip=%{remote_ip}\n" --max-time 20 https://ghcr.io/v2/'
http=401 t=0.352299s ip=20.233.83.147
http=401 t=0.362321s ip=20.233.83.147
http=401 t=0.314041s ip=20.233.83.147
```

A **transient** failure of the network is not a defect of the images and not a
defect of the workflow, and the remedy of a transient failure is to run the
step again: the failed job was re-run (`gh run rerun <run> --failed`), the
publish was **not** repeated, and the probe of the run of the tag pulled the
**same** two digests and answered. The run `52951632904` is **success** and the
two jobs of it are green. What the probe said:

```console
the tables of the platform: 61
the API of the image is ready: Healthy
the portal of the image is alive: Healthy
```

The run of the push of `master` (`52951579015`) took **four** re-runs of the
probe before the route held, and it is **success** as well.

The two names of the release answer the **same** digest in the registry — the
digest is the address of the image, and the number of the release and the name
of the commit are two names of one image:

```console
$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager:0.25.0
Name:      ghcr.io/mamed/workflow-manager:0.25.0
Digest:    sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b

$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager:sha-60baa1ab8cce82910774870e5010452e6551bf42
Name:      ghcr.io/mamed/workflow-manager:sha-60baa1ab8cce82910774870e5010452e6551bf42
Digest:    sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b

$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager-ui:0.25.0
Name:      ghcr.io/mamed/workflow-manager-ui:0.25.0
Digest:    sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618

$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager-ui:sha-60baa1ab8cce82910774870e5010452e6551bf42
Name:      ghcr.io/mamed/workflow-manager-ui:sha-60baa1ab8cce82910774870e5010452e6551bf42
Digest:    sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618
```

## The name of a commit is not the address of an image

The push of `master` and the push of the tag carried the **same** commit
(`60baa1ab8cce82910774870e5010452e6551bf42`), and the two runs built it **twice** —
and the two builds are **not** the same image:

```console
=== the push of master (52951579015) ===
the image of the API is ghcr.io/mamed/workflow-manager:sha-60baa1ab8cce82910774870e5010452e6551bf42
the digest of the API is sha256:bdae3e494721a0accb6d6e340e469df125854e87e1aa8e3fb763b44651d21b19
the digest of the portal is sha256:779420353b6d917d70c6deeded152c01a3ee29e8f726e3cb25387689b181fae3

=== the push of the tag (52951632904) ===
the image of the API is ghcr.io/mamed/workflow-manager:sha-60baa1ab8cce82910774870e5010452e6551bf42,ghcr.io/mamed/workflow-manager:0.25.0
the digest of the API is sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
the digest of the portal is sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618
```

The two runs pushed the **same** name — `sha-60baa1ab…` — and the second run
moved it. The registry holds the digest of the **last** push under a name, and
the name of a commit is not the address of an image: the **digest** is.

This is why the probe pulls the images **by their digest** and not by their
name, and why the images of the release are named in the release by their
digest. It is also why the run of the tag is the run of the **release**: the
number of the release (`0.25.0`) is published by the run of the tag alone, and
it points at the image that the tag run built and that the tag run proved.

**A build of this repository is not reproducible byte for byte** — the layers
carry the time of the build — so two builds of one commit are two images. The
rule of the names stays as it is (`sha-<commit>` names a commit, the number of
the release names a release), and the **digest** is the only address of an
image that a deployment may pin.

## The promotions that carried the records

The record of the release is a **document**, and it reached `master` after the
release itself — **four times** so far, and the promotions did not land in the
same shape. The list grows with every promotion that follows, and the shape of
the next one is whatever its way it landed makes it: what holds in every one of
them is the **content**, and not the graph.

The **first** promotion of the record is the pull request **#245**, and it
landed as a **squash** — the head of `master` became **`84d8b5b`**
(*`Release develop into master (#245)`*). The suite ran before the merge, and
it was green: **1494** tests, **0** failures — `Client.Contracts` **34**,
`Core` **293**, `Application` **357**, `Infrastructure` **258**, `Service.Api`
**465**, `ArchTests` **30**, `UI.Web` **57** — and `codecheck` answered **0
findings**.

The **second** promotion of the record is the pull request **#247**, and it
landed as a **merge commit** (`9f03c34`, *`Merge develop into master`*) —
because **GitHub refused the squash**:

```console
https://github.com/mamed/WorkflowManagerService/pull/247
warn   : the pull request could not be merged (GraphQL: Pull Request has merge conflicts (mergePullRequest)); merging locally.
warn   : the release merge conflicted in 2 file(s); the release takes the content of develop.
```

The reason of the conflict is the squash of the round before it: the release
branch carried the same content under **other hashes**, so the merge of
`develop` into `master` conflicted **with itself**, and the fallback of the
promotion took the side of `develop` and committed the merge.

The **third** promotion of the record is the pull request **#249**, and it
landed as a **squash** again — the head of `master` became **`f91de02`**
(*`WM-127: the shape of a promotion is the shape of the way it landed - the
content is what holds (#249)`*) — and **`develop` was not its ancestor** again.

The **fourth** promotion of the record is the pull request **#252**, and it
landed as a **merge commit** again (`1ebab14`, *`Merge develop into master`*) —
because **GitHub refused the squash** once more, and the merge conflicted with
itself for the same reason as the second promotion:

```console
https://github.com/mamed/WorkflowManagerService/pull/252
warn   : the pull request could not be merged (GraphQL: Pull Request has merge conflicts (mergePullRequest)); merging locally.
warn   : the release merge conflicted in 2 file(s); the release takes the content of develop.
```

So **`develop` was an ancestor of `master`** again, and the two trees answered
the **same** value — `90b7b26f2d20ac0c7ecdd077e62a208658459fca`. The tree of
`src/` was the same in the release and in the new head of `master`:
`3790dff7480bf8b0f43234afa068833ee5a1161a`.

| | the release of the day | the first promotion | the second promotion | the third promotion | the fourth promotion |
|---|---|---|---|---|---|
| the pull request | **#243** | **#245** | **#247** | **#249** | **#252** |
| the shape | a **merge** commit | a **squash** | a **merge** commit (the fallback) | a **squash** | a **merge** commit (the fallback) |
| the head of `master` | `60baa1a` | `84d8b5b` | `9f03c34` | `f91de02` | `1ebab14` |
| `develop` is an ancestor of `master` | **yes** | **no** | **yes** | **no** | **yes** |
| the tree of `master` | `f090547e3ea596d1c33e133663045c31edb22c9a` | `9fb2f4a1227c5e62a1b1a3339e949dfe2b5b3e03` | `6d04da9f66e8969da0065e8cba308f98087977c4` | `ecbf8bc37d1538ff0c763801f2a0831282110fba` | `90b7b26f2d20ac0c7ecdd077e62a208658459fca` |
| the tree of `develop` | `f090547e3ea596d1c33e133663045c31edb22c9a` | `9fb2f4a1227c5e62a1b1a3339e949dfe2b5b3e03` | `6d04da9f66e8969da0065e8cba308f98087977c4` | `ecbf8bc37d1538ff0c763801f2a0831282110fba` | `90b7b26f2d20ac0c7ecdd077e62a208658459fca` |

**The shape of a promotion is not the shape of a release, and a promotion has
no one shape — it has the shape of the way it landed.** What holds in every one
of them is the **content**, not the graph: the tree of `master` and the tree of
`develop` answer the **same** value, and the **tree of `src/`** is the same in
the release and in the head of `master` —
**`3790dff7480bf8b0f43234afa068833ee5a1161a`** in both. The **platform** of the
release of the day is therefore the platform of the head of `master`: the
rounds that wrote the records changed **no** line of the service.

A reader who wants to know whether the content of `develop` reached `master`
asks the **trees** and not the graph: a squash breaks the graph and keeps the
content. The tag `v0.25.0` still names the release commit `60baa1a`, and the
number `0.25.0` still names the image that the run of the tag built and that
the run of the tag proved.

## The runs of the later heads

Every head that the rounds after the release of the day carried has **its own**
runs and **its own** images: a name of a commit is not the address of an image,
and a number of a run is not the number of a release. Every one of those heads
published the two images under its **own** name and **proved** them with the
probe that pulls them back by their digest, and the transcript carries the runs
and the digests (`docs/evidence/2026-12-31-the-publish-run.md`, the section
**The runs of the later heads**).

The **number** of the release did not move: the later heads published under
their own names, and `0.25.0` still answers the digests of the run of the tag
(`sha256:e62e221b…` for the API and `sha256:c3102f29…` for the portal). The
release of the day is still the release.

## The limits of this round

- **The package is private.** The images are published and they are provable, and they
  are not public: the repository is private and the package inherits that. A public
  release would need a public package, and that is a decision of the owner of the
  repository.
- **The publish of the number of the release comes from a commit that carries the
  tag alone.** A push to `develop` or to `master` publishes the image of the commit
  (`sha-<commit>`), and a pull request publishes **nothing**.
- **A build of this repository is not reproducible byte for byte**, so two builds of
  one commit are two images, and the registry holds the digest of the **last** push
  under a name. The **digest** is the only address of an image that a deployment may
  pin — the `docker-compose.image.yml` override names the images by their **tag**,
  and a deployment that wants a fixed address has to pin the digest.
- **The image carries the platform and not the programs of the repository.** The
  scripts of the roles of the database are **not** in the image: the job of the probe
  checks them out and runs them, and the images answer over the loopback of the runner.
- **The verdict of the 24-hour run of the plan is untouched.** This round changed no
  line of `src/`, so the state of the platform is the state of the release.

## The state of the board

The issue of the round is **WM-123**, and the branch is `feature/WM-123` (the
pull request **#242**). The round of the **release** — the tag, the promotion to
`master`, the images of the release and the probe of them — is the issue
**WM-125**, and the branch is `feature/WM-125` (the pull request **#244**, and
the promotion **#245**). The round that carried the first record into `master`
is **WM-126** (the pull request **#246**, and the promotion **#247**), and the
round that named the **shape** of a promotion is **WM-127** (the pull request
**#248**, and the promotion **#249**). The round that carried the **runs of the
later heads** into the transcript is **WM-128** (the pull request **#251**, and
the promotion **#252**), and the round that carried the **fourth** shape of a
promotion — and the rule that a promotion needs no record of its own to hold
the content — is **WM-129** (the pull request **#253**, and the promotion
**#254**). The round that carried the **runs and the digests** of the two
heads that the last promotion made into the transcript is **WM-130**. The round
that **ran** the release on the containers of this host is **WM-131** (the
transcript `docs/evidence/2026-12-31-the-release-on-this-host.md`, the report
`docs/audit/2026-12-31-the-release-runs-on-this-host.md`). Every
issue of the round is
**merged**, and every issue of the round is **verified**.
