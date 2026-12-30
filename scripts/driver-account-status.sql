START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229090100_AddLockedDriverStatus') THEN
    ALTER TABLE "DriverProfiles" DROP CONSTRAINT "CK_DriverProfiles_Status";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229090100_AddLockedDriverStatus') THEN
    ALTER TABLE "DriverProfiles" ADD CONSTRAINT "CK_DriverProfiles_Status" CHECK ("Status" BETWEEN 0 AND 6 AND (NOT "IsOnline" OR "Status" = 3));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229090100_AddLockedDriverStatus') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261229090100_AddLockedDriverStatus', '8.0.34');
    END IF;
END $EF$;
COMMIT;
