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
| **A-20** | the studio of the PDF | `GET`/`PATCH /api/v1/rendered-documents/{document_id}` | **owed** — the read of the record of a rendered document and the move of its hash to the bytes the object holds now |

The routes of the groups of the frozen contract — the reference numbers, the directory,
the links, the jobs of the OCR, the index of the clean text, the runs of the AI and the
audit trail — are not listed here: the frozen contract declares them.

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

- **The name of the table in the CMS.** The tables of the CMS that the platform stores
  are written down in `CmsTableNames` in the CMS repository, and `signature_records` is
  owed there.
- **The trust chain of the PKI (D-2p)** is owed by the owner of the plan: the platform
  holds the state of a signature and verifies nothing, and the chain of the certificate
  authority, of the authority of the time-stamp and of the revocation is not the work of
  the platform.
