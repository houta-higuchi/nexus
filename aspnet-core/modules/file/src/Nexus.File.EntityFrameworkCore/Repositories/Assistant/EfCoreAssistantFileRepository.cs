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

    public async Task<AssistantReceipt?> FindAsync(Guid tenant, Guid actor, string kind, Guid requestId, Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<AssistantReceipt>($"""
            SELECT id AS "Id", version_id AS "VersionId", client AS "Client", expires AS "ExpiresAt",
                   fingerprint AS "Fingerprint", payload::text AS "Payload", cursor_offset AS "Offset"
            FROM assistant_file_receipt
            WHERE tenant={tenant} AND actor={actor} AND kind={kind} AND (id={id} OR request_id={requestId})
            """).SingleOrDefaultAsync(ct);
    }

    public async Task AddAsync(Guid tenant, Guid actor, string kind, Guid requestId, string fingerprint, string client,
        Guid id, Guid? version, long expires, string payload, byte[]? content, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO assistant_file_receipt
                (tenant,actor,kind,request_id,fingerprint,client,id,version_id,expires,payload,content,cursor_offset)
            VALUES ({tenant},{actor},{kind},{requestId},{fingerprint},{client},{id},{version},{expires},
                {payload}::jsonb,{content},CASE WHEN {kind}='Statistics' THEN 0 END)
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

    public async Task<bool> RetainedAsync(FrozenCsv[] items, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var links = items.SelectMany(i => i.Directories.Select(d => (i.FileId, i.VersionId, Directory: d))).ToArray();
        var files = links.Select(g => g.FileId).ToArray();
        var versions = links.Select(g => g.VersionId).ToArray();
        var directories = links.Select(g => g.Directory).ToArray();
        return await db.Database.SqlQuery<bool>($"""
            SELECT (count(*)={links.Length}) AS "Value"
            FROM unnest({files}, {versions}, {directories}) AS frozen(file_id,version_id,directory_id)
            JOIN "Files" f ON f."Id"=frozen.file_id AND NOT f."IsDeleted"
            JOIN "FileVersions" v ON v."Id"=frozen.version_id AND v."FileId"=f."Id" AND v."ContentType"='text/csv'
            JOIN "FileDirectories" d ON d."FileId"=f."Id" AND d."DirectoryId"=frozen.directory_id
            """).SingleAsync(ct);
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
