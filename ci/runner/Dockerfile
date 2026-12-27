# Self-hosted CI runner with isolated DinD sidecar for mamed/WorkflowManagerService.
# Policy: ~/.config/agent-policy/ci-runners.md
FROM docker:28-cli AS docker-cli
FROM ubuntu:26.04

ARG RUNNER_VERSION=2.338.2
ARG RUNNER_SHA256=baebf204307bac6193480852732f0aba2ae97b6c5597c244f4d5558390147c40
ARG TARGET_ARCH=x64

ENV RUNNER_HOME=/runner \
    DEBIAN_FRONTEND=noninteractive

RUN apt-get update && apt-get install -y --no-install-recommends \
        ca-certificates curl git gzip jq tar unzip xz-utils \
        libicu78 libssl3t64 zlib1g libstdc++6 libgcc-s1 libunwind8 \
        postgresql-client \
    && rm -rf /var/lib/apt/lists/*

COPY --from=docker-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker-cli /usr/local/libexec/docker/cli-plugins /usr/local/libexec/docker/cli-plugins

RUN mkdir -p "${RUNNER_HOME}" \
    && curl -fsSL -o /tmp/actions-runner.tar.gz \
        "https://github.com/actions/runner/releases/download/v${RUNNER_VERSION}/actions-runner-linux-${TARGET_ARCH}-${RUNNER_VERSION}.tar.gz" \
    && echo "${RUNNER_SHA256}  /tmp/actions-runner.tar.gz" | sha256sum -c - \
    && tar xzf /tmp/actions-runner.tar.gz -C "${RUNNER_HOME}" \
    && chown -R ubuntu:ubuntu "${RUNNER_HOME}" \
    && rm -f /tmp/actions-runner.tar.gz

COPY --chown=ubuntu:ubuntu entrypoint.sh /usr/local/bin/entrypoint.sh
RUN chmod +x /usr/local/bin/entrypoint.sh

# The tools of the jobs are written where the user of the runner may write them: the
# default of the runner (/opt/hostedtoolcache) is owned by root in this container, and
# the step that installs the SDK of .NET fails there with "mkdir: Permission denied".
# The workflow names the same two directories, so the step and the image agree.
RUN mkdir -p /home/ubuntu/.dotnet /home/ubuntu/toolcache \
    && chown -R ubuntu:ubuntu /home/ubuntu/.dotnet /home/ubuntu/toolcache

ENV RUNNER_NAME=workflow-manager-ci-runner \
    RUNNER_LABELS=workflow-manager,linux,x64

USER ubuntu
WORKDIR /runner
ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
