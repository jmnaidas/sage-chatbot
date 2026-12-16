using Microsoft.EntityFrameworkCore.Migrations;
namespace Sage.Infrastructure.Persistence.Migrations;
public partial class LibraryV5:Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
ALTER TABLE sage.conversation DROP CONSTRAINT conversation_check;
ALTER TABLE sage.conversation ADD CONSTRAINT fixed_scope CHECK (
 (mode='general' AND scope='') OR (mode='knowledge' AND
 (scope='synthetic-m1b-v1' OR scope ~ '^kb:[a-f0-9]{32}$')));
CREATE TABLE sage.library(
 id uuid PRIMARY KEY,workspace_id uuid NOT NULL,owner_id text NOT NULL,name text NOT NULL CHECK(length(name) BETWEEN 1 AND 100),
 description text NOT NULL DEFAULT '',deleted_at timestamptz,revision bigint NOT NULL DEFAULT 0,
 UNIQUE(workspace_id,owner_id,id),FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership);
CREATE UNIQUE INDEX library_names ON sage.library(workspace_id,lower(name)) WHERE deleted_at IS NULL;
CREATE TABLE sage.document(
 id uuid PRIMARY KEY,library_id uuid NOT NULL REFERENCES sage.library,active uuid,latest uuid NOT NULL,
 deleted_at timestamptz,created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX document_library ON sage.document(library_id);
CREATE TABLE sage.edition(
 id uuid PRIMARY KEY,document_id uuid NOT NULL REFERENCES sage.document ON DELETE CASCADE,
 number int NOT NULL,filename text NOT NULL,kind text NOT NULL,hash text NOT NULL,content bytea NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(),UNIQUE(document_id,number),
 CHECK(octet_length(content) BETWEEN 1 AND 20971520));
CREATE TABLE sage.build(
 id uuid PRIMARY KEY,edition_id uuid NOT NULL REFERENCES sage.edition ON DELETE CASCADE,
 state text NOT NULL DEFAULT 'queued' CHECK(state IN ('queued','processing','ready','failed','cancelled','superseded')),
 tries integer NOT NULL DEFAULT 0 CHECK(tries BETWEEN 0 AND 3),due timestamptz NOT NULL DEFAULT now(),
 fence uuid,profile text,stage text NOT NULL DEFAULT 'uploaded',reason text,created_at timestamptz NOT NULL DEFAULT now(),
 pipeline text NOT NULL DEFAULT 'extract1-window1800-overlap240');
CREATE INDEX build_due ON sage.build(state,due);
CREATE TABLE sage.passage(
 id uuid PRIMARY KEY,build_id uuid NOT NULL REFERENCES sage.build ON DELETE CASCADE,
 position int NOT NULL,locator text NOT NULL,body text NOT NULL,embedding sage_vector.vector(768) NOT NULL,
 UNIQUE(build_id,position));
CREATE TABLE sage.topic(
 id uuid PRIMARY KEY,owner_id text NOT NULL,workspace_id uuid NOT NULL,name text NOT NULL,
 preference text NOT NULL DEFAULT '',language text NOT NULL DEFAULT '',library_id uuid,
 pinned boolean NOT NULL DEFAULT false,rank int NOT NULL DEFAULT 0,uses int NOT NULL DEFAULT 0,last_used timestamptz,
 preset boolean NOT NULL DEFAULT false,UNIQUE(workspace_id,owner_id,id),
 FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership,
 FOREIGN KEY(workspace_id,owner_id,library_id) REFERENCES sage.library(workspace_id,owner_id,id));
CREATE UNIQUE INDEX topic_names ON sage.topic(workspace_id,lower(name));
CREATE TABLE sage.personalization(
 workspace_id uuid PRIMARY KEY,owner_id text NOT NULL,suggestions boolean NOT NULL DEFAULT false,
 FOREIGN KEY(workspace_id,owner_id) REFERENCES sage.membership);
ALTER TABLE sage.conversation ADD COLUMN topic_id uuid;
ALTER TABLE sage.conversation ADD FOREIGN KEY(workspace_id,owner_id,topic_id) REFERENCES sage.topic(workspace_id,owner_id,id);
ALTER TABLE sage.citation ADD COLUMN document_id uuid, ADD COLUMN edition_id uuid, ADD COLUMN build_id uuid, ADD COLUMN locator text;
GRANT SELECT,INSERT,UPDATE ON sage.library,sage.document,sage.build,sage.personalization,sage.topic TO sage_reader;
GRANT SELECT,INSERT ON sage.edition TO sage_reader;
GRANT SELECT ON sage.passage TO sage_reader;
GRANT DELETE ON sage.topic TO sage_reader;
GRANT UPDATE(topic_id) ON sage.conversation TO sage_reader;
GRANT UPDATE(excerpt,title,source,locator) ON sage.citation TO sage_reader;
GRANT SELECT ON sage.library,sage.document,sage.edition,sage.build TO sage_cleanup;
GRANT UPDATE(active) ON sage.document TO sage_cleanup;
GRANT UPDATE(revision) ON sage.library TO sage_cleanup;
GRANT UPDATE ON sage.build TO sage_cleanup;
GRANT SELECT,INSERT,DELETE ON sage.passage TO sage_cleanup;
GRANT DELETE ON sage.edition TO sage_cleanup;
GRANT SELECT(finished_at) ON sage.attempt TO sage_cleanup;
""");
    protected override void Down(MigrationBuilder migrationBuilder)=>throw new NotSupportedException();
}
