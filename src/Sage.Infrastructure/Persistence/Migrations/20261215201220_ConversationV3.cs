using Microsoft.EntityFrameworkCore.Migrations;

namespace Sage.Infrastructure.Persistence.Migrations;

public partial class ConversationV3 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE sage.conversation(
          id uuid PRIMARY KEY, workspace_id uuid NOT NULL, owner_id text NOT NULL, create_key uuid NOT NULL,
          title text NOT NULL CHECK(length(btrim(title)) BETWEEN 1 AND 120), mode text NOT NULL, scope text NOT NULL,
          created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
          deleted_at timestamptz, next_ordinal bigint NOT NULL DEFAULT 1, revision bigint NOT NULL DEFAULT 1,
          CHECK ((mode='general' AND scope='') OR (mode='knowledge' AND scope='synthetic-m1b-v1')),
          FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership,
          UNIQUE(workspace_id,owner_id,id), UNIQUE(owner_id,create_key)
        );
        CREATE INDEX recent ON sage.conversation(workspace_id,owner_id,updated_at DESC,id DESC) WHERE deleted_at IS NULL;
        CREATE TABLE sage.receipt(
          owner_id text NOT NULL, request_id uuid NOT NULL, workspace_id uuid NOT NULL, conversation_id uuid NOT NULL,
          outcome text NOT NULL, PRIMARY KEY(owner_id,request_id),
          FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership
        );
        CREATE TABLE sage.attempt(
          id uuid PRIMARY KEY, owner_id text NOT NULL, workspace_id uuid NOT NULL, conversation_id uuid NOT NULL,
          request_id uuid NOT NULL, session_hash text NOT NULL, epoch uuid NOT NULL,
          state text NOT NULL CHECK(state IN ('accepted','running','cancel_requested','completed','cancelled','interrupted','failed')),
          lease timestamptz NOT NULL DEFAULT now()+interval '30 seconds',
          provider text NOT NULL, model text NOT NULL, embedding text NOT NULL, simulated boolean NOT NULL,
          policy text NOT NULL DEFAULT 'm1b-preview', corpus text NOT NULL, origin text NOT NULL DEFAULT 'pending',
          accepted_at timestamptz NOT NULL DEFAULT now(), first_at timestamptz, cancelled_at timestamptz,
          finished_at timestamptz, failure text, revision bigint NOT NULL DEFAULT 1,
          UNIQUE(owner_id,request_id), UNIQUE(workspace_id,owner_id,conversation_id,id),
          FOREIGN KEY(owner_id,request_id) REFERENCES sage.receipt,
          FOREIGN KEY(workspace_id,owner_id,conversation_id) REFERENCES sage.conversation(workspace_id,owner_id,id)
        );
        CREATE UNIQUE INDEX active_owner ON sage.attempt(owner_id) WHERE finished_at IS NULL;
        CREATE UNIQUE INDEX active_parent ON sage.attempt(conversation_id) WHERE finished_at IS NULL;
        CREATE INDEX expiry ON sage.attempt(state,lease);
        CREATE TABLE sage.message(
          id uuid PRIMARY KEY, workspace_id uuid NOT NULL, owner_id text NOT NULL, conversation_id uuid NOT NULL,
          attempt_id uuid NOT NULL, ordinal bigint NOT NULL, role text NOT NULL CHECK(role IN ('user','assistant')),
          body text NOT NULL, state text NOT NULL CHECK(state IN ('accepted','running','completed','cancelled','interrupted','failed')),
          created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(), revision bigint NOT NULL DEFAULT 1,
          FOREIGN KEY(workspace_id,owner_id,conversation_id,attempt_id) REFERENCES sage.attempt(workspace_id,owner_id,conversation_id,id),
          UNIQUE(conversation_id,ordinal), UNIQUE(attempt_id,role), UNIQUE(workspace_id,owner_id,conversation_id,id,role)
        );
        CREATE TABLE sage.citation(
          workspace_id uuid NOT NULL, owner_id text NOT NULL, conversation_id uuid NOT NULL, message_id uuid NOT NULL,
          role text NOT NULL DEFAULT 'assistant' CHECK(role='assistant'), position int NOT NULL,
          corpus text NOT NULL, chunk_id text NOT NULL, version text NOT NULL, source text NOT NULL, title text NOT NULL,
          excerpt text NOT NULL, digest text NOT NULL, PRIMARY KEY(message_id,position), UNIQUE(message_id,corpus,chunk_id),
          FOREIGN KEY(workspace_id,owner_id,conversation_id,message_id,role)
            REFERENCES sage.message(workspace_id,owner_id,conversation_id,id,role) ON DELETE CASCADE
        );
        GRANT SELECT, INSERT ON sage.conversation,sage.message,sage.receipt,sage.attempt,sage.citation TO sage_reader;
        GRANT UPDATE(title,updated_at,deleted_at,next_ordinal,revision) ON sage.conversation TO sage_reader;
        GRANT UPDATE(body,state,updated_at,revision) ON sage.message TO sage_reader;
        GRANT UPDATE(outcome) ON sage.receipt TO sage_reader;
        GRANT UPDATE(state,lease,first_at,cancelled_at,finished_at,failure,revision,origin) ON sage.attempt TO sage_reader;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException();
}
