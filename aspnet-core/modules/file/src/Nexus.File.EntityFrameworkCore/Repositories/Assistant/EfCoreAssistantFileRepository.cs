using Microsoft.EntityFrameworkCore;
using Nexus.File.Assistant;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Assistant;

public sealed class EfCoreAssistantFileRepository : IAssistantFileRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> databases;

    public EfCoreAssistantFileRepository(IDbContextProvider<FileDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<AssistantReceipt?> FindAsync(AssistantReceiptKey key, Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<AssistantReceipt>($"""
            SELECT id AS "Id", version_id AS "VersionId", client AS "Client", expires AS "ExpiresAt",
                   fingerprint AS "Fingerprint", cursor_offset AS "Offset",
                   CASE WHEN kind='Attachment' THEN payload::text END AS "Payload",
                   CASE WHEN kind='Statistics' THEN jsonb_array_length(payload) END AS "Total"
            FROM assistant_file_receipt
            WHERE tenant={key.Tenant} AND actor={key.Actor} AND kind={key.Kind} AND (id={id} OR request_id={key.RequestId})
            """).SingleOrDefaultAsync(ct);
    }

    public async Task AddAsync(AssistantReceiptKey key, AssistantReceipt receipt, byte[]? content, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO assistant_file_receipt
                (tenant,actor,kind,request_id,fingerprint,client,id,version_id,expires,payload,content,cursor_offset)
            VALUES ({key.Tenant},{key.Actor},{key.Kind},{key.RequestId},{receipt.Fingerprint},{receipt.Client},
                {receipt.Id},{receipt.VersionId},{receipt.ExpiresAt},{receipt.Payload}::jsonb,{content},CASE WHEN {key.Kind}='Statistics' THEN 0 END)
            ON CONFLICT (tenant, actor, kind, request_id) DO NOTHING
            """, ct);
    }

    public async Task<byte[]> ContentAsync(Guid tenant, Guid actor, Guid file, Guid version, long now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<byte[]>($"""
            SELECT content AS "Value" FROM assistant_file_receipt
            WHERE tenant={tenant} AND actor={actor} AND kind='Attachment' AND id={file}
              AND version_id={version} AND expires>{now} AND content IS NOT NULL
            """).SingleAsync(ct);
    }

    public async Task<long> SnapshotTimeAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // The first statement pins the repeatable-read snapshot, after connection acquisition.
        return await db.Database.SqlQuery<long>($"""
            SELECT floor(extract(epoch FROM clock_timestamp()) * 1000)::bigint AS "Value"
            """).SingleAsync(ct);
    }

    public async Task<bool> HasDirectoriesAsync(Guid[] directories, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Directories.CountAsync(d => directories.Contains(d.Id), ct) == 2;
    }

    public async Task<FrozenCsv[]> FreezeAsync(Guid[] directories, (Guid File, Guid Version)[] grants, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var files = grants.Select(g => g.File).ToArray();
        var versions = grants.Select(g => g.Version).ToArray();
        return await db.Database.SqlQuery<FrozenCsv>($"""
            SELECT f."Id" AS "FileId", v."Id" AS "VersionId", array_agg(d."DirectoryId") AS "Directories"
            FROM unnest({files}, {versions}) AS allowed(file_id,version_id)
            JOIN "Files" f ON f."Id"=allowed.file_id AND f."CurrentVersionId"=allowed.version_id AND NOT f."IsDeleted"
            JOIN "FileVersions" v ON v."Id"=allowed.version_id AND v."FileId"=f."Id"
            JOIN "FileDirectories" d ON d."FileId"=f."Id"
            WHERE v."ContentType"='text/csv' AND d."DirectoryId"=ANY({directories})
            GROUP BY f."Id", v."Id" ORDER BY f."Id" LIMIT 10001
            """).ToArrayAsync(ct);
    }

    // The caller has matched the receipt to its tenant, actor, client and source
    // in this same repeatable-read transaction. Verify every item before paging.
    public async Task<bool> RetainedAsync(Guid id, (Guid File, Guid Version)[] grants, Guid? file, Guid? version, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var files = grants.Select(g => g.File).ToArray();
        var versions = grants.Select(g => g.Version).ToArray();
        return await db.Database.SqlQuery<bool>($"""
            WITH frozen AS (
                SELECT (item->>'FileId')::uuid AS fid, (item->>'VersionId')::uuid AS vid,
                       ARRAY(SELECT jsonb_array_elements_text(item->'Directories')::uuid) AS dirs,
                       lag((item->>'FileId')::uuid) OVER (ORDER BY n) AS previous
                FROM assistant_file_receipt, jsonb_array_elements(payload) WITH ORDINALITY AS items(item,n)
                WHERE id={id} AND kind='Statistics'
            )
            SELECT count(*)=(SELECT count(*) FROM frozen)
                AND ({file.HasValue}=false OR bool_or(fid={file.GetValueOrDefault()} AND vid={version.GetValueOrDefault()})) IS TRUE
                AS "Value"
            FROM frozen
            JOIN unnest({files},{versions}) AS allowed(f,v) ON fid=f AND vid=v
            JOIN "Files" ON "Files"."Id"=fid AND NOT "Files"."IsDeleted"
            JOIN "FileVersions" ON "FileVersions"."Id"=vid AND "FileVersions"."FileId"=fid
              AND "FileVersions"."ContentType"='text/csv'
            WHERE (previous IS NULL OR previous<fid) AND cardinality(dirs) BETWEEN 1 AND 2
              AND cardinality(dirs)=(SELECT count(DISTINCT "DirectoryId") FROM "FileDirectories"
                  WHERE "FileId"=fid AND "DirectoryId"=ANY(dirs))
            """).SingleAsync(ct);
    }

    public async Task<FrozenCsv[]> PageAsync(Guid id, int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<FrozenCsv>($"""
            SELECT (item->>'FileId')::uuid AS "FileId", (item->>'VersionId')::uuid AS "VersionId",
                   ARRAY(SELECT jsonb_array_elements_text(item->'Directories')::uuid) AS "Directories"
            FROM assistant_file_receipt, jsonb_array_elements(payload) WITH ORDINALITY AS items(item,n)
            WHERE id={id} AND kind='Statistics'
            ORDER BY n OFFSET {offset} LIMIT {size}
            """).ToArrayAsync(ct);
    }

    public async Task<bool> AdvanceAsync(Guid tenant, Guid actor, Guid id, int offset, int next, long now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assistant_file_receipt SET cursor_offset={next}
            WHERE tenant={tenant} AND actor={actor} AND id={id} AND kind='Statistics'
              AND cursor_offset={offset} AND expires>{now}
            """, ct) == 1;
    }

    public async Task<Guid[]> ExpireAsync(Guid tenant, string kind, long now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // Every private object has its own bytea. Keep only the minimal receipt and
        // register permanent retirement atomically with the deletion of the bytes.
        return await db.Database.SqlQuery<Guid>($"""
            WITH due AS (
                SELECT id FROM assistant_file_receipt
                WHERE tenant={tenant} AND kind={kind} AND expires<={now} AND payload IS NOT NULL
                ORDER BY expires LIMIT 100 FOR UPDATE SKIP LOCKED
            ), expired AS (
                UPDATE assistant_file_receipt r SET payload=NULL, content=NULL, cursor_offset=NULL
                FROM due WHERE r.id=due.id RETURNING r.tenant, r.id, r.version_id
            ), retired AS (
                INSERT INTO retired_file_version (tenant, file_id, version_id)
                SELECT tenant::text, id, version_id FROM expired WHERE version_id IS NOT NULL
            )
            SELECT coalesce(version_id, id) AS "Value" FROM expired
            """).ToArrayAsync(ct);
    }
}
