using Nexus.File.Errors;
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

    internal async Task<StatisticsManifestDto> FreezeAsync(AssistantFileCall request, StatisticsFreezeInput input, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        input.Require(access.Call);
        var directories = input.DirectoryIds;
        var fingerprint = Source(input.ScopeId, input.SourceRevision, directories, access);
        var snapshotTime = await files.SnapshotTimeAsync(ct);
        // Isolated tests inject their own time source. Sample it only after the snapshot exists.
        var cutoff = clock == TimeProvider.System ? snapshotTime : Now();
        var key = new AssistantReceiptKey(access.Tenant, access.Actor, Kind, input.RequestId);
        var row = await files.FindAsync(key, Guid.Empty, ct);
        if (row != null && row.Client != access.Client) throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        if (row != null && row.Fingerprint != fingerprint) throw new AssistantFileFailure(AssistantFileErrorCodes.Conflict);
        await RequireSourceAsync(fingerprint, access, ct);
        if (row != null)
        {
            await RecheckAsync(row, access, ct);
            return Header(row.Id, row.ExpiresAt, row.Total!.Value);
        }

        var allowed = access.StatisticsGrants();
        var items = await files.FreezeAsync(directories, allowed.ToArray(), ct);
        if (!FrozenCsv.IsComplete(items)) throw new AssistantFileFailure(AssistantFileErrorCodes.Conflict);
        var id = Guid.NewGuid();
        var expires = cutoff + 900000;
        await files.AddAsync(key, new AssistantReceipt
        {
            Fingerprint = fingerprint, Client = access.Client, Id = id, ExpiresAt = expires,
            Payload = JsonSerializer.Serialize(items)
        }, null, ct);
        return Header(id, expires, items.Length);
    }

    private static StatisticsManifestDto Header(Guid id, long expiresAt, int total) =>
        new StatisticsManifestDto(id, expiresAt - 900000, expiresAt, total);

    internal async Task<AssistantFileDto> CheckAsync(AssistantFileCall request, CancellationToken ct)
    {
        var (_, row) = await ReadAsync(request, ct);
        return new AssistantFileDto(row.ExpiresAt);
    }

    internal async Task<StatisticsPageDto> PageAsync(AssistantFileCall request, StatisticsPageInput input, CancellationToken ct)
    {
        input.Require(request.Decision.GetProperty("call"));
        var (access, row) = await ReadAsync(request, ct);
        var offset = input.Offset;
        if (row.Offset != offset || offset >= row.Total && row.Total != 0) throw new AssistantFileFailure(AssistantFileErrorCodes.Conflict);
        var size = config.GetValue<int>("PageSize");
        if (size is < 1 or > 1000) throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
        var items = (await files.PageAsync(row.Id, offset, size, ct))
            .Select(i => new StatisticsItemDto(i.FileId, i.VersionId, i.Directories.Length)).ToArray();
        var next = offset + items.Length;
        var end = next == row.Total;
        if (!await files.AdvanceAsync(access.Tenant, access.Actor, row.Id, offset, end ? -1 : next, Now(), ct))
            throw new AssistantFileFailure(AssistantFileErrorCodes.Conflict);
        return new StatisticsPageDto(row.Id, offset, items, end, row.ExpiresAt);
    }

    internal async Task<AssistantFileDto> InputAsync(AssistantFileCall request, CancellationToken ct)
    {
        var call = request.Decision.GetProperty("call");
        var file = call.GetProperty("fileId").GetGuid();
        var version = call.GetProperty("versionId").GetGuid();
        var (_, row) = await ReadAsync(request, ct, file, version);
        using var source = await reader.OpenAsync(file, version, ct);
        if (source.ContentLength is not (>= 1 and <= 16 * 1024 * 1024)) throw new AssistantFileFailure(AssistantFileErrorCodes.InvalidInput);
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
                throw new AssistantFileFailure(AssistantFileErrorCodes.InvalidInput);
            while (!parser.EndOfData)
                if (parser.ReadFields() is not { Length: 2 }) throw new AssistantFileFailure(AssistantFileErrorCodes.InvalidInput);
        }
        catch (Exception error) when (error is DecoderFallbackException or MalformedLineException)
        {
            throw new AssistantFileFailure(AssistantFileErrorCodes.InvalidInput);
        }
    }

    private async Task<(AssistantAccess, AssistantReceipt)> ReadAsync(AssistantFileCall request, CancellationToken ct,
        Guid? file = null, Guid? version = null)
    {
        var access = new AssistantAccess(config, request);
        var id = access.Call.GetProperty("id").GetGuid();
        var row = await files.FindAsync(new AssistantReceiptKey(access.Tenant, access.Actor, Kind, Guid.Empty), id, ct);
        if (row == null || row.Client != access.Client) throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        await RequireSourceAsync(row.Fingerprint, access, ct);
        await RecheckAsync(row, access, ct, file, version);
        return (access, row);
    }

    private async Task RecheckAsync(AssistantReceipt row, AssistantAccess access, CancellationToken ct,
        Guid? file = null, Guid? version = null)
    {
        if (Now() >= row.ExpiresAt || row.Total == null) throw new AssistantFileFailure(AssistantFileErrorCodes.Expired);
        if (row.Total > 10000) throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
        if (!await files.RetainedAsync(row.Id, access.StatisticsGrants().ToArray(), file, version, ct))
            throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
    }

    private static string Source(string? scopeId, string? sourceRevision, Guid[] directoryIds, AssistantAccess access) =>
        AssistantAccess.Fingerprint(new { scopeId, sourceRevision, directoryIds, ruleId = Rule, access.Client, access.Machine });

    private async Task RequireSourceAsync(string fingerprint, AssistantAccess access, CancellationToken ct)
    {
        var directories = config.GetSection("DirectoryIds").GetChildren().Select(d => AssistantAccess.RequiredId(d.Value)).ToArray();
        if (directories.Length != 2 || directories[0] == directories[1] || config["ScopeId"] is not { Length: > 0 } scope ||
            config["SourceRevision"] is not { Length: > 0 } source) throw new AssistantFileFailure(AssistantFileErrorCodes.Unavailable);
        if (fingerprint != Source(scope, source, directories, access) || !await files.HasDirectoriesAsync(directories, ct))
            throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
    }

    private long Now() => clock.GetUtcNow().ToUnixTimeMilliseconds();
}
