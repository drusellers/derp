namespace DERP.Migrations;

internal static class SchedulingConstraints
{
    public const string Sql = """
        CREATE FUNCTION scheduling.retain_execution_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF TG_OP IN ('DELETE', 'TRUNCATE') THEN
            RAISE EXCEPTION 'Scheduled execution history is retained' USING ERRCODE = '23514';
          END IF;
          IF OLD.status NOT IN ('Pending','Running') THEN
            RAISE EXCEPTION 'Terminal execution evidence is immutable' USING ERRCODE = '23514';
          END IF;
          IF ROW(NEW.id,NEW.schedule_id,NEW.job_key,NEW.trigger_type,NEW.requested_by,NEW.scheduled_at,
                 NEW.parameters,NEW.company_id,NEW.time_zone_id,NEW.schedule_revision,NEW.request_id,NEW.request_fingerprint)
             IS DISTINCT FROM
             ROW(OLD.id,OLD.schedule_id,OLD.job_key,OLD.trigger_type,OLD.requested_by,OLD.scheduled_at,
                 OLD.parameters,OLD.company_id,OLD.time_zone_id,OLD.schedule_revision,OLD.request_id,OLD.request_fingerprint) THEN
            RAISE EXCEPTION 'Execution request snapshots are immutable' USING ERRCODE = '23514';
          END IF;
          IF NOT ((OLD.status = 'Pending' AND NEW.status IN ('Running','Failed','Cancelled')) OR
                  (OLD.status = 'Running' AND NEW.status IN ('Succeeded','Failed','Cancelled','Interrupted'))) THEN
            RAISE EXCEPTION 'Invalid scheduled execution transition' USING ERRCODE = '23514';
          END IF;
          IF OLD.status = 'Running' AND
             ROW(NEW.started_at,NEW.runtime_instance_id,NEW.execution_token,NEW.quartz_fire_instance_id,NEW.trace_id)
             IS DISTINCT FROM ROW(OLD.started_at,OLD.runtime_instance_id,OLD.execution_token,OLD.quartz_fire_instance_id,OLD.trace_id) THEN
            RAISE EXCEPTION 'Execution ownership evidence is immutable' USING ERRCODE = '23514';
          END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER retain_execution_evidence BEFORE UPDATE OR DELETE ON scheduling.job_executions
        FOR EACH ROW EXECUTE FUNCTION scheduling.retain_execution_evidence();
        CREATE TRIGGER retain_execution_truncation BEFORE TRUNCATE ON scheduling.job_executions
        FOR EACH STATEMENT EXECUTE FUNCTION scheduling.retain_execution_evidence();
        """;
    public const string DropSql = """
        DROP TRIGGER retain_execution_truncation ON scheduling.job_executions;
        DROP TRIGGER retain_execution_evidence ON scheduling.job_executions;
        DROP FUNCTION scheduling.retain_execution_evidence();
        """;
}
