using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FoundationV1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "foundation",
                schema: "sage",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    installation = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    created_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_foundation", x => x.id);
                    table.CheckConstraint("singleton", "id = 1 AND revision = 1");
                });
            migrationBuilder.Sql("""
                ALTER TABLE sage.foundation ADD CONSTRAINT installation_fk
                    FOREIGN KEY (installation) REFERENCES sage_guard.target(installation);
                INSERT INTO sage.foundation(id, installation, revision)
                    SELECT 1, installation, 1 FROM sage_guard.target;
                GRANT SELECT ON sage.foundation TO sage_reader;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Foundation is forward-only.");
    }
}
