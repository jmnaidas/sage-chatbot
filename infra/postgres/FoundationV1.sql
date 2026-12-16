DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'sage') THEN
        CREATE SCHEMA sage;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS sage."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

CREATE TABLE sage.foundation (
    id integer NOT NULL,
    installation uuid NOT NULL,
    revision integer NOT NULL,
    token uuid NOT NULL DEFAULT (gen_random_uuid()),
    created_utc timestamp with time zone NOT NULL DEFAULT (CURRENT_TIMESTAMP),
    CONSTRAINT "PK_foundation" PRIMARY KEY (id),
    CONSTRAINT singleton CHECK (id = 1 AND revision = 1)
);

ALTER TABLE sage.foundation ADD CONSTRAINT installation_fk
    FOREIGN KEY (installation) REFERENCES sage_guard.target(installation);
INSERT INTO sage.foundation(id, installation, revision)
    SELECT 1, installation, 1 FROM sage_guard.target;
GRANT SELECT ON sage.foundation TO sage_reader;

INSERT INTO sage."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261214181821_FoundationV1', '10.0.12');
