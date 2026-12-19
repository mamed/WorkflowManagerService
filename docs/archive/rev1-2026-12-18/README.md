# Audit — revision 1 (2026-12-18)

These three documents are the audit of the platform in its state of 2026-12-18:

| Document | Content |
|---|---|
| `01_assessment.md` | The baseline and the comprehensive assessment of the code base, with the findings `F-001` … `F-0NN`. |
| `02_recommendations.md` | The recommendations `R-001` … `R-0NN` that answer the findings, in the order of priority. |
| `03_tasks.md` | The atomic backlog `T-001` … `T-0NN` that carried the recommendations into the code, with the status of every task. |

The revision is **closed**: every task of the backlog is `done`, every finding it
names is fixed, and every fix is proved by a test. The last of them (the workflow
of the CI) was merged into `master` on 2026-12-19 with the run of the pipeline
green on `develop` and on `master`.

The documents are kept here and not in `docs/` because they describe the state
of the code *before* the work they describe: the audit of a code base is a
record of what was found, and it must not be edited afterwards to pretend the
defects were never there. The current state of the code base is the one the
repository carries.

A newer revision of the audit lives in `docs/`.
