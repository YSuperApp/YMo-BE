#!/usr/bin/env bash
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && "${CI_POSTGRES_CONTAINER:-}" =~ ^[0-9a-f]{64}$ ]] || exit 2
db=phase06_operator_ci
d=(docker exec -i "$CI_POSTGRES_CONTAINER")
"${d[@]}" createdb -U ymo_test "$db"
p() { "${d[@]}" psql -X -U ymo_test -d "$db" -v ON_ERROR_STOP=1 "$@"; }
trap '"${d[@]}" dropdb -U ymo_test --if-exists "$db"' EXIT
p -c 'CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY,"ProductVersion" varchar(32) NOT NULL)'
p < artifacts/phase06-host-notification/host-notification.sql
event=a61d6de7-5bec-4cc8-91cb-54bef786b720
subject=06cb4205-2f70-4eeb-b11c-309a9846aa03
other=06cb4205-2f70-4eeb-b11c-309a9846aa04
op() { p -v expected_db="$db" -v expected_role=ymo_test -v confirm=PHASE06_DEV_ONLY -v operation="$1" -v event="$2" -v subject="$3" < scripts/phase06-outbox-operator.sql; }
deny() { if "$@" >/dev/null 2>&1; then echo 'FAIL: unexpected operation success'; exit 1; fi; }
deny op seed "$other" "$subject"
op seed "$event" "$subject"
deny op seed "$event" "$subject"
deny op seed "$event" "$other"
deny op replay "$event" "$subject"
p -c 'UPDATE "HostNotificationOutbox" SET "Attempts"=1,"DeliveredAt"=now()'
deny op replay "$event" "$other"
op replay "$event" "$subject"
deny op replay "$event" "$subject"
p -c 'UPDATE "HostNotificationOutbox" SET "Attempts"=2,"DeliveredAt"=now()'
deny op replay "$event" "$subject"
p -c 'UPDATE "HostNotificationOutbox" SET "DeliveredAt"=NULL,"DeadAt"=now()'
op requeue "$event" "$subject"
deny op requeue "$event" "$subject"
p -c 'UPDATE "HostNotificationOutbox" SET "Attempts"=6,"DeadAt"=now()'
deny op requeue "$event" "$subject"
op reconcile "$event" "$subject"
[[ "$(p -Atc 'SELECT count(*) FROM "HostNotificationOutbox"')" == 1 ]]
[[ "$(p -Atc 'SELECT "Attempts" FROM "HostNotificationOutbox"')" == 6 ]]
[[ "$(p -Atc 'SELECT count(*) FROM "HostNotificationOutbox" WHERE "DeadAt" IS NOT NULL')" == 1 ]]
echo 'PASS operator fixed synthetic seed, scope/duplicate/replay rejection, bounded dead-letter replay and aggregate reconciliation'
