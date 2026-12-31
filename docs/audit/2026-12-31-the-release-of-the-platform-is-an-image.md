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

## The package has to be linked to the repository

The token of the workflow is the token of the **repository**, and it may write a
package that the repository **owns**. The two packages of the platform
(`ghcr.io/mamed/workflow-manager` and `ghcr.io/mamed/workflow-manager-ui`) were
created by the **hand** of the owner — the images of the release of the day were
pushed by a personal token and not by a workflow — and a package that was created
by another token is **not** a package of the repository until it is **linked** to
it. The push of the workflow was refused with it:

```console
ERROR: failed to push ghcr.io/mamed/workflow-manager:sha-0dc12984b9fd2f760f4bef263e53eb36b9ebd0ef: denied: permission_denied: read_package
```

The link is made by the registry itself: an image that carries the label
`org.opencontainers.image.source` and is pushed into the package links the
package to the repository that the label names. The workflow **carries that
label** in every image it publishes (`org.opencontainers.image.source`), so the
package of a repository that is published by the workflow for the **first** time
is linked to it from the first push.

The two packages of the platform were linked by hand — with the label of the
source, pushed by the token of the owner — and the run of `develop` that followed
published into them.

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
