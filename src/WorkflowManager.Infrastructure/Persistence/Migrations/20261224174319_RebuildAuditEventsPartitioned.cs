using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RebuildAuditEventsPartitioned : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The trail is rebuilt: a table that is split into one partition per month
            // has to be created as a partitioned table, and a table that is not
            // partitioned cannot be turned into one. The records are carried over.
            //
            // The old table keeps its name for a moment, so its rows can be read while
            // the new table is built. The whole migration is one transaction, so the
            // table is locked against the runtime for the time it takes: a record that
            // is written in the middle of the rebuild cannot be lost.
            migrationBuilder.Sql("""
                ALTER TABLE "workflow_mgr"."audit_events" RENAME TO "audit_events_legacy";
                ALTER INDEX IF EXISTS "workflow_mgr"."IX_audit_events_TenantId_TimestampUtc"
                    RENAME TO "IX_audit_events_legacy_TenantId_TimestampUtc";
                ALTER INDEX IF EXISTS "workflow_mgr"."IX_audit_events_CorrelationId"
                    RENAME TO "IX_audit_events_legacy_CorrelationId";
                ALTER TABLE "workflow_mgr"."audit_events_legacy"
                    RENAME CONSTRAINT "PK_audit_events" TO "PK_audit_events_legacy";
                """);

            // The function that refuses a change of a record comes first: the partitions
            // are given their trigger while they are created.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION "workflow_mgr"."audit_events_refuse_mutation"() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'the audit trail is append-only: % is not allowed on audit_events', TG_OP
                        USING ERRCODE = 'raise_exception';
                END;
                $$ LANGUAGE plpgsql;
                """);

            // The new table: the same ten columns, and a key that holds the moment of
            // the record, because the moment is what the table is split by.
            migrationBuilder.Sql("""
                CREATE TABLE "workflow_mgr"."audit_events" (
                    "EventId" uuid NOT NULL,
                    "TimestampUtc" timestamp with time zone NOT NULL,
                    "TenantId" character varying(128) NOT NULL,
                    "CorrelationId" character varying(128) NOT NULL,
                    "ActorUserId" character varying(128),
                    "Action" character varying(256) NOT NULL,
                    "ResourceType" character varying(128) NOT NULL,
                    "ResourceId" character varying(256) NOT NULL,
                    "Outcome" character varying(32) NOT NULL,
                    "Metadata" jsonb NOT NULL,
                    CONSTRAINT "PK_audit_events" PRIMARY KEY ("EventId", "TimestampUtc")
                ) PARTITION BY RANGE ("TimestampUtc");

                CREATE INDEX "IX_audit_events_TenantId_TimestampUtc"
                    ON "workflow_mgr"."audit_events" ("TenantId", "TimestampUtc");

                CREATE INDEX "IX_audit_events_CorrelationId"
                    ON "workflow_mgr"."audit_events" ("CorrelationId");
                """);

            // The partitions: one per month, and the one that takes what no month takes.
            // The window is the one the run of the migrator keeps in step afterwards -
            // a month that has no partition would collect its records in the partition
            // of the unknown, and the trail is appended and never changed, so a record
            // that lands there is never moved into the partition of its month.
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    month_start date := date_trunc('month', current_date - interval '3 months')::date;
                    last_month date := date_trunc('month', current_date + interval '12 months')::date;
                    month_end date;
                    partition_name text;
                    trigger_name text;
                BEGIN
                    WHILE month_start <= last_month LOOP
                        month_end := (month_start + interval '1 month')::date;
                        partition_name := 'audit_events_' || to_char(month_start, 'YYYY_MM');
                        trigger_name := 'audit_events_no_truncate_' || to_char(month_start, 'YYYY_MM');

                        EXECUTE format(
                            'CREATE TABLE %I.%I PARTITION OF %I.%I FOR VALUES FROM (%L::timestamptz) TO (%L::timestamptz)',
                            'workflow_mgr', partition_name, 'workflow_mgr', 'audit_events',
                            month_start, month_end);

                        -- PostgreSQL copies a trigger of a partitioned table to a
                        -- partition that is created later, but only the ones that fire
                        -- per row: the one that refuses the emptying of a table is not
                        -- copied, so every partition is given its own.
                        EXECUTE format(
                            'CREATE TRIGGER %I BEFORE TRUNCATE ON %I.%I FOR EACH STATEMENT EXECUTE FUNCTION %I.audit_events_refuse_mutation()',
                            trigger_name, 'workflow_mgr', partition_name, 'workflow_mgr');

                        month_start := month_end;
                    END LOOP;

                    EXECUTE format(
                        'CREATE TABLE %I.%I PARTITION OF %I.%I DEFAULT',
                        'workflow_mgr', 'audit_events_default', 'workflow_mgr', 'audit_events');

                    EXECUTE format(
                        'CREATE TRIGGER %I BEFORE TRUNCATE ON %I.%I FOR EACH STATEMENT EXECUTE FUNCTION %I.audit_events_refuse_mutation()',
                        'audit_events_no_truncate_default', 'workflow_mgr', 'audit_events_default', 'workflow_mgr');
                END
                $$;
                """);

            // The records of the old table move into the new one. A record of a month
            // that has no partition lands in the partition of the unknown.
            migrationBuilder.Sql("""
                INSERT INTO "workflow_mgr"."audit_events" (
                    "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                    "Action", "ResourceType", "ResourceId", "Outcome", "Metadata")
                SELECT
                    "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                    "Action", "ResourceType", "ResourceId", "Outcome", "Metadata"
                FROM "workflow_mgr"."audit_events_legacy";

                DROP TABLE "workflow_mgr"."audit_events_legacy";
                """);

            // The trail is appended and never changed: a record that is written stays
            // as it is, and nothing empties the trail.
            migrationBuilder.Sql("""
                CREATE TRIGGER "audit_events_no_mutation"
                    BEFORE UPDATE OR DELETE ON "workflow_mgr"."audit_events"
                    FOR EACH ROW EXECUTE FUNCTION "workflow_mgr"."audit_events_refuse_mutation"();

                CREATE TRIGGER "audit_events_no_truncate"
                    BEFORE TRUNCATE ON "workflow_mgr"."audit_events"
                    FOR EACH STATEMENT EXECUTE FUNCTION "workflow_mgr"."audit_events_refuse_mutation"();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The trail goes back to a plain table: the partitions are dropped with the
            // table that holds them, and the records are carried over.
            //
            // The old key was the event alone. A record that was written twice with the
            // same event and two different moments cannot go back into it - the table
            // would refuse the copy, and the rollback has to be made by hand.
            migrationBuilder.Sql("""
                ALTER TABLE "workflow_mgr"."audit_events" RENAME TO "audit_events_partitioned";
                ALTER INDEX IF EXISTS "workflow_mgr"."IX_audit_events_TenantId_TimestampUtc"
                    RENAME TO "IX_audit_events_partitioned_TenantId_TimestampUtc";
                ALTER INDEX IF EXISTS "workflow_mgr"."IX_audit_events_CorrelationId"
                    RENAME TO "IX_audit_events_partitioned_CorrelationId";
                ALTER TABLE "workflow_mgr"."audit_events_partitioned"
                    RENAME CONSTRAINT "PK_audit_events" TO "PK_audit_events_partitioned";

                CREATE TABLE "workflow_mgr"."audit_events" (
                    "EventId" uuid NOT NULL,
                    "TimestampUtc" timestamp with time zone NOT NULL,
                    "TenantId" character varying(128) NOT NULL,
                    "CorrelationId" character varying(128) NOT NULL,
                    "ActorUserId" character varying(128),
                    "Action" character varying(256) NOT NULL,
                    "ResourceType" character varying(128) NOT NULL,
                    "ResourceId" character varying(256) NOT NULL,
                    "Outcome" character varying(32) NOT NULL,
                    "Metadata" jsonb NOT NULL,
                    CONSTRAINT "PK_audit_events" PRIMARY KEY ("EventId")
                );

                CREATE INDEX "IX_audit_events_TenantId_TimestampUtc"
                    ON "workflow_mgr"."audit_events" ("TenantId", "TimestampUtc");

                CREATE INDEX "IX_audit_events_CorrelationId"
                    ON "workflow_mgr"."audit_events" ("CorrelationId");

                INSERT INTO "workflow_mgr"."audit_events" (
                    "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                    "Action", "ResourceType", "ResourceId", "Outcome", "Metadata")
                SELECT
                    "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                    "Action", "ResourceType", "ResourceId", "Outcome", "Metadata"
                FROM "workflow_mgr"."audit_events_partitioned";

                -- The partitions go with the table that holds them, and the triggers of
                -- the partitions go with the partitions: the function that refuses a
                -- change is free once nothing calls it any more.
                DROP TABLE "workflow_mgr"."audit_events_partitioned";

                DROP FUNCTION IF EXISTS "workflow_mgr"."audit_events_refuse_mutation"();
                """);
        }
    }
}
