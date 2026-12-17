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

## The two ways to get a payload wrong

| What the payload says | What the engine does |
|---|---|
| No `root` | The workflow is read as an empty one; it finishes immediately and does nothing. |
| A `root` whose `type` is unknown | The activity becomes a `NotFoundActivity`; the workflow runs, but the activity does nothing. |

Both cases fail quietly. A definition that has to do something is worth checking with the
engine's own serializer before it is published.
