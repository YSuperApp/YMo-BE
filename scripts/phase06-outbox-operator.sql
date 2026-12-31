-- Operator-only DEV candidate. Never invoked by application or deploy.
-- All variables required; psql wrapper must verify exact DEV host/database/login/TLS before execution.
\set ON_ERROR_STOP on
BEGIN;
SELECT current_database()=:'expected_db' AND current_user=:'expected_role' AND :'confirm'='PHASE06_DEV_ONLY' AS target_ok,
 :'operation'='seed' AS seed, :'operation'='replay' AS replay, :'operation'='requeue' AS requeue, :'operation'='reconcile' AS reconcile \gset
\if :target_ok
\else
 SELECT 1/0 AS denied_target;
\endif
\if :reconcile
 SELECT count(*) FILTER (WHERE "DeliveredAt" IS NOT NULL) AS delivered,
        count(*) FILTER (WHERE "DeadAt" IS NOT NULL) AS dead,
        count(*) FILTER (WHERE "DeliveredAt" IS NULL AND "DeadAt" IS NULL) AS pending,
        count(*) FILTER (WHERE "LeaseUntil">clock_timestamp()) AS leased,
        coalesce(extract(epoch FROM clock_timestamp()-min("OccurredAt") FILTER
          (WHERE "DeliveredAt" IS NULL AND "DeadAt" IS NULL))::bigint,0) AS oldest_pending_seconds
 FROM public."HostNotificationOutbox";
\else
 -- Seed/replay fixed synthetic event only. Requeue is the exception: one reviewed existing dead event,
 -- never a blanket UPDATE; preserves prior attempt count and all immutable event fields.
 SELECT :'subject'::uuid <> '00000000-0000-0000-0000-000000000000'::uuid AND
   :'event'::uuid <> '00000000-0000-0000-0000-000000000000'::uuid AS valid_ids \gset
 \if :valid_ids
 \else
   SELECT 1/0 AS denied_id;
 \endif
 \if :seed
  WITH changed AS (
   INSERT INTO public."HostNotificationOutbox" ("EventId","Subject","OccurredAt","Attempts","NextAttemptAt")
   SELECT :'event'::uuid,:'subject'::uuid,date_trunc('second',clock_timestamp()),0,clock_timestamp()
   WHERE :'event'::uuid='a61d6de7-5bec-4cc8-91cb-54bef786b720'::uuid
   ON CONFLICT ("EventId") DO NOTHING RETURNING 1
  ) SELECT count(*)=1 AS changed FROM changed \gset
 \elif :replay
  -- Exactly once after first-attempt successful delivery; attempt counter is never reset.
  WITH changed AS (
   UPDATE public."HostNotificationOutbox" SET "DeliveredAt"=NULL,"NextAttemptAt"=clock_timestamp()
   WHERE "EventId"='a61d6de7-5bec-4cc8-91cb-54bef786b720'::uuid AND "EventId"=:'event'::uuid
     AND "Subject"=:'subject'::uuid AND "DeliveredAt" IS NOT NULL AND "DeadAt" IS NULL AND "Attempts"=1
     AND "LeaseId" IS NULL AND "LeaseUntil" IS NULL AND "OccurredAt">clock_timestamp()-interval '7 days'
   RETURNING 1
  ) SELECT count(*)=1 AS changed FROM changed \gset
 \elif :requeue
  WITH changed AS (
   UPDATE public."HostNotificationOutbox" SET "DeadAt"=NULL,"NextAttemptAt"=clock_timestamp()
   WHERE "EventId"=:'event'::uuid AND "Subject"=:'subject'::uuid
     AND "DeliveredAt" IS NULL AND "DeadAt" IS NOT NULL AND "Attempts" BETWEEN 1 AND 5
     AND "LeaseId" IS NULL AND "LeaseUntil" IS NULL AND "OccurredAt">clock_timestamp()-interval '7 days'
   RETURNING 1
  ) SELECT count(*)=1 AS changed FROM changed \gset
 \else
  SELECT 1/0 AS denied_operation;
 \endif
 \if :changed
   SELECT 'one event changed; inspect delivery and attempts before next action' AS outcome;
 \else
   SELECT 1/0 AS denied_or_no_change;
 \endif
\endif
COMMIT;
