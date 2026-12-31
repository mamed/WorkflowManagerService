# The publish of the images of the platform — 2026-12-31

The transcript of the runs that published the two images of the platform, and of
the runs that proved them. The runs are in the order they happened, and the
failures are in it: a failure that is not in the transcript is a failure that a
reader cannot learn from.

## The runs

| Run | Trigger | Head | Publish | Probe |
|---|---|---|---|---|
| `52933649669` | `pull_request` (`feature/WM-123`) | `a8d0d9a` | success (a pull request publishes nothing) | — |
| `52933655606` | `push` (`develop`) | `0dc1298` | **failure** | — |
| `52939964059` | `pull_request` (`feature/WM-123`) | `4e3d0ff` | success | — |
| `52939970156` | `push` (`develop`) | `baeb589` | **failure** | — |
| `52943304747` | `workflow_dispatch` (`develop`) | `baeb589` | **failure** | — |
| `52943936169` | `workflow_dispatch` (`develop`) | `baeb589` | **success** | **failure** (the comment that swallowed the image) |
| `52946236584` | `push` (`develop`) | `7218f7b` | **success** | **success** |
| `52946236612` | `push` (`develop`, the build) | `7218f7b` | success | — |
| `52949145264` | `workflow_dispatch` (`develop`) | `7218f7b` | **success** | **success** |
| `52951579015` | `push` (`master`) | `60baa1a` | **success** | **failure** ×4 (the network of the runner), then **success** |
| `52951579376` | `push` (`master`, the build) | `60baa1a` | success | — |
| `52951632904` | `push` (the tag `v0.25.0`) | `60baa1a` | **success** | **failure** (the network of the runner), then **success** after the re-run of the failed job |

The two failures of the probe of the run of the tag and of the run of `master`
are the **same** failure and they are written down in the section of the
release of the day below: the network of the runner reached the registry no
more, and the step was run again.

## The first refusal: the package of another token

Every publish of the first three runs that published at all ended in the same
line (the two runs of the pull request published nothing, and a pull request
publishes nothing):

```console
the published images	the image of the API	2026-12-31T09:42:00.2700800Z #16 ERROR: failed to push ghcr.io/mamed/workflow-manager:sha-baeb5893f85f7ecc928fb57b3e222b45c07c591a: denied: permission_denied: read_package
the published images	the image of the API	2026-12-31T09:42:00.2781051Z ERROR: failed to build: failed to solve: failed to push ghcr.io/mamed/workflow-manager:sha-baeb5893f85f7ecc928fb57b3e222b45c07c591a: denied: permission_denied: read_package
```

The refusal names `read_package`. The measure of the cause:

| Package | Created | By | Push of the workflow |
|---|---|---|---|
| `ghcr.io/mamed/ai-manager` | 2026-12-31T07:19:42Z | **the workflow** | accepted |
| `ghcr.io/mamed/workflow-manager` | 2026-12-31T07:54:38Z | **a personal token** | refused (`read_package`) |
| `ghcr.io/mamed/workflow-manager-ui` | 2026-12-31T07:54:38Z | **a personal token** | refused (`read_package`) |

The link of the source was not enough: after the label
`org.opencontainers.image.source` was pushed into both packages by the token of
the owner, the registry answered `repository: mamed/WorkflowManagerService` for
both of them, and the push of the run of 09:42Z was still refused.

The endpoint of the API that grants a repository access to a package exists for
**organizations only**; for a personal account every variant of it answered
**404**:

```console
=== PUT /user/packages/container/workflow-manager/repositories/1500740719 ===
HTTP 404
=== PUT /users/mamed/packages/container/workflow-manager/repositories/1500740719 ===
HTTP 404
=== PUT /orgs/mamed/packages/container/workflow-manager/repositories/1500740719 ===
HTTP 404
```

## The repair

The images of the release of the day were copied into holding packages with
their digests **unchanged**, so that the deletion of the packages could not
lose a published image:

