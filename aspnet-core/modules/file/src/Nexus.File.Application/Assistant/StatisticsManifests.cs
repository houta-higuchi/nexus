using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualBasic.FileIO;
using Nexus.File.FileReads;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Assistant;

public sealed class StatisticsManifests : ITransientDependency
{
    private const string Kind = "Statistics";
    private const string Rule = "synthetic-temperature-v1";
    private readonly IConfiguration config;
    private readonly IAssistantFileRepository files;
    private readonly FileVersionReader reader;
    private readonly TimeProvider clock;

    public StatisticsManifests(IConfiguration settings, IAssistantFileRepository files, FileVersionReader reader,
        TimeProvider clock)
    {
        config = settings.GetSection("File:Authorization:" + Kind);
        this.files = files;
        this.reader = reader;
        this.clock = clock;
    }

    internal async Task<AssistantFileDto> FreezeAsync(AssistantFileCall request, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var call = access.Call;
        var requestId = call.GetProperty("requestId").GetGuid();
        var directories = call.GetProperty("directoryIds").Deserialize<Guid[]>()!;
        var fingerprint = Source(call.GetProperty("scopeId").GetString(), call.GetProperty("sourceRevision").GetString(),
            directories, access);
        // The first query establishes the repeatable-read snapshot for this cutoff.
        var cutoff = Now();
        var row = await files.FindAsync(access.Tenant, access.Actor, Kind, requestId, Guid.Empty, ct);
        if (row != null && row.Client != access.Client) throw new AssistantFileFailure(404);
        if (row != null && row.Fingerprint != fingerprint) throw new AssistantFileFailure(409);
        await RequireSourceAsync(fingerprint, access, ct);
        if (row != null)
        {
            var existing = await RecheckAsync(row, access, ct);
            return Header(row.Id, row.ExpiresAt, existing.Length);
        }

        var allowed = access.StatisticsGrants();
        var items = await files.FreezeAsync(directories, allowed.ToArray(), ct);
        if (!FrozenCsv.IsComplete(items)) throw new AssistantFileFailure(409);
        var id = Guid.NewGuid();
        var expires = cutoff + 900000;
        await files.AddAsync(access.Tenant, access.Actor, Kind, requestId, fingerprint, access.Client, id, null,
            expires, JsonSerializer.Serialize(items), null, ct);
        return Header(id, expires, items.Length);
    }

    private static AssistantFileDto Header(Guid id, long expiresAt, int total) =>
        new AssistantFileDto(expiresAt, JsonSerializer.SerializeToElement(new { id, cutoff = expiresAt - 900000, expiresAt, total }));

    internal async Task<AssistantFileDto> CheckAsync(AssistantFileCall request, CancellationToken ct)
    {
        var (_, row, _) = await ReadAsync(request, ct);
        return new AssistantFileDto(row.ExpiresAt);
    }

    internal async Task<AssistantFileDto> PageAsync(AssistantFileCall request, CancellationToken ct)
    {
        var (access, row, all) = await ReadAsync(request, ct);
        var offset = access.Call.GetProperty("offset").GetInt32();
        if (row.Offset != offset || offset >= all.Length && all.Length != 0) throw new AssistantFileFailure(409);
        var size = config.GetValue<int>("PageSize");
        if (size is < 1 or > 1000) throw new AssistantFileFailure(503);
        var items = all.Skip(offset).Take(size).Select(i => new
        {
            fileId = i.FileId, versionId = i.VersionId, matches = i.Directories.Length
        }).ToArray();
        var next = offset + items.Length;
        var end = next == all.Length;
        if (!await files.AdvanceAsync(access.Tenant, access.Actor, row.Id, offset, end ? -1 : next, Now(), ct))
            throw new AssistantFileFailure(409);
        return new AssistantFileDto(row.ExpiresAt, JsonSerializer.SerializeToElement(new { id = row.Id, offset, items, end }));
    }

    internal async Task<AssistantFileDto> InputAsync(AssistantFileCall request, CancellationToken ct)
    {
        var (access, row, all) = await ReadAsync(request, ct);
        var file = access.Call.GetProperty("fileId").GetGuid();
        var version = access.Call.GetProperty("versionId").GetGuid();
        if (!all.Any(i => i.FileId == file && i.VersionId == version)) throw new AssistantFileFailure(404);
        using var source = await reader.OpenAsync(file, version, ct);
        if (source.ContentLength is not (>= 1 and <= 16 * 1024 * 1024)) throw new AssistantFileFailure(422);
        var bytes = new byte[source.ContentLength.Value];
        await source.GetStream().ReadExactlyAsync(bytes, ct);
        RequireColumns(bytes);
        return new AssistantFileDto(row.ExpiresAt, bytes: bytes);
    }

    private static void RequireColumns(byte[] bytes)
    {
        try
        {
            var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
            var text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            using var parser = new TextFieldParser(new StringReader(text)) { TrimWhiteSpace = false };
            parser.SetDelimiters(",");
            if (text.Contains('\0') || parser.ReadFields() is not ["设备", "温度(℃)"])
                throw new AssistantFileFailure(422);
            while (!parser.EndOfData)
                if (parser.ReadFields() is not { Length: 2 }) throw new AssistantFileFailure(422);
        }
        catch (Exception error) when (error is DecoderFallbackException or MalformedLineException)
        {
            throw new AssistantFileFailure(422);
        }
    }

    private async Task<(AssistantAccess, AssistantReceipt, FrozenCsv[])> ReadAsync(AssistantFileCall request, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var id = access.Call.GetProperty("id").GetGuid();
        var row = await files.FindAsync(access.Tenant, access.Actor, Kind, Guid.Empty, id, ct);
        if (row == null || row.Client != access.Client) throw new AssistantFileFailure(404);
        await RequireSourceAsync(row.Fingerprint, access, ct);
        return (access, row, await RecheckAsync(row, access, ct));
    }

    private async Task<FrozenCsv[]> RecheckAsync(AssistantReceipt row, AssistantAccess access, CancellationToken ct)
    {
        if (Now() >= row.ExpiresAt || row.Payload == null) throw new AssistantFileFailure(409);
        var items = JsonSerializer.Deserialize<FrozenCsv[]>(row.Payload)!;
        if (!FrozenCsv.IsComplete(items)) throw new AssistantFileFailure(503);
        var grants = access.StatisticsGrants();
        if (items.Any(i => !grants.Contains((i.FileId, i.VersionId))) || !await files.RetainedAsync(items, ct))
            throw new AssistantFileFailure(404);
        return items;
    }

    private static string Source(string? scopeId, string? sourceRevision, Guid[] directoryIds, AssistantAccess access) =>
        AssistantAccess.Fingerprint(new { scopeId, sourceRevision, directoryIds, ruleId = Rule, access.Client, access.Machine });

    private async Task RequireSourceAsync(string fingerprint, AssistantAccess access, CancellationToken ct)
    {
        var directories = config.GetSection("DirectoryIds").GetChildren().Select(d => AssistantAccess.RequiredId(d.Value)).ToArray();
        if (directories.Length != 2 || directories[0] == directories[1] || config["ScopeId"] is not { Length: > 0 } scope ||
            config["SourceRevision"] is not { Length: > 0 } source) throw new AssistantFileFailure(503);
        if (fingerprint != Source(scope, source, directories, access) || !await files.HasDirectoriesAsync(directories, ct))
            throw new AssistantFileFailure(404);
    }

    private long Now() => clock.GetUtcNow().ToUnixTimeMilliseconds();
}
