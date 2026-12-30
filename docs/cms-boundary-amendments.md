# The routes of the platform that serve the boundary of the CMS

The frozen contract of the boundary between the backend-for-frontend of the
Correspondence Management System and Platform 1 declares a part of the groups of the
CMS and not all of them. The amendments are written down in the CMS repository
(`docs/phase3/proposed-amendments.md`), and the **frozen contract is not edited**: the
platform serves the routes of a group under the names the amendment names, and the
backend-for-frontend translates them.

This file is the ledger of the platform: what it serves beyond the frozen contract, and
where it departs from the frozen model of the CMS. An amendment of the CMS that the
platform does not serve yet is named here with what is owed.

| Amendment | The group | The routes of the platform | The state |
|---|---|---|---|
| **A-4** | the attachments and the notes of a correspondence | `POST /api/v1/correspondences/{id}/attachments`, `POST /api/v1/correspondences/{id}/notes` | served |
| **A-3** | the boxes of the caller | `GET /api/v1/boxes` | served |
| **A-6**, **A-7**, **A-8** | the tracking, the delegations and the delegated routing | `GET /api/v1/correspondences/{id}/tracking`, `GET`/`POST /api/v1/delegations`, `GET`/`DELETE /api/v1/delegations/{id}`, `GET /api/v1/delegations/{id}/box`, `POST /api/v1/delegations/{id}/correspondences/{correspondenceId}/transfers` | served |
| **A-11** | the sweep of the jobs of the OCR | `POST /api/v1/ocr-jobs:sweep` | served |
| **A-16** | the custom workflows of Elsa | `GET`/`POST /api/v1/workflow-definitions`, `GET`/`PATCH /api/v1/workflow-definitions/{id}`, `POST /api/v1/workflow-definitions/{id}/publish` | served |
| **A-17** | the tasks of the officers and the stages of their approvals | `GET /api/v1/tasks`, `GET /api/v1/tasks/{task_id}`, `POST /api/v1/tasks/{task_id}/claim`, `POST /api/v1/tasks/{task_id}/release`, `POST /api/v1/tasks/{task_id}/complete`, `GET /api/v1/team-tasks`, `POST /api/v1/team-tasks/{task_id}/claim`, `GET /api/v1/approval-steps`, `GET /api/v1/approval-steps/{approval_id}`, `POST /api/v1/approval-steps/{approval_id}/decide` | served |
| **A-18** | the studio of the templates of the documents | `GET`/`POST /api/v1/document-templates`, `GET`/`PATCH /api/v1/document-templates/{template_id}`, `GET`/`POST /api/v1/document-templates/{template_id}/versions`, `POST /api/v1/document-templates/{template_id}/versions/{version_id}/approve`, `POST /api/v1/rendered-documents` | served |
| **A-19** | the GraphSpec templates of the AI | `GET`/`POST /api/v1/graph-specs`, `GET`/`PATCH /api/v1/graph-specs/{id}`, `POST /api/v1/graph-specs/{id}/approve` | served |
| **A-21** | the records of the signatures | `POST /api/v1/signature-records`, `GET /api/v1/documents/{document_id}/signatures`, `GET /api/v1/signature-records/{signature_id}` | served |
| **A-23** | the search and the dashboard of the caller | `GET /api/v1/search`, `GET /api/v1/dashboard` | served |
| **A-24** | the hidden box of the caller | `POST /api/v1/correspondences/{id}/hidden` | served |
| **A-25** | the dispatch of an item | `POST /api/v1/correspondences/{id}/dispatch` | served |
| **A-20** | the studio of the PDF | `GET`/`PATCH /api/v1/rendered-documents/{document_id}` | **owed** — the read of the record of a rendered document and the move of its hash to the bytes the object holds now |

The routes of the groups of the frozen contract — the reference numbers, the directory,
the links, the jobs of the OCR, the index of the clean text, the runs of the AI and the
audit trail — are not listed here: the frozen contract declares them.

## The deviations of A-25 — the dispatch of an item

