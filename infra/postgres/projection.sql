BEGIN;
CREATE VIEW sage_guard.migrations AS SELECT "MigrationId" FROM sage."__EFMigrationsHistory";
GRANT SELECT ON sage_guard.migrations TO sage_reader;
COMMIT;
