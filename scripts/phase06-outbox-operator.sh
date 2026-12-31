#!/usr/bin/env bash
# Run from a private operator terminal, never from deployment/runtime. No connection secret in args.
set -euo pipefail
[[ $# -eq 3 && "${GITHUB_ACTIONS:-}" != true ]] || { echo 'Private DEV operator only: seed|replay|requeue|reconcile event-id subject-id' >&2; exit 2; }
: "${YMO_VERIFIED_DEV_DIRECT_HOST:?confirm exact direct DEV host privately}"
: "${YMO_VERIFIED_DEV_DATABASE:?confirm exact DEV database privately}"
: "${YMO_VERIFIED_DEV_ROLE:?confirm exact existing operator role privately}"
[[ "${PGHOST:-}" == "$YMO_VERIFIED_DEV_DIRECT_HOST" && "${PGDATABASE:-}" == "$YMO_VERIFIED_DEV_DATABASE" &&
   "${PGUSER:-}" == "$YMO_VERIFIED_DEV_ROLE" && "${PGSSLMODE:-}" == verify-full &&
   "${YMO_OUTBOX_OPERATOR_APPROVAL:-}" == PHASE06_DEV_ONLY && -z "${PGSERVICE:-}" && -z "${PGHOSTADDR:-}" ]] ||
 { echo 'DENIED: explicit exact verified DEV connection and scope required' >&2; exit 2; }
# The reviewed direct host must be a specific real DEV DB endpoint, not a libpq multi-host/URI.
[[ "$PGHOST" =~ ^[a-zA-Z0-9.-]+$ && "$PGDATABASE" =~ ^[a-zA-Z0-9_-]+$ && "$PGUSER" =~ ^[a-zA-Z0-9_-]+$ ]] || exit 2
[[ "$1" =~ ^(seed|replay|requeue|reconcile)$ && "$2" =~ ^[0-9a-f-]{36}$ && "$3" =~ ^[0-9a-f-]{36}$ ]] || exit 2
exec psql -X -w --set=ON_ERROR_STOP=1 --set=expected_db="$PGDATABASE" --set=expected_role="$PGUSER" \
 --set=confirm=PHASE06_DEV_ONLY --set=operation="$1" --set=event="$2" --set=subject="$3" \
 --file="$(dirname "$0")/phase06-outbox-operator.sql"