```console
$ docker buildx imagetools create --prefer-index=true -t ghcr.io/mamed/wm-hold-api:0.24.0 \
    ghcr.io/mamed/workflow-manager@sha256:d7f9f755dddd67184c1d45205e59819bc2464c560d4eef937bb96696e34c98ac
$ docker buildx imagetools create --prefer-index=true -t ghcr.io/mamed/wm-hold-ui:0.24.0 \
    ghcr.io/mamed/workflow-manager-ui@sha256:ee44423aab74e8dafc19736efbe8336991a0229d8840d8b1ec7bb5b9f0b8950e
```

Then the two packages were deleted — every version, then the package — and the
packages that the workflow created are **new** ones:

```console
$ curl -sS -X DELETE .../user/packages/container/workflow-manager      # HTTP 204
$ curl -sS -X DELETE .../user/packages/container/workflow-manager-ui   # HTTP 204
$ curl -sS .../user/packages/container/workflow-manager               # HTTP 404
```

## The first run that pushed

The run `52943936169` was the first one whose push was **accepted**:

```console
the published images	the images that were published	the image of the API is ghcr.io/mamed/workflow-manager:sha-baeb5893f85f7ecc928fb57b3e222b45c07c591a
the published images	the images that were published	the digest of the API is sha256:e6bf15547ffda252e38cc1bde614a7ac19f5e9bfa7da062457a79def78f080f8
the published images	the images that were published	the image of the portal is ghcr.io/mamed/workflow-manager-ui:sha-baeb5893f85f7ecc928fb57b3e222b45c07c591a
the published images	the images that were published	the digest of the portal is sha256:61dd303ad5291df447d3f9b5f23aae611d6eebcbaef7aeeb456f7af7f7f09c22
```

and the probe got as far as the schema before it failed:

```console
X the published images answer in 1m36s (ID 163918469385)
  ✓ the images are pulled again
  ✓ the schema and the roles of the deployment
  ✓ the migrations of the image
  ✓ the schema is there
  X the API of the image
```

The failure was in the workflow and not in the images:

```console
docker: 'docker run' requires at least 1 argument
```

The comment that explains the identity provider of the probe stood **inside** a
command that was continued with a backslash, and a `#` that follows a line
continuation is a comment of the **whole** command: it swallowed the name of the
image. The comment now stands **above** the command.

## The run that pushed and that proved

The run `52946236584` — a push to `develop`, head `7218f7b` — is the first run
that published the two images **and** proved them:

```console
the image of the API is ghcr.io/mamed/workflow-manager:sha-7218f7bf2d0855d17ead5a388aa52e6d64b61a7b
the digest of the API is sha256:68d37dbaa4d058f04eae7ca216f490b90573bc9d9fea707d1134ea6a0a47e8bf
the image of the portal is ghcr.io/mamed/workflow-manager-ui:sha-7218f7bf2d0855d17ead5a388aa52e6d64b61a7b
the digest of the portal is sha256:0938c61711201d5ec2fbf13d3a824a8525cc721ea2c0fde5672573345bf46735
```

The probe pulled the two images back **by their digest** — not by their tag — and
the environment of the probe names the addresses it pulled:

```console
env:
  API_IMAGE: ghcr.io/mamed/workflow-manager@sha256:68d37dbaa4d058f04eae7ca216f490b90573bc9d9fea707d1134ea6a0a47e8bf
  UI_IMAGE: ghcr.io/mamed/workflow-manager-ui@sha256:0938c61711201d5ec2fbf13d3a824a8525cc721ea2c0fde5672573345bf46735
```

The steps of the probe, every one of them green:

```console
✓ the images are pulled again
✓ the schema and the roles of the deployment
✓ the migrations of the image
✓ the schema is there
✓ the API of the image
✓ the API answers
✓ the portal of the image
✓ the portal answers
```

and what they said:

```console
the tables of the platform: 61
the API of the image is ready: Healthy
the portal of the image is alive: Healthy
```

