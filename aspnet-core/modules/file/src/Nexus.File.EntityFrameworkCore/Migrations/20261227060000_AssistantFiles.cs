using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Nexus.File.EntityFrameworkCore.Migrations;

[DbContext(typeof(FileDbContext))]
[Migration("20261227060000_AssistantFiles")]
public sealed class AssistantFiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE assistant_file_receipt (
                id uuid PRIMARY KEY, tenant uuid NOT NULL, actor uuid NOT NULL, kind text NOT NULL,
                request_id uuid NOT NULL, fingerprint text NOT NULL, client text NOT NULL,
                version_id uuid UNIQUE, expires bigint NOT NULL, payload jsonb, content bytea, cursor_offset int,
                UNIQUE (tenant, actor, kind, request_id),
                CHECK (kind IN ('Attachment', 'Statistics')),
                CHECK ((kind='Attachment') = (version_id IS NOT NULL)),
                CHECK ((payload IS NULL AND content IS NULL AND cursor_offset IS NULL)
                    OR (payload IS NOT NULL AND
                        ((kind='Attachment' AND content IS NOT NULL AND octet_length(content) BETWEEN 1 AND 1048576
                            AND cursor_offset IS NULL)
                        OR (kind='Statistics' AND content IS NULL AND cursor_offset IS NOT NULL))))
            );
            CREATE INDEX assistant_file_expiry ON assistant_file_receipt (tenant, kind, expires) WHERE payload IS NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("回退保留防重凭据及过期补扫。");
    }
}
