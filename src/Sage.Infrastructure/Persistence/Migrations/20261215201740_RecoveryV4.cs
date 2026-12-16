using Microsoft.EntityFrameworkCore.Migrations;

namespace Sage.Infrastructure.Persistence.Migrations;

public partial class RecoveryV4 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
        CREATE TABLE sage.writer(singleton boolean PRIMARY KEY CHECK(singleton),epoch uuid NOT NULL);
        INSERT INTO sage.writer VALUES(true,gen_random_uuid());
        CREATE TABLE sage.deletion(
          id uuid PRIMARY KEY,workspace_id uuid NOT NULL,owner_id text NOT NULL,conversation_id uuid UNIQUE NOT NULL,
          created_at timestamptz NOT NULL DEFAULT now(),purged_at timestamptz,
          FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership);
        CREATE TABLE sage.operation(
          id uuid PRIMARY KEY REFERENCES sage.deletion, state text NOT NULL DEFAULT 'pending'
          CHECK(state IN ('pending','leased','completed','exhausted','cancelled')),
          due timestamptz NOT NULL DEFAULT now(), tries int NOT NULL DEFAULT 0 CHECK(tries BETWEEN 0 AND 3),
          fence uuid, revision bigint NOT NULL DEFAULT 1);
        CREATE INDEX due_work ON sage.operation(state,due);
        CREATE TABLE sage.processing_attempt(
          id uuid PRIMARY KEY,operation_id uuid NOT NULL REFERENCES sage.operation,number int NOT NULL,
          started_at timestamptz NOT NULL DEFAULT now(),expires_at timestamptz NOT NULL,
          finished_at timestamptz,result text,UNIQUE(operation_id,number));
        CREATE UNIQUE INDEX active_claim ON sage.processing_attempt(operation_id) WHERE finished_at IS NULL;
        GRANT SELECT,UPDATE(epoch) ON sage.writer TO sage_reader;
        GRANT SELECT,INSERT ON sage.deletion,sage.operation TO sage_reader;
        GRANT SELECT ON sage.processing_attempt TO sage_reader;
        GRANT USAGE ON SCHEMA sage TO sage_cleanup;
        GRANT SELECT, UPDATE ON sage.operation TO sage_cleanup;
        GRANT SELECT, INSERT, UPDATE ON sage.processing_attempt TO sage_cleanup;
        GRANT SELECT, UPDATE(purged_at) ON sage.deletion TO sage_cleanup;
        GRANT SELECT(id,deleted_at,owner_id,workspace_id),DELETE ON sage.conversation TO sage_cleanup;
        GRANT SELECT(conversation_id),DELETE ON sage.message,sage.attempt TO sage_cleanup;
        """);
    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException();
}
