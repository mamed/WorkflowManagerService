-- The seed of the schema of the platform, for the tests of Phase 3.
--
-- Three rules, and they are the rules of the handoff:
--
-- 1. It is **idempotent**: every statement says what to do when the row is
--    there already — a conflict clause — so the file may be applied again
--    and again and the state of the database stays the same. A seed that
--    has to be applied exactly once is a seed that breaks a deployment
--    that runs it twice.
--
-- 2. It touches the schema **workflow_mgr** only. The seed of `ai_mgr`
--    belongs to Platform 2 — the repository of the AI Manager — and a
--    fixture that reaches into the schema of another service is a fixture
--    that owns the data of another service.
--
-- 3. It grants **nothing**. The rights of the roles are the work of the
--    initialisation of the database
--    (`docker/postgres/init/02-create-runtime-roles.sql`), and a fixture
--    that grants a right is a fixture that may widen a right. There is no
--    cross-schema grant here: the role of the platform reads and writes
--    the rows of `workflow_mgr` and nothing else.
--
-- The file is applied with the role that owns the schema, after the
-- migrations:
--
--     psql "postgresql://workflow_manager:…@127.0.0.1:5432/workflow_manager" \
--          -f handoff/seed/workflow_mgr.sql
--
-- What it writes:
--
--   * the user of the demo, in the tenant of the demo;
--   * the access control list of that tenant, with the six permissions
--     the round trip needs;
--   * a version of a definition of the demo: one activity of the engine
--     that the engine reads and runs.

-- The user of the demo. The identity of the platform is keyed by the
-- tenant and the user (`workflow_mgr.users`), so two tenants may call
-- their user the same and they are two different users.
INSERT INTO workflow_mgr.users (
    "UserId",
    "ExternalSubjectId",
    "Username",
    "Email",
    "DisplayName",
    "TenantId",
    "IsActive",
    "Version"
)
VALUES (
    'phase3-demo-user',
    'phase3-demo-user',
    'phase3-demo',
    'phase3-demo@example.invalid',
    'Phase 3 Demo',
    'phase3-demo',
    true,
    1
)
ON CONFLICT ("TenantId", "UserId") DO NOTHING;

-- The access control list of the tenant of the demo.
--
-- The **id** is written down and not generated: a seed that generates a
-- new id on every application is a seed that writes a new list every
-- time it runs, and the list of the tenant grows with the runs of the
-- seed. The id is a constant of the seed, so the second application
-- changes nothing.
--
-- The **scope** is `Tenant` and the **inheritance** is `Explicit`: the
-- list of the tenant names the tenant and nothing below it, and the
-- walk of the chain stops there. A list that inherited would let the
-- entries of the tenant be read for the resources below it — which is
-- what the rules of the platform ask for — and the list of the demo
-- grants the six permissions of the round trip on the resources of the
-- demo and on nothing else.
--
-- The list is written **only when the tenant has no list of its own**:
-- the platform holds **one** list per scope, and a seed that writes a
-- second one for a scope that is already held gives the chain two lists
-- for the same resource.
INSERT INTO workflow_mgr.acls (
    "Id",
    "ResourceType",
    "ResourceId",
    "TenantId",
    "Scope",
    "Inheritance",
    "ParentAclId"
)
SELECT
    'a1c0de00-0000-4000-8000-000000000001'::uuid,
    'Tenant',
    'phase3-demo',
    'phase3-demo',
    'Tenant',
    'Explicit',
    NULL
WHERE NOT EXISTS (
    SELECT 1
    FROM workflow_mgr.acls
    WHERE "ResourceType" = 'Tenant'
      AND "ResourceId" = 'phase3-demo'
      AND "TenantId" = 'phase3-demo'
);

