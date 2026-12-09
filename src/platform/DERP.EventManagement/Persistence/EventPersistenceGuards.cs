namespace DERP.EventManagement;

/// <summary>Deployment protections; runtime hosts never install schema or triggers.</summary>
public static class EventPersistenceGuards
{
    public const string Sql = """
        CREATE FUNCTION events.reject_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Event history is retained and immutable' USING ERRCODE = '23514'; END $$;
        CREATE TRIGGER event_immutable BEFORE UPDATE OR DELETE ON events.event FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER event_no_truncate BEFORE TRUNCATE ON events.event FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER entity_reference_immutable BEFORE UPDATE OR DELETE ON events.entity_reference FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER entity_reference_no_truncate BEFORE TRUNCATE ON events.entity_reference FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER event_operation_immutable BEFORE UPDATE OR DELETE ON events.operation FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER event_operation_no_truncate BEFORE TRUNCATE ON events.operation FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER subscription_no_delete BEFORE DELETE ON events.subscription FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER subscription_no_truncate BEFORE TRUNCATE ON events.subscription FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER delivery_no_delete BEFORE DELETE ON events.delivery FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER delivery_no_truncate BEFORE TRUNCATE ON events.delivery FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER attempt_no_delete BEFORE DELETE ON events.delivery_attempt FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER attempt_no_truncate BEFORE TRUNCATE ON events.delivery_attempt FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();

        CREATE TRIGGER registry_no_delete BEFORE DELETE ON events.registry_state FOR EACH ROW EXECUTE FUNCTION events.reject_history_change();
        CREATE TRIGGER registry_no_truncate BEFORE TRUNCATE ON events.registry_state FOR EACH STATEMENT EXECUTE FUNCTION events.reject_history_change();
        CREATE FUNCTION events.protect_registry_generation() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF NEW.id <> OLD.id OR NEW.manifest_version < OLD.manifest_version
            OR (NEW.manifest_version = OLD.manifest_version AND NEW.fingerprint <> OLD.fingerprint)
          THEN RAISE EXCEPTION 'Registry generations cannot be replaced or downgraded implicitly' USING ERRCODE = '23514'; END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER registry_generation BEFORE UPDATE ON events.registry_state FOR EACH ROW EXECUTE FUNCTION events.protect_registry_generation();

        CREATE FUNCTION events.protect_subscription_identity() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF ROW(NEW.id, NEW.subscription_key, NEW.event_type, NEW.consumer_module, NEW.created_at)
            IS DISTINCT FROM ROW(OLD.id, OLD.subscription_key, OLD.event_type, OLD.consumer_module, OLD.created_at)
          THEN RAISE EXCEPTION 'Subscription identities cannot be reused' USING ERRCODE = '23514'; END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER subscription_identity BEFORE UPDATE ON events.subscription FOR EACH ROW EXECUTE FUNCTION events.protect_subscription_identity();

        CREATE FUNCTION events.protect_delivery_history() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF OLD.status = 'completed' OR NEW.attempt_count < OLD.attempt_count OR NEW.attempt_limit < OLD.attempt_limit
            OR ROW(NEW.id, NEW.event_id, NEW.subscription_id, NEW.created_at)
               IS DISTINCT FROM ROW(OLD.id, OLD.event_id, OLD.subscription_id, OLD.created_at)
          THEN RAISE EXCEPTION 'Delivery identity, completed state and lifetime attempts are retained' USING ERRCODE = '23514'; END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER delivery_history BEFORE UPDATE ON events.delivery FOR EACH ROW EXECUTE FUNCTION events.protect_delivery_history();

        CREATE FUNCTION events.close_attempt_once() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF OLD.outcome <> 'processing' OR NEW.outcome = 'processing'
            OR ROW(NEW.id, NEW.delivery_id, NEW.attempt_number, NEW.worker_id, NEW.lease_token, NEW.started_at)
               IS DISTINCT FROM ROW(OLD.id, OLD.delivery_id, OLD.attempt_number, OLD.worker_id, OLD.lease_token, OLD.started_at)
          THEN RAISE EXCEPTION 'Attempt identity/history is retained; close only once' USING ERRCODE = '23514'; END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER attempt_history BEFORE UPDATE ON events.delivery_attempt FOR EACH ROW EXECUTE FUNCTION events.close_attempt_once();
        """;

    public const string DownGuard = """
        DO $$ BEGIN
          IF EXISTS (SELECT 1 FROM events.event) OR EXISTS (SELECT 1 FROM events.operation)
          THEN RAISE EXCEPTION 'Refusing to discard retained event or operator history' USING ERRCODE = '23514'; END IF;
        END $$;
        """;
}
