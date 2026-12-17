-- The Workflow Manager owns a dedicated PostgreSQL schema so its tables never
-- collide with the schemas of upper domain systems (Task Management System, CRM,
-- ERP) that consume this service. See technical specification section 6.
CREATE SCHEMA IF NOT EXISTS workflow_mgr;