-- The entries of that list: the six permissions the round trip needs, one
-- entry each, and the same id for the same permission.
--
-- The **precedence** is 0, as it is in every list the platform writes:
-- the precedence orders the entries of a list, and the entries of the
-- list of the demo do not contradict each other.
--
-- A **deny** beats an allow whatever the precedence is, so a list that
-- grants a permission and a list that denies it do not agree — and the
-- walk of the chain of the tenant reads the list of the tenant only.
--
-- The entries are written **only when the list is the one of the seed**: a
-- tenant that already holds a list of its own keeps it, and the entries
-- of the seed are not written into a list that is not the one of the seed.
WITH seed_entries (
    "Id",
    "AclId",
    "SubjectType",
    "SubjectId",
    "PermissionKey",
    "Effect",
    "Precedence"
) AS (
    VALUES
        (
            'a1c0de00-0000-4000-8000-000000000011'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Definition.Read',
            'Allow',
            0
        ),
        (
            'a1c0de00-0000-4000-8000-000000000012'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Definition.Write',
            'Allow',
            0
        ),
        (
            'a1c0de00-0000-4000-8000-000000000013'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Instance.Start',
            'Allow',
            0
        ),
        (
            'a1c0de00-0000-4000-8000-000000000014'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Instance.Read',
            'Allow',
            0
        ),
        (
            'a1c0de00-0000-4000-8000-000000000015'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Instance.Advance',
            'Allow',
            0
        ),
        (
            'a1c0de00-0000-4000-8000-000000000016'::uuid,
            'a1c0de00-0000-4000-8000-000000000001'::uuid,
            'User',
            'phase3-demo-user',
            'Workflow.Audit.Read',
            'Allow',
            0
        )
)
INSERT INTO workflow_mgr.aces (
    "Id",
    "AclId",
    "SubjectType",
    "SubjectId",
    "PermissionKey",
    "Effect",
    "Precedence"
)
SELECT
    "Id",
    "AclId",
    "SubjectType",
    "SubjectId",
    "PermissionKey",
    "Effect",
    "Precedence"
FROM seed_entries
WHERE EXISTS (
    SELECT 1
    FROM workflow_mgr.acls
    WHERE "Id" = 'a1c0de00-0000-4000-8000-000000000001'::uuid
)
ON CONFLICT ("Id") DO NOTHING;

-- The definition of the demo, version 1.
--
-- The **payload** is the workflow of the engine (Elsa 3.5): the shape is
-- the one of `docs/workflow-definition-payload.md`. The platform hands
-- the payload to the engine when an instance of the definition is
-- started, so a definition that is seeded — and not published through the
-- API — is a definition the engine reads all the same.
--
-- The payload here is a flowchart with one activity that writes a line,
-- and it is the smallest workflow the engine can run: the round trip
-- asks the AI Manager for an evaluation, and that ask is a step of the
-- platform — it is not an activity of the engine.
--
-- The **key** is unique per tenant (`workflow_mgr.workflow_definitions`
-- carries a unique index on the key, the tenant and the version), so the
-- seed may be applied again without a second definition of the demo.
INSERT INTO workflow_mgr.workflow_definitions (
    "Id",
    "Key",
    "Version",
    "Name",
    "Description",
    "DefinitionPayload",
    "IsActive",
    "TenantId",
    "CreatedAtUtc",
    "Status",
    "RowVersion"
)
VALUES (
    'a1c0de00-0000-4000-8000-000000000010',
    'phase3-demo',
    1,
    'Phase 3 demo',
    'The definition of the round trip of Phase 3: a workflow of the engine that asks the AI Manager for an evaluation.',
    '{
        "id": "phase3-demo",
        "definitionId": "phase3-demo",
        "createdAt": "2026-12-30T12:00:00+00:00",
        "version": 1,
        "variables": [],
        "inputs": [],
        "outputs": [],
        "outcomes": [],
        "customProperties": {},
        "isReadonly": false,
        "isSystem": false,
        "isLatest": true,
        "isPublished": true,
        "options": { "autoUpdateConsumingWorkflows": false },
        "root": {
            "type": "Elsa.Flowchart",
            "version": 1,
            "start": {
                "type": "Elsa.WriteLine",
                "version": 1,
                "text": {
                    "typeName": "String",
                    "expression": { "type": "Literal", "value": "The workflow ran." }
                }
            },
            "connections": [],
            "activities": [
                {
                    "type": "Elsa.WriteLine",
                    "version": 1,
                    "text": {
                        "typeName": "String",
                        "expression": { "type": "Literal", "value": "The workflow ran." }
                    }
                }
            ],
            "variables": []
        }
    }',
    true,
    'phase3-demo',
    '2026-12-30T12:00:00+00:00',
    'active',
    0
)
ON CONFLICT ("Key", "TenantId", "Version") DO NOTHING;
