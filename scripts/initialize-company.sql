-- Explicit single-company starter; requires migrations. Never replace retained identity.
BEGIN;
SELECT pg_advisory_xact_lock(739124610);
DO $$
BEGIN
    IF (SELECT count(DISTINCT company_id) FROM onboarding.onboarding) > 1 THEN
        RAISE EXCEPTION 'Multiple onboarding companies exist; automatic company initialization is unsafe';
    END IF;
    IF EXISTS (SELECT 1 FROM onboarding.onboarding o
        JOIN onboarding.local_company_binding b ON b.id = 1 WHERE o.company_id <> b.company_id) THEN
        RAISE EXCEPTION 'Onboarding history conflicts with the retained database company';
    END IF;
END $$;
INSERT INTO onboarding.local_company_binding (id, company_id)
SELECT 1, COALESCE((SELECT company_id FROM onboarding.onboarding LIMIT 1), gen_random_uuid())
ON CONFLICT (id) DO NOTHING;
SELECT company_id AS database_company FROM onboarding.local_company_binding;
COMMIT;
