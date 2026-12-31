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

## The runs of the later heads

The release of the day is the head `60baa1a`, and the rounds that followed it
moved `develop` and `master` again and again. Every one of those heads has
**its own** runs and **its own** images: a name of a commit is not the address
of an image, and the number of a run is not the number of a release. The table
names the **pushes** of the heads that the rounds of the record carried; a head
that comes after it has its **own** runs, and this section does not promise to
name them:

| Run | Trigger | Head | Publish | Probe |
|---|---|---|---|---|
| `52968900852` | `push` (`develop`) | `fabc6ac` | success | **failure** (the network of the runner), then **success** after the re-run of the failed job |
| `52968900932` | `push` (`develop`, the build) | `fabc6ac` | success | — |
| `52970253335` | `push` (`master`) | `84d8b5b` | success | success |
| `52970253384` | `push` (`master`, the build) | `84d8b5b` | success | — |
| `52971755776` | `push` (`develop`) | `7a05050` | success | success |
| `52971755914` | `push` (`develop`, the build) | `7a05050` | success | — |
| `52972691271` | `push` (`master`) | `9f03c34` | success | success |
| `52972691282` | `push` (`master`, the build) | `9f03c34` | success | — |
| `52974330225` | `push` (`develop`) | `d9d001c` | success | success |
| `52974330198` | `push` (`develop`, the build) | `d9d001c` | success | — |
| `52975466477` | `push` (`master`) | `f91de02` | success | success |
| `52975466406` | `push` (`master`, the build) | `f91de02` | success | — |
| `52992737528` | `push` (`develop`) | `62e8dd1` | success | success |
| `52992737518` | `push` (`develop`, the build) | `62e8dd1` | success | — |
| `52998270110` | `push` (`develop`) | `997b464` | success | success |
| `52998270092` | `push` (`develop`, the build) | `997b464` | success | — |
| `52999544974` | `push` (`master`) | `1ebab14` | success | success |
| `52999544978` | `push` (`master`, the build) | `1ebab14` | success | — |
| `53006194112` | `push` (`develop`) | `4a73c64` | success | success |
| `53006194300` | `push` (`develop`, the build) | `4a73c64` | success | — |
| `53006909174` | `push` (`master`) | `d94e886` | success | success |
| `53006909139` | `push` (`master`, the build) | `d94e886` | success | — |

