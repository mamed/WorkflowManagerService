#!/usr/bin/env python3
"""The round trip over two live schemas — the probe of the handoff.

The probe asks the platform of Platform 1 to start an instance of the
**seeded** definition and to advance it with an evaluation, and it reads
the two schemas afterwards. It uses **nothing** of the services but their
own surfaces:

* the platform is called over HTTP with the token of a local stack — the
  platform of a local deployment has no identity provider, it signs its own
  tokens with a symmetric key;
* the AI Manager is called by the platform itself, through the client the
  platform ships.

The probe imports nothing of the service and copies no rule of it: the
signature of a deployment and the wiring of the services are not part of
it, and a copy of a rule here is a copy that may drift.

Usage::

    WORKFLOW_MANAGER_URL=http://127.0.0.1:8092 \\
    WORKFLOW_MANAGER_SIGNING_KEY=local-dev-signing-key-long-enough-for-hmac-sha256 \\
    WORKFLOW_MANAGER_TENANT=phase3-demo \\
    WORKFLOW_MANAGER_USER=phase3-demo-user \\
    python3 handoff/roundtrip_probe.py
"""
import base64
import hashlib
import hmac
import json
import os
import sys
import time
import urllib.error
import urllib.request

BASE = os.environ.get("WORKFLOW_MANAGER_URL", "http://127.0.0.1:8092").rstrip("/")
KEY = os.environ.get(
    "WORKFLOW_MANAGER_SIGNING_KEY", "local-dev-signing-key-long-enough-for-hmac-sha256"
)
TENANT = os.environ.get("WORKFLOW_MANAGER_TENANT", "phase3-demo")
USER = os.environ.get("WORKFLOW_MANAGER_USER", "phase3-demo-user")
DEFINITION_KEY = os.environ.get("WORKFLOW_MANAGER_DEFINITION_KEY", "phase3-demo")
CORRELATION_ID = os.environ.get(
    "WORKFLOW_MANAGER_CORRELATION_ID", "phase3-demo-roundtrip"
)


def _b64(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def token() -> str:
    """The token of the caller: the tenant and the user it acts as."""
    header = {"alg": "HS256", "typ": "JWT"}
    now = int(time.time())
    payload = {
        "sub": USER,
        "tenant_id": TENANT,
        "exp": now + 3600,
        "iat": now,
        "name": USER,
    }
    signing_input = (
        _b64(json.dumps(header, separators=(",", ":")).encode())
        + "."
        + _b64(json.dumps(payload, separators=(",", ":")).encode())
    )
    signature = hmac.new(KEY.encode(), signing_input.encode(), hashlib.sha256).digest()
    return signing_input + "." + _b64(signature)


def call(method: str, path: str, body=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(f"{BASE}{path}", data=data, method=method)
    request.add_header("Authorization", f"Bearer {token()}")
    request.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            raw = response.read().decode()
            return response.status, (json.loads(raw) if raw.strip() else {})
    except urllib.error.HTTPError as failure:
        raw = failure.read().decode()
        try:
            return failure.code, json.loads(raw)
        except json.JSONDecodeError:
            return failure.code, {"raw": raw}


def show(label: str, status: int, body) -> None:
    print(f"\n=== {label} -> HTTP {status}")
    print(json.dumps(body, indent=2))


def main() -> int:
    # 1. the definition of the seed, read back through the API.
    status, page = call("GET", "/api/v1/workflow-definitions")
    show("the definitions of the tenant", status, page)
    if status != 200:
        return 1

    seeded = [d for d in page.get("items") or [] if d.get("key") == DEFINITION_KEY]
    if not seeded:
        print(f"the definition '{DEFINITION_KEY}' is not there", file=sys.stderr)
        return 1
    definition = seeded[0]

    # 2. the instance of the definition.
    status, instance = call(
        "POST",
        "/api/v1/workflow-instances",
        {"definitionId": definition["id"], "correlationId": CORRELATION_ID},
    )
    show("the instance of the seeded definition", status, instance)
    if status != 201:
        return 1

    # 3. the step that asks the AI Manager for an evaluation.
    status, advance = call(
        "POST",
        f"/api/v1/workflow-instances/{instance['instanceId']}/advance",
        {
            "stepKey": "manager-review",
            "context": {"invoice": "1042"},
            "aiEvaluation": {
                "prompt": (
                    "Say hello in one short sentence and name the colour of the sky."
                ),
                "taskType": "classification",
                "context": {"invoice": "1042"},
            },
        },
    )
    show("the advance of the step, with the evaluation", status, advance)
    if status != 200:
        return 1

    # 4. the records of the calls.
    status, invocations = call("GET", "/api/v1/ai-invocations")
    show("the invocations the platform recorded", status, invocations)
    return 0 if status == 200 else 1


if __name__ == "__main__":
    sys.exit(main())
