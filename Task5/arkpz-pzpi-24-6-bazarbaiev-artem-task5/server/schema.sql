CREATE TABLE "Accounts" (
    "Id" uuid NOT NULL,
    "Blocked" boolean NOT NULL,
    "Name" text NOT NULL,
    "KeyHash" text NOT NULL,
    CONSTRAINT "PK_Accounts" PRIMARY KEY ("Id")
);


CREATE TABLE "Events" (
    "Id" uuid NOT NULL,
    "AtUtc" timestamp with time zone NOT NULL,
    "Action" text NOT NULL,
    "Target" uuid,
    CONSTRAINT "PK_Events" PRIMARY KEY ("Id")
);


CREATE TABLE "Policies" (
    "Id" uuid NOT NULL,
    "MinDays" integer NOT NULL,
    "Horizon" integer NOT NULL,
    CONSTRAINT "PK_Policies" PRIMARY KEY ("Id")
);


CREATE TABLE "Scales" (
    "Id" uuid NOT NULL,
    "Disabled" boolean NOT NULL,
    "OwnerId" uuid NOT NULL,
    "Label" text NOT NULL,
    "KeyHash" text NOT NULL,
    CONSTRAINT "PK_Scales" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Scales_Accounts_OwnerId" FOREIGN KEY ("OwnerId") REFERENCES "Accounts" ("Id") ON DELETE CASCADE
);


CREATE TABLE "Memberships" (
    "AccountId" uuid NOT NULL,
    "ScaleId" uuid NOT NULL,
    CONSTRAINT "PK_Memberships" PRIMARY KEY ("AccountId", "ScaleId"),
    CONSTRAINT "FK_Memberships_Accounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES "Accounts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_Memberships_Scales_ScaleId" FOREIGN KEY ("ScaleId") REFERENCES "Scales" ("Id") ON DELETE CASCADE
);


CREATE TABLE "Sessions" (
    "Id" uuid NOT NULL,
    "AccountId" uuid NOT NULL,
    "ScaleId" uuid NOT NULL,
    "StartedUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Sessions" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Sessions_Memberships_AccountId_ScaleId" FOREIGN KEY ("AccountId", "ScaleId") REFERENCES "Memberships" ("AccountId", "ScaleId") ON DELETE RESTRICT
);


CREATE TABLE "Readings" (
    "Id" uuid NOT NULL,
    "WeighingId" uuid NOT NULL,
    "Kg" numeric(6,3) NOT NULL,
    "TakenUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Readings" PRIMARY KEY ("Id"),
    CONSTRAINT mass_range CHECK ("Kg" > 0 AND "Kg" <= 300),
    CONSTRAINT "FK_Readings_Sessions_WeighingId" FOREIGN KEY ("WeighingId") REFERENCES "Sessions" ("Id") ON DELETE CASCADE
);


CREATE UNIQUE INDEX "IX_Accounts_KeyHash" ON "Accounts" ("KeyHash");


CREATE INDEX "IX_Memberships_ScaleId" ON "Memberships" ("ScaleId");


CREATE UNIQUE INDEX "IX_Readings_WeighingId" ON "Readings" ("WeighingId");


CREATE UNIQUE INDEX "IX_Scales_KeyHash" ON "Scales" ("KeyHash");


CREATE INDEX "IX_Scales_OwnerId" ON "Scales" ("OwnerId");


CREATE INDEX "IX_Sessions_AccountId_ScaleId" ON "Sessions" ("AccountId", "ScaleId");


CREATE INDEX "IX_Sessions_AccountId_StartedUtc" ON "Sessions" ("AccountId", "StartedUtc");


