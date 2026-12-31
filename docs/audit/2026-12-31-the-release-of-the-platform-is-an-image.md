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

## The limits of this round

- **The package is private.** The images are published and they are provable, and they
  are not public: the repository is private and the package inherits that. A public
  release would need a public package, and that is a decision of the owner of the
  repository.
- **The publish of the number of the release comes from a commit that carries the
  tag alone.** A push to `develop` or to `master` publishes the image of the commit
  (`sha-<commit>`), and a pull request publishes **nothing**.
- **The image carries the platform and not the programs of the repository.** The
  scripts of the roles of the database are **not** in the image: the job of the probe
  checks them out and runs them, and the images answer over the loopback of the runner.
- **The verdict of the 24-hour run of the plan is untouched.** This round changed no
  line of `src/`, so the state of the platform is the state of the release.

## The state of the board

The issue of the round is **WM-123**, and the branch is `feature/WM-123`.
