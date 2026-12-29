START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229090000_AddDriverOfficeRegistrationPermission') THEN
    CREATE OR REPLACE FUNCTION ymo_admin_permissions_valid(document jsonb) RETURNS boolean
    LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
        SELECT CASE WHEN jsonb_typeof(document) <> 'array' THEN false ELSE
            NOT EXISTS (
                SELECT 1 FROM jsonb_array_elements(document) AS elements(item)
                WHERE jsonb_typeof(item) <> 'string' OR item #>> '{}' NOT IN (
                    'drivers.view', 'drivers.documents.review', 'drivers.vehicles.review',
                    'drivers.review', 'drivers.notifications.send', 'drivers.office.register'))
            AND jsonb_array_length(document) =
                (SELECT count(DISTINCT item) FROM jsonb_array_elements(document) AS elements(item))
        END
    $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229090000_AddDriverOfficeRegistrationPermission') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261229090000_AddDriverOfficeRegistrationPermission', '8.0.34');
    END IF;
END $EF$;
COMMIT;
