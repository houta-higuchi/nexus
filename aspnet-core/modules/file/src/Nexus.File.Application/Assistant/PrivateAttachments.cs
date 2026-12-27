using Nexus.File.Errors;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Assistant;

public sealed class PrivateAttachments : ITransientDependency
{
    private const string Kind = "Attachment";
    private readonly IConfiguration config;
    private readonly IAssistantFileRepository files;
    private readonly TimeProvider clock;

    public PrivateAttachments(IConfiguration settings, IAssistantFileRepository files, TimeProvider clock)
    {
        config = settings.GetSection("File:Authorization:" + Kind);
        this.files = files;
        this.clock = clock;
    }

    internal async Task<AttachmentCreatedDto> CreateAsync(AssistantFileCall request, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var grants = access.AttachmentGrants();
        var call = access.Call;
        var requestId = call.GetProperty("requestId").GetGuid();
        var fileName = call.GetProperty("fileName").GetString();
        var fingerprint = AssistantAccess.Fingerprint(new { fileName, digest = call.GetProperty("sha256") });
        var key = new AssistantReceiptKey(access.Tenant, access.Actor, Kind, requestId);
        await files.AddAsync(key, new AssistantReceipt
        {
            Fingerprint = fingerprint, Client = access.Client, Id = Guid.NewGuid(), VersionId = Guid.NewGuid(),
            ExpiresAt = clock.GetUtcNow().AddHours(24).ToUnixTimeMilliseconds(),
            Payload = JsonSerializer.Serialize(new { grants, fileName, machine = access.Machine })
        }, request.Content!, ct);
        var row = await files.FindAsync(key, Guid.Empty, ct);
        var payload = Require(row);
        access.AttachmentGrants(payload);
        if (row!.Client != access.Client || payload.GetProperty("machine").GetGuid() != access.Machine) throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        if (row.Fingerprint != fingerprint) throw new AssistantFileFailure(AssistantFileErrorCodes.Conflict);
        return new AttachmentCreatedDto(row.Id, row.VersionId!.Value, 1, fileName!, row.ExpiresAt);
    }

    private JsonElement Require(AssistantReceipt? row)
    {
        if (row?.Payload == null || clock.GetUtcNow().ToUnixTimeMilliseconds() >= row.ExpiresAt)
            throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        return JsonSerializer.Deserialize<JsonElement>(row.Payload);
    }

    internal Task<AssistantFileDto> CheckAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Check", ct);

    internal Task<AssistantFileDto> ContentAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Content", ct);

    internal async Task<AttachmentLinesDto> LinesAsync(AssistantFileCall request, AttachmentLinesInput input, CancellationToken ct)
    {
        input.Require(request.Decision.GetProperty("call"));
        var file = await ReadAsync(request, "Lines", ct);
        var bytes = file.Bytes!;
        var first = input.First;
        var last = input.Last;
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        if (text.StartsWith('\uFEFF')) text = text[1..];
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Skip(first - 1).Take(last - first + 1).ToArray();
        if (lines.Length != last - first + 1 || lines.Sum(line => System.Text.Encoding.UTF8.GetByteCount(line)) > 65536)
            throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        return new AttachmentLinesDto(lines, file.ExpiresAt);
    }

    internal Task<AssistantFileDto> OriginalAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Original", ct);

    private async Task<AssistantFileDto> ReadAsync(AssistantFileCall request, string operation, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var call = access.Call;
        var file = call.GetProperty("fileId").GetGuid();
        var version = call.GetProperty("versionId").GetGuid();
        var row = await files.FindAsync(new AssistantReceiptKey(access.Tenant, access.Actor, Kind, Guid.Empty), file, ct);
        if (row?.VersionId != version) throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        var payload = Require(row);
        access.AttachmentGrants(payload);
        if (!call.TryGetProperty("taskId", out _) && payload.GetProperty("machine").GetGuid() != access.Machine)
            throw new AssistantFileFailure(AssistantFileErrorCodes.NotFound);
        if (operation == "Check") return new AssistantFileDto(row.ExpiresAt);
        var bytes = await files.ContentAsync(access.Tenant, access.Actor, file, version,
            clock.GetUtcNow().ToUnixTimeMilliseconds(), ct);
        return new AssistantFileDto(row.ExpiresAt, bytes: bytes,
            fileName: operation == "Original" ? payload.GetProperty("fileName").GetString() : null);
    }
}