The migrations ran **inside** the image of the API (`the migrations of the
image`), and the schema that the image brought up is the schema of the platform
(`workflow_mgr`, 61 tables) — a schema that the image cannot migrate is a
schema that the image cannot use.

## The release of the day

The tag `v0.25.0` was cut on the release commit of `master`
(`60baa1ab8cce82910774870e5010452e6551bf42`), and the push of the tag is the run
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
the published images answer	the images are pulled again	2026-12-31T11:35:46.2820487Z env:
the published images answer	the images are pulled again	2026-12-31T11:35:46.2820720Z   API_IMAGE: ghcr.io/mamed/workflow-manager@sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
the published images answer	the images are pulled again	2026-12-31T11:35:46.2821105Z   UI_IMAGE: ghcr.io/mamed/workflow-manager-ui@sha256:c3102f2992b4ba85ba22e6eeb43f5f7cc0e14e79767aeea26327e33bc9d93618
the published images answer	the images are pulled again	2026-12-31T11:36:01.6631275Z Error response from daemon: Get "https://ghcr.io/v2/mamed/workflow-manager/manifests/sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b": Get "https://ghcr.io/token?account=mamed&scope=repository%3Amamed%2Fworkflow-manager%3Apull&service=ghcr.io": context deadline exceeded
```

The push of `master` that carried the same commit failed the same way, and it
failed in the **same** place — the network of the runner and not the code:

```console
the published images answer	the images are pulled again	2026-12-31T11:34:42.1994891Z Error response from daemon: Get "https://ghcr.io/v2/mamed/workflow-manager/manifests/sha256:bdae3e494721a0accb6d6e340e469df125854e87e1aa8e3fb763b44651d21b19": dial tcp 20.233.83.147:443: i/o timeout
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
**same** two digests and answered. The run `52951632904` is **success**, and
the two jobs of it are green:

```console
the published images	success
the published images answer	success
```

The steps of the probe of the release, every one of them green:

```console
✓ the images are pulled again
✓ the schema and the roles of the deployment
✓ the migrations of the image
✓ the schema is there
✓ the API of the image
✓ the API answers
✓ the portal of the image
✓ the portal answers
```

and what they said:

```console
the tables of the platform: 61
the API of the image is ready: Healthy
the portal of the image is alive: Healthy
```

The registry holds the release under both of its names, and the two names
answer the **same** digest — the digest is the address of the image, and the
number of the release and the name of the commit are two names of one image:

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

The runs of the release of the day, in the order they happened:

| Run | Trigger | Head | Publish | Probe |
|---|---|---|---|---|
| `52951579015` | `push` (`master`) | `60baa1a` | success | **failure** ×4 (the network of the runner), then **success** |
| `52951579376` | `push` (`master`, the build) | `60baa1a` | success | — |
| `52951632904` | `push` (the tag `v0.25.0`) | `60baa1a` | success | **failure** (the network of the runner), then **success** after the re-run of the failed job |

## The name of a commit is not the address of an image

The push of `master` and the push of the tag carried the **same** commit, and
the two runs built it **twice** — and the two builds are **not** the same
image:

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
moved it: the registry holds the digest of the **last** push under a name. A
build of this repository is **not reproducible byte for byte** (the layers carry
the time of the build), so two builds of one commit are two images.

This is why the probe pulls the images **by their digest** and not by their
name, and why the images of the release are named by their digest. It is also
why the run of the **tag** is the run of the release: the number of the
release (`0.25.0`) is published by the run of the tag alone, and it points at
the image that the tag run built and that the tag run proved.

The tag of the release names the release in the history of the repository, and
the **number** of the release names its image in the registry — and the number
is the tag without its `v`:

```console
$ git show --no-patch --format='%H%n%s' v0.25.0
tag v0.25.0
Tagger: Branch Gate <branch-gate@langflow.invalid>

The release of the platform v0.25.0 — the release is an image.

The release of the day carries the publish path of the platform: the two images
of the platform are published by the workflow and proved by a probe that pulls
them back by their digest.
60baa1ab8cce82910774870e5010452e6551bf42
Merge develop into master
```