The frozen contract of the boundary between the backend-for-frontend and Platform 1
declares neither the dispatch of an item nor the outbox of the mail. The **contract of
the web client declares the route** (`POST /api/v1/correspondences/{correspondence_id}/dispatch`
of `cms-web-cms-bff.v1.yaml`, with the body `DispatchRequest`), and the
backend-for-frontend relays it. The platform serves it under the name the contract of
the web client uses, with the deviations that the owner of the plan is asked to accept.

- **The outbox of the mail is a table of the CMS that the platform stores and serves**
  (`workflow_mgr.email_outbox`), and the frozen contract of the boundary declares no
  route for it: the message of the dispatch is written by the platform, and the round
  that carries it out (`email-outbox.dispatch`) hands it to the relay of the
  deployment. The name of the table is the one of the frozen specification (`email_outbox`
  and never `outbox_messages`), and the collision rule of the specification is the reason.
- **The two destinations of the plan are the ones the platform serves** (`mail_relay` and
  `other_cms`): the relay of the mail of the deployment and another installation of the
  CMS. The **destination is a name** and not an address, and the **address is the data of
  the caller**: it travels with the message and not with the state of the item.
- **The dispatch leaves for `Dispatched` from `Sent` and from `Signed`** (Annex A): an
  item that is signed already and was never sent may go straight out.
- **The permission is a key of its own** — `Workflow.Correspondence.Dispatch` — in the
  domain and in the contract of the clients: it says that the caller may let an item
  leave the organisation, and it is not the permission of the signature.
- **What the owner of the plan is asked to accept:** the route of the platform, the
  destination of the dispatch and the permission of it.

## The deviations of A-24 — the hidden box of the caller

The frozen contract of the boundary between the backend-for-frontend and Platform 1
declares neither the hidden box nor the route that hides an item. The **contract of the
web client** declares the route (`POST /api/v1/correspondences/{correspondence_id}/hidden`
of `cms-web-cms-bff.v1.yaml`), and the backend-for-frontend relays it. The platform
serves it under the name the contract of the web client uses, with three deviations that
the owner of the plan is asked to accept.

- **The hidden box is a box of the caller of its own**, and the platform serves it as the
  seventh box: `GET /api/v1/boxes` answers with it, and the counts of the dashboard carry
  it. The contract of the web client names no list of boxes — the `box_id` of its
  contract is a free string — so the name of the box is the name of the platform
  (`hidden`), and the web client shows it as it is.
- **A hidden item is in no other box of its holder.** The flag that hides an item belongs
  to its holder, so the item leaves the inbox, the drafts, the sent **and the archive**
  for the hidden box. The archive held the hidden items before this amendment — the
  hidden box did not exist then — and it does not hold them any more.
- **A search does not reach the hidden box.** The caller hid the item, and a search that
  found it would bring it back to a box he never asked for. A search that names the
  hidden box is refused, and the hidden box is read on its own.

The hidden box is a **flag** and not a state (Annex A): the state of the item does not
change, and the item comes back when the caller gives it back or when the round that
gives the items back (`correspondence.hidden.restore`) finds that the moment the caller
named has passed.

## The deviations of A-23 — the search and the dashboard of the caller

The frozen contract of the boundary between the backend-for-frontend and Platform 1
declares neither the search nor the dashboard. The **contract of the web client** declares
both (`/api/v1/search` and `/api/v1/dashboard` of `cms-web-cms-bff.v1.yaml`), and the
backend-for-frontend relays them. The platform serves them under the names the contract
of the web client uses, with four deviations that the owner of the plan is asked to
accept.

- **The envelope of the page is the one of the platform** (`page_number`, `page_size`,
  `total_count`, `has_more`) and not the one of the contract of the web client (`page`,
  `page_size`, `total`). The backend-for-frontend translates it, exactly as it does for
  the boxes of the caller (`GET /api/v1/boxes/{box_id}/correspondences`).
- **The dashboard declares no `include_restricted`**, and the platform asks for one
  anyway. The contract describes the clearance — "a `Secret` or `Restricted` item never
  enters a count unless the caller is cleared and asks for it on this call (§4.5)" — and
  declares no parameter for the ask, so the ask has no way to be made. The platform reads
  `include_restricted` on both routes and audits it, and the parameter is owed in the
  contract of the web client.
