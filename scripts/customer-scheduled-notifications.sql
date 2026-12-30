START TRANSACTION;

CREATE TABLE "CustomerNotification" (
    "Id" uuid NOT NULL,
    "TripId" uuid NOT NULL,
    "CustomerIssuer" character varying(256) NOT NULL,
    "CustomerSubject" character varying(256) NOT NULL,
    "Kind" character varying(32) NOT NULL,
    "Title" character varying(200) NOT NULL,
    "Body" character varying(1000) NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "ReadAt" timestamp with time zone,
    CONSTRAINT "PK_CustomerNotification" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CustomerNotification_DispatchTrips_TripId" FOREIGN KEY ("TripId") REFERENCES "DispatchTrips" ("Id") ON DELETE RESTRICT
);

CREATE TABLE "CustomerPushDevice" (
    "Id" uuid NOT NULL,
    "CustomerIssuer" character varying(256) NOT NULL,
    "CustomerSubject" character varying(256) NOT NULL,
    "Kind" character varying(8) NOT NULL,
    "Fingerprint" character varying(64) NOT NULL,
    "Endpoint" character varying(2048) NOT NULL,
    "P256dh" character varying(128),
    "Auth" character varying(64),
    "Active" boolean NOT NULL,
    "RegisteredAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_CustomerPushDevice" PRIMARY KEY ("Id")
);

CREATE TABLE "CustomerPushDelivery" (
    "Id" uuid NOT NULL,
    "NotificationId" uuid NOT NULL,
    "DeviceId" uuid NOT NULL,
    "Status" character varying(16) NOT NULL,
    "Attempts" integer NOT NULL,
    "NextAttemptAt" timestamp with time zone NOT NULL,
    "TicketId" character varying(200),
    CONSTRAINT "PK_CustomerPushDelivery" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CustomerPushDelivery_CustomerNotification_NotificationId" FOREIGN KEY ("NotificationId") REFERENCES "CustomerNotification" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_CustomerPushDelivery_CustomerPushDevice_DeviceId" FOREIGN KEY ("DeviceId") REFERENCES "CustomerPushDevice" ("Id") ON DELETE RESTRICT
);

CREATE INDEX "IX_DispatchTrips_Status_ScheduledPickupAt" ON "DispatchTrips" ("Status", "ScheduledPickupAt") WHERE "BookingQuoteNonce" IS NOT NULL AND "ScheduledPickupAt" IS NOT NULL;

CREATE INDEX "IX_CustomerNotification_CustomerIssuer_CustomerSubject_Created~" ON "CustomerNotification" ("CustomerIssuer", "CustomerSubject", "CreatedAt");

CREATE UNIQUE INDEX "IX_CustomerNotification_TripId_Kind" ON "CustomerNotification" ("TripId", "Kind");

CREATE INDEX "IX_CustomerPushDelivery_DeviceId" ON "CustomerPushDelivery" ("DeviceId");

CREATE UNIQUE INDEX "IX_CustomerPushDelivery_NotificationId_DeviceId" ON "CustomerPushDelivery" ("NotificationId", "DeviceId");

CREATE INDEX "IX_CustomerPushDelivery_Status_NextAttemptAt" ON "CustomerPushDelivery" ("Status", "NextAttemptAt");

CREATE INDEX "IX_CustomerPushDevice_CustomerIssuer_CustomerSubject" ON "CustomerPushDevice" ("CustomerIssuer", "CustomerSubject");

CREATE UNIQUE INDEX "IX_CustomerPushDevice_Fingerprint" ON "CustomerPushDevice" ("Fingerprint") WHERE "Active";

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261229020313_CustomerScheduledNotifications', '8.0.34');

COMMIT;
