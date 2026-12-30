-- The roles of the CMS Phase 1 baseline (CMS-P1-TS-001 v3.3.6) that the platform of
-- WorkflowManagerService does not run with itself:
--
--   workflow_manager_migrator         - the DDL role of the platform. It brings the
--                                       schema up and it hands the rights over. A
--                                       runtime pod never runs with it.
--   workflow_manager_audit_maintainer - the bounded role that keeps the partitions of
--                                       the audit trail in step with the calendar: it
--                                       creates, attaches and detaches the monthly
--                                       partitions and it writes no row of the trail.
--                                       Its credential is managed by OpenBao in a
--                                       deployment (a 30 d rotated secret); the
--                                       environment below is the local development
--                                       convenience and nothing more.
--   cms_bff_migrator                  - the DDL role of the backend-for-frontend. It
--                                       holds the cms_bff schema alone.
--   cms_bff_runtime                   - the runtime role of the backend-for-frontend.
--                                       It holds the cms_bff schema alone.
--
-- The two roles of the backend-for-frontend are created here because the cluster is
-- bootstrapped here, but their rights on the cms_bff schema are handed over by the
-- migrator of the backend-for-frontend and not by the platform: the platform grants
-- nothing on a schema it does not own, and it proves in its tests that these roles hold
-- nothing in the schemas of the platform.
--
-- The passwords come from the environment and are optional here: a role that names no
-- password is created without LOGIN, and the deployment that manages the credential
-- (OpenBao for the maintainer, the stack of the backend-for-frontend for its own roles)
-- sets the password and the LOGIN attribute itself. A secret never belongs in a file of
-- the repository.

\set ON_ERROR_STOP on

-- The migrator of the platform: the DDL role.
\getenv migrator_password WM_MIGRATOR_PASSWORD
\if :{?migrator_password}
SELECT length(:'migrator_password') > 0 AS has_migrator_password \gset
\else
SELECT false AS has_migrator_password \gset
\endif

\if :has_migrator_password
SELECT format('CREATE ROLE workflow_manager_migrator LOGIN PASSWORD %L', :'migrator_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_migrator')
\gexec
SELECT format('ALTER ROLE workflow_manager_migrator LOGIN PASSWORD %L', :'migrator_password')
WHERE EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_migrator')
\gexec
\else
SELECT 'CREATE ROLE workflow_manager_migrator NOLOGIN'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_migrator')
\gexec
\endif

-- The maintainer of the audit trail: the bounded role of the partitions.
\getenv audit_maintainer_password WM_AUDIT_MAINTAINER_PASSWORD
\if :{?audit_maintainer_password}
SELECT length(:'audit_maintainer_password') > 0 AS has_audit_maintainer_password \gset
\else
SELECT false AS has_audit_maintainer_password \gset
\endif

\if :has_audit_maintainer_password
SELECT format('CREATE ROLE workflow_manager_audit_maintainer LOGIN PASSWORD %L', :'audit_maintainer_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_audit_maintainer')
\gexec
SELECT format('ALTER ROLE workflow_manager_audit_maintainer LOGIN PASSWORD %L', :'audit_maintainer_password')
WHERE EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_audit_maintainer')
\gexec
\else
SELECT 'CREATE ROLE workflow_manager_audit_maintainer NOLOGIN'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_audit_maintainer')
\gexec
\endif

-- The migrator of the backend-for-frontend: the DDL role of the cms_bff schema.
\getenv cms_bff_migrator_password CMS_BFF_MIGRATOR_PASSWORD
\if :{?cms_bff_migrator_password}
SELECT length(:'cms_bff_migrator_password') > 0 AS has_cms_bff_migrator_password \gset
\else
SELECT false AS has_cms_bff_migrator_password \gset
\endif

\if :has_cms_bff_migrator_password
SELECT format('CREATE ROLE cms_bff_migrator LOGIN PASSWORD %L', :'cms_bff_migrator_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_migrator')
\gexec
SELECT format('ALTER ROLE cms_bff_migrator LOGIN PASSWORD %L', :'cms_bff_migrator_password')
WHERE EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_migrator')
\gexec
\else
SELECT 'CREATE ROLE cms_bff_migrator NOLOGIN'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_migrator')
\gexec
\endif

-- The runtime of the backend-for-frontend: the DML role of the cms_bff schema.
\getenv cms_bff_runtime_password CMS_BFF_RUNTIME_PASSWORD
\if :{?cms_bff_runtime_password}
SELECT length(:'cms_bff_runtime_password') > 0 AS has_cms_bff_runtime_password \gset
\else
SELECT false AS has_cms_bff_runtime_password \gset
\endif

\if :has_cms_bff_runtime_password
SELECT format('CREATE ROLE cms_bff_runtime LOGIN PASSWORD %L', :'cms_bff_runtime_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_runtime')
\gexec
SELECT format('ALTER ROLE cms_bff_runtime LOGIN PASSWORD %L', :'cms_bff_runtime_password')
WHERE EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_runtime')
\gexec
\else
SELECT 'CREATE ROLE cms_bff_runtime NOLOGIN'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cms_bff_runtime')
\gexec
\endif

-- The rights of the roles on the tables of the platform are granted by the run of the
-- migrator: it is the run that owns the schema, and the tables of the platform, of the
-- engine and of the scheduler are only there once it has run. The rights of the roles of
-- the backend-for-frontend on the cms_bff schema are granted by the migrator of the
-- backend-for-frontend, and not by this script: the platform grants nothing on a schema
-- it does not own.
