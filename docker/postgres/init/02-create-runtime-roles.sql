-- The deployment splits its database in two: a role that may create and a role that may
-- not.
--
-- The owner of the database - the user the image of PostgreSQL was started with - is the
-- role of the migrator: it brings the schema up and it hands the rights over to the
-- roles below. The service itself runs with the role of the runtime, which reads and
-- writes the data of the platform and creates nothing, and the sink of the diagnostic
-- logs writes with a role of its own that may only write into the table of the logs and
-- read it.
--
-- The passwords come from the environment: a secret never belongs in a file of the
-- repository, and a deployment that names no password does not get a role.

\set ON_ERROR_STOP on

\getenv runtime_password WM_RUNTIME_PASSWORD
\getenv logs_password WM_LOGS_PASSWORD

\if :{?runtime_password}
\else
DO $do$ BEGIN
    RAISE EXCEPTION 'WM_RUNTIME_PASSWORD is not set: the runtime role of the deployment has no password.';
END $do$;
\endif

\if :{?logs_password}
\else
DO $do$ BEGIN
    RAISE EXCEPTION 'WM_LOGS_PASSWORD is not set: the role of the sink of the logs has no password.';
END $do$;
\endif

SELECT length(:'runtime_password') > 0 AS runtime_has_password \gset
SELECT length(:'logs_password') > 0 AS logs_has_password \gset

\if :runtime_has_password
\else
DO $do$ BEGIN
    RAISE EXCEPTION 'WM_RUNTIME_PASSWORD is empty: the runtime role of the deployment has no password.';
END $do$;
\endif

\if :logs_has_password
\else
DO $do$ BEGIN
    RAISE EXCEPTION 'WM_LOGS_PASSWORD is empty: the role of the sink of the logs has no password.';
END $do$;
\endif

-- The roles are created once: a deployment that starts on an existing volume finds them
-- already there, and a password that was changed is changed by the deployment itself.
SELECT format('CREATE ROLE workflow_manager_runtime LOGIN PASSWORD %L', :'runtime_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_runtime')
\gexec

SELECT format('CREATE ROLE workflow_manager_logs LOGIN PASSWORD %L', :'logs_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'workflow_manager_logs')
\gexec

-- No role may create in the public schema. The role of the runtime creates nothing at
-- all, and a schema that anybody may create is a schema anybody may put a table in.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

-- The rights of the roles on the tables of the platform are granted by the run of the
-- migrator: it is the run that owns the schema, and the tables of the platform, of the
-- engine and of the scheduler are only there once it has run.
