BEGIN;
REVOKE ALL ON DATABASE @DB@ FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
CREATE ROLE sage_reader NOLOGIN;
CREATE ROLE @RUN@ LOGIN PASSWORD '@RP@' IN ROLE sage_reader;
CREATE ROLE @MIG@ LOGIN PASSWORD '@MP@';
GRANT CONNECT ON DATABASE @DB@ TO @RUN@, @MIG@;
ALTER DATABASE @DB@ SET search_path = pg_catalog;
CREATE SCHEMA sage_guard;
CREATE SCHEMA sage AUTHORIZATION @MIG@;
CREATE TABLE sage_guard.target (
  singleton boolean PRIMARY KEY CHECK (singleton),
  installation uuid NOT NULL UNIQUE,
  environment text NOT NULL,
  db text NOT NULL
);
INSERT INTO sage_guard.target VALUES(true,'@ID@','@ENV@',current_database());
GRANT USAGE ON SCHEMA sage_guard TO @MIG@, sage_reader;
GRANT SELECT ON sage_guard.target TO @MIG@, sage_reader;
GRANT REFERENCES(installation) ON sage_guard.target TO @MIG@;
GRANT USAGE ON SCHEMA sage TO sage_reader;
COMMIT;