The heads are the rounds themselves: `fabc6ac` is the merge of the round of the
**release** into `develop` (the pull request **#244**), `84d8b5b` is the
promotion that carried the **first** record (the pull request **#245**, a
**squash**), `7a05050` is the merge of the round of the first record (the pull
request **#246**), `9f03c34` is the promotion that carried the **second**
record (the pull request **#247**, a **merge commit**), `d9d001c` is the merge
of the round of the **shape** (the pull request **#248**), `f91de02` is the
promotion that carried the **third** record (the pull request **#249**, a
**squash** again), `62e8dd1` is the merge of the round of the
**permissions of the build** (the pull request **#250**, which touched
`ci.yml` and not the path of the publish), `997b464` is the merge of the round
of the **runs of the later heads** (the pull request **#251**), `1ebab14` is
the promotion that carried the **fourth** record (the pull request **#252**, a
**merge commit** again), `4a73c64` is the merge of the round of the **fourth**
shape (the pull request **#253**) and `d94e886` is the promotion that carried
it (the pull request **#254**, a **squash**).

Every one of those runs published the two images under the name of **its own**
head, and every one of them has **its own** digest:

| Head | the digest of the API | the digest of the portal |
|---|---|---|
| `fabc6ac` | `sha256:b46b2689045fd13b8f400de9d1bf7068594ec3f4e32e19576c5dc2de0fa0b773` | `sha256:9271ba8a41e64c93ea54910ea229daf626c7c79f25fd04176524516ee24647ed` |
| `84d8b5b` | `sha256:e0ea41f8cfce85dd7d9b040a48688928f11e2c46ebd6ba3be47a69252648aea7` | `sha256:a43748d10cf9671baa6f3ba4bed5d8566da9898a9a4ce36e1655d18ece273242` |
| `7a05050` | `sha256:3433104362aed2af965218bef3315f9bab6c053bb52fd77616cfe7da7d0bc34a` | `sha256:537900ac488e69d8d07ccfb82ad49d72def6efeabbd30dcfefcd53cae18f6eed` |
| `9f03c34` | `sha256:f33169fb857a74104c811c331ddb362056d48eb13064eca00a6a7ecdaf8553b4` | `sha256:363d1d296b21285a8acc26bec68e0f35e1e522e4131adae34c89804b9f4ab2bc` |
| `d9d001c` | `sha256:3740f47dc8c0442fa9d1d4eed1b53ad153843b9e1d8f2874dd84b9b792a4d434` | `sha256:aa25fcfd4eedbfd229f1098190681addf8a36b67509ae9186c654ccf16528295` |
| `f91de02` | `sha256:c7aa6632ab3cb352ab502deec9f1f77586fc427b7c9f379b12d721c934a70e66` | `sha256:93cb983a3ba26639aca706874249cdaa5ed5390bc159e1afc07e9be4b63251c6` |
| `62e8dd1` | `sha256:740735e4771a84c4c724cb86f1d75caf62d9dcc8a8d213ac00e540909d120903` | `sha256:fcf186cee035e5a38c7a91a37be53d57a1d67fb13650e48953f2886d209976c5` |
| `997b464` | `sha256:a6f760038a16843f499b91bd23bb890478c969967b202d31b31e68785f678033` | `sha256:1f16f9cbeaf5ce505714714441b73ea1d4a7196d98c1d85e76a98bffa46552b8` |
| `1ebab14` | `sha256:320b2c7247cc5e81e5a93cb95673ce7beb84111e50840b477df56b337426a7df` | `sha256:d2df115b60ef7cd13593d5d4444018e4310302e63439e619fa5b9a888fd84113` |
| `4a73c64` | `sha256:0f3ea0c51b4ba4b3094fab710732e5f22cd0aa066c19e3ed79c118af3bf84636` | `sha256:1eb2b19df411b9fd0f4d7ed0082fa6716c601cf670b3a92bf3c57cba59bfb348` |
| `d94e886` | `sha256:5d0380d1e4dc081091d5383ad6156f27c718c51347fab1a1f5e8c016f82aed7a` | `sha256:c5686d46c4aaec2798e9015d897e11469c7802eb6ae888ad9a4050067df65012` |

The digests are read from the **registry**, under the names the runs published:

```console
$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager:sha-f91de02a3fefac63f209448967cc98b97932b273
Name:      ghcr.io/mamed/workflow-manager:sha-f91de02a3fefac63f209448967cc98b97932b273
Digest:    sha256:c7aa6632ab3cb352ab502deec9f1f77586fc427b7c9f379b12d721c934a70e66
```

and they are the digests of the **runs**, not a promise about the future: the
registry holds the digest of the **last** push under a name, and every head of
the table was pushed **once**.

Every probe of a later head answered the same numbers as the probe of the
release of the day — the schema of the platform, the API and the portal:

```console
the tables of the platform: 61
the API of the image is ready: Healthy
the portal of the image is alive: Healthy
```

The **number** of the release did not move: the later heads published under
their **own** names, and the number `0.25.0` still answers the digests of the
run of the tag:

```console
$ docker buildx imagetools inspect ghcr.io/mamed/workflow-manager:0.25.0
Name:      ghcr.io/mamed/workflow-manager:0.25.0
Digest:    sha256:e62e221b12c53b406530501c2ba47331d871c51b08128eaf1d819a6ca3bb066b
```

The probe of the run of `fabc6ac` failed the way the probes of the release
failed — the network of the runner and not the images:

```console
the published images answer	the images are pulled again	2026-12-31T15:46:59.2001453Z Error response from daemon: Get "https://ghcr.io/v2/mamed/workflow-manager-ui/manifests/sha256:9271ba8a41e64c93ea54910ea229daf626c7c79f25fd04176524516ee24647ed": dial tcp 20.233.83.147:443: i/o timeout
```

and the remedy of a transient failure is the one that is already written down
above: the failed job was re-run (`gh run rerun 52968900852 --failed`), the
publish was **not** repeated, and the probe pulled the **same** two digests and
answered:

```console
the published images answer	the schema is there	2026-12-31T16:12:50.5602289Z the tables of the platform: 61
the published images answer	the API answers	2026-12-31T16:12:52.9294790Z the API of the image is ready: Healthy
the published images answer	the portal answers	2026-12-31T16:12:54.1340187Z the portal of the image is alive: Healthy
```

A pull request publishes **nothing**, so the runs of the pull requests of the
later heads are not in this table: the round of the first record (`e710b91`),
the round of the shape (`2668774`) and the round of the permissions of the
build (`85aa18b`) have their runs, and the publish of them pushed no image.

## The release on the containers of this host

The runs above publish the images and prove them; the round that **runs** the
release of the day on the containers of this host, and that proves it there, has
its own transcript:
`docs/evidence/2026-12-31-the-release-on-this-host.md`.