- **The charts of the dashboard are read from the facts the platform holds**: the items
  that were **created** on a day, and the items that **left the office** on it. The
  contract of the web client names the shape of the chart (`name`, `points`, `day`,
  `value`) and not the two series, so the platform names them `created` and `sent`.
- **The table of the index carries one column more.** The frozen model of the CMS names
  the columns of `ocr_search_index`; the platform adds **`FoldedText`** beside them —
  the text of the page, folded the way Arabic is folded. The column is **generated**
  (`workflow_mgr.normalize_arabic("Text")`), so the database computes it and a write
  cannot set it to something else. The reason is a **plan**: an index over the folding
  *expression* has no statistics of its own, so the planner guesses how many rows the
  trigram matches and reads the whole table when it guesses wrong. On a corpus of a
  hundred thousand pages the guess cost 300–500 ms and the column with its statistics
  costs 3–150 ms on the same corpus and on the same questions.

The search itself is the work of the platform, because the platform owns the table of the
index (`workflow_mgr.ocr_search_index`, a table of the CMS that the platform stores). The
folding of the Arabic is a function of the database
(`workflow_mgr.normalize_arabic(text)`), and the trigram half of the search is the
extension `pg_trgm` in the schema of the platform — the operator is named with its
schema (`OPERATOR(workflow_mgr.%>)`), so a statement of the platform never depends on
the `search_path` of the connection.

## The deviations of A-21 — the table of the records of the signatures

The table `signature_records` is a table of the CMS (Annex B), and the platform stores
it and serves it. The **frozen model of the CMS names its columns** and the platform's
table departs from that list in three places. The owner of the plan is asked to accept
them.

- **The bytes of the signature are in the row.** Annex B names no column for them, and
  the record of a signature carries them: the signature itself is the detached CMS of the
  level `B-T` (D-55), and it is the field that the contract of the web client does not
  show. The bytes stay with the row — **no route carries them out again**.
- **The parent of the record is the document that was rendered.** Annex B names
  `correspondence_id` and `document_version_id` (a reference to
  `correspondence_versions.id`), and **the table `correspondence_versions` does not
  exist** in the schema of the CMS: the platform holds `correspondences` and the records
  of the rendered documents (`rendered_documents`, D-36). The record of a signature
  therefore names the document it signs (`document_id`), and the platform checks the
  document against the record of its rendering — the record that says the level of the
  document (§4.5).
- **The signer and the writer are one column.** Annex B names `signer_user_id` and
  `created_by`, and the platform writes one identity: the caller of the write. The
  backend-for-frontend writes the record through the token of the caller (D-20), and the
  platform reads the identity out of that token and mints nothing — so the signer of the
  record is the caller, and `created_by` would say the same thing twice.

## The rule of the level of a record — and why the document has to be there

The level of a record never goes down (§4.5): the effective level is the higher of the
level of the document that was signed and the level that was asked for, and the platform
computes it. The level of the document is the level of the template it was rendered
from, and the platform holds that record (`rendered_documents`, D-36) — so **the write
of a record of a signature and the list of the signatures of a document ask for that
record**, and a document that is not there has no signatures (`404`).

The rule is the house's own: a level that is computed from a parent the platform cannot
read is a level the caller decides, and a client that asks for less is ignored only when
the platform can say what the level was.

The cost of the rule is named here: **a signature of a document that the platform never
saw rendered is refused**. The owner of the plan is asked to accept that, or to say which
other record of the CMS is the parent of a signature.

## What is owed

- **The routes of A-23 in the frozen contract of the boundary.** The search and the
  dashboard are served by the platform, and the owner of the plan owes the amendment that
  declares them between the backend-for-frontend and Platform 1 — and the
  `include_restricted` of the dashboard in the contract of the web client.
- **The name of the table in the CMS.** The tables of the CMS that the platform stores
  are written down in `CmsTableNames` in the CMS repository, and `signature_records` is
  owed there.
- **The trust chain of the PKI (D-2p)** is owed by the owner of the plan: the platform
  holds the state of a signature and verifies nothing, and the chain of the certificate
  authority, of the authority of the time-stamp and of the revocation is not the work of
  the platform.
