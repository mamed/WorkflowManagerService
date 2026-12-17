# The payload of a workflow definition

A definition of the platform carries its workflow as a **payload**: a JSON document that is
a workflow of the engine (Elsa 3.5). The platform hands that payload to the engine, the
engine reads it and runs it. This document describes the shape of that payload and shows a
working one.

## The shape

The payload is the model the engine serializes a workflow to. Its identity is **flat** —
`id`, `definitionId` and `version` sit next to each other, not inside an `identity`
object — and the workflow itself is the `root`:

```json
{
  "id": "invoice-approval",
  "definitionId": "invoice-approval",
  "createdAt": "2026-12-17T12:00:00+00:00",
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
}
```

Properties that are `null` are left out. The `name` and the `description` of the
definition are not part of the payload — the platform sets them on the workflow when it
publishes it to the engine.

Two properties of an activity matter:

- **`type`** names the activity. It is **not** `$type` — the engine reads the type from a
  property called `type`, and an activity it does not know is replaced by a placeholder
  named `NotFoundActivity` instead of failing loudly.
- The name is what the engine's `ActivityTypeNameHelper` makes of the activity's type. An
  activity that carries an `[Activity]` attribute may shorten it, and Elsa's own
  activities do: the flowchart is `Elsa.Flowchart` and the line is `Elsa.WriteLine`, not
  the full .NET type name. An activity of your own is named after its attribute, or after
  its namespace and its type name.

The `root` is a **flowchart**: the activity that carries the other activities of a
workflow. The `start` is the activity the flowchart begins with, and `activities` holds
all of them.

## The activities have to be known

The engine resolves the `type` of an activity through its **activity registry**. The
registry is filled when the host starts (a startup task reads the registered activity
types and describes them). A container that is built without starting the host has an
empty registry, and every activity in the payload becomes a `NotFoundActivity`.

The engine does not register the activities of its own core assembly by default, so the
module of the platform registers them:

```csharp
.UseWorkflowManagement(feature =>
    feature.AddActivitiesFrom<Elsa.Workflows.Activities.Flowchart.Activities.Flowchart>())
```

The marker type chooses the assembly that is scanned; every activity of that assembly is
registered. An activity of an assembly that is not scanned cannot be read.

## The workflow waits for the platform

The platform **creates** the workflow of the engine when an instance is started, but it does
not run it: the workflow waits until the platform drives it with a step. The platform's
advance and the decision of a gate are the signals that run it.

That order matters. The platform has to park an instance on a gate while the engine is
still alive, and a workflow that ran to the end at the start would leave nothing to park.
The platform follows the engine's outcome: when the engine's workflow is finished, the
instance is **completed**; when it faulted, the instance **failed** with the reason the
engine reported.

The outcome is data and not an exception. A fault used to roll the request back, which
left the instance running for ever: every later call failed the same way, and the reason
the engine had given was thrown away.

A payload therefore does not have to do anything by itself — a workflow that only writes a
line is a workflow that ends as soon as the platform advances it. A workflow that waits for
something (a gate, a signal) is a workflow that stays alive until the platform releases it.

## Writing a payload

The safest way to write a payload is to let the engine write it: build the workflow in
code and serialize it with the engine's own `IWorkflowSerializer`. The platform's own
adapter does exactly that in reverse — it deserializes the payload, gives the workflow the
identity of the definition, and publishes it to the engine.

`tests/WorkflowManager.Infrastructure.Tests/EngineWorkflowTests.cs` does both: it writes a
payload with the engine's serializer, reads it back, and publishes a definition of the
platform to the engine and runs it.

## The platform asks the engine about the payload

Only the engine can say whether a payload is a workflow it can run, so the platform asks
through a port (`IWorkflowPayloadValidator`) and the engine answers behind it
(`ElsaWorkflowPayloadValidator`). The rule lives in one place
(`ElsaWorkflowPayload`): the payload is a workflow the engine can read when the engine's
own reader reads it and the workflow carries an activity.

The question is asked when a definition is published, so a definition that could never run
is refused there:

```
POST /api/v1/workflow-definitions  {"definitionPayload": "{}"}
  -> 400 {"code":"ValidationFailed","details":[{"field":"DefinitionPayload",
          "message":"The payload is not a workflow the engine can read: the payload carries no activity, so the engine has nothing to run."}]}
```

A definition that carries a broken payload anyway — one published before the platform
asked — is refused when an instance of it is started. The definition is the problem there,
not the request, so the answer is a conflict and it says why:

```
POST /api/v1/workflow-instances  {"definitionId": "..."}
  -> 409 {"code":"UnreadableDefinitionPayload",
          "message":"The payload of the definition is not a workflow the engine can read: ..."}
```

## The two ways to get a payload wrong

| What the payload says | What the platform does | What the engine does |
|---|---|---|
| No `root` | The definition is **refused** when it is published: the request fails validation and says that the payload carries no activity. | The workflow is read as an empty one; it finishes immediately and does nothing. |
| A `root` whose `type` is unknown | The definition is published — the platform cannot tell an unknown type from a known one. | The activity becomes a `NotFoundActivity`; the workflow runs, but the activity does nothing. |

The first case used to fail quietly as well, and worse: the definition was published, and
starting an instance of it ended in a `500` with an empty reference deep inside the
engine's own serializer, so the caller learned nothing about the reason. The platform asks
the engine about the payload **before** it publishes a definition now, and refuses a
payload the engine cannot read.

The second case is still quiet, and it is a sharp edge of the editor: the engine replaces
an activity it does not know with a placeholder, and the workflow runs as if the activity
were there. A definition that has to do something is worth checking with the engine's own
serializer before it is published.
