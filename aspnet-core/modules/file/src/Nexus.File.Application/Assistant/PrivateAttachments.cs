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

    internal async Task<AssistantFileDto> CreateAsync(AssistantFileCall request, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var grants = access.AttachmentGrants();
        var call = access.Call;
        var requestId = call.GetProperty("requestId").GetGuid();
        var fileName = call.GetProperty("fileName").GetString();
        var fingerprint = AssistantAccess.Fingerprint(new { fileName, digest = call.GetProperty("sha256") });
        await files.AddAsync(access.Tenant, access.Actor, Kind, requestId, fingerprint, access.Client,
            Guid.NewGuid(), Guid.NewGuid(), clock.GetUtcNow().AddHours(24).ToUnixTimeMilliseconds(),
            JsonSerializer.Serialize(new { grants, fileName, machine = access.Machine }), request.Content!, ct);
        var row = await files.FindAsync(access.Tenant, access.Actor, Kind, requestId, Guid.Empty, ct);
        var payload = Require(row);
        access.AttachmentGrants(payload);
        if (row!.Client != access.Client || payload.GetProperty("machine").GetGuid() != access.Machine) throw new AssistantFileFailure(404);
        if (row.Fingerprint != fingerprint) throw new AssistantFileFailure(409);
        return new AssistantFileDto(row.ExpiresAt, JsonSerializer.SerializeToElement(new
        {
            fileId = row.Id, versionId = row.VersionId, version = 1, fileName, expiresAt = row.ExpiresAt
        }));
    }

    private JsonElement Require(AssistantReceipt? row)
    {
        if (row?.Payload == null || clock.GetUtcNow().ToUnixTimeMilliseconds() >= row.ExpiresAt)
            throw new AssistantFileFailure(404);
        return JsonSerializer.Deserialize<JsonElement>(row.Payload);
    }

    internal Task<AssistantFileDto> CheckAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Check", ct);

    internal Task<AssistantFileDto> ContentAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Content", ct);

    internal Task<AssistantFileDto> LinesAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Lines", ct);

    internal Task<AssistantFileDto> OriginalAsync(AssistantFileCall request, CancellationToken ct) =>
        ReadAsync(request, "Original", ct);

    private async Task<AssistantFileDto> ReadAsync(AssistantFileCall request, string operation, CancellationToken ct)
    {
        var access = new AssistantAccess(config, request);
        var call = access.Call;
        var file = call.GetProperty("fileId").GetGuid();
        var version = call.GetProperty("versionId").GetGuid();
        var row = await files.FindAsync(access.Tenant, access.Actor, Kind, Guid.Empty, file, ct);
        if (row?.VersionId != version) throw new AssistantFileFailure(404);
        var payload = Require(row);
        access.AttachmentGrants(payload);
        if (!call.TryGetProperty("taskId", out _) && payload.GetProperty("machine").GetGuid() != access.Machine)
            throw new AssistantFileFailure(404);
        if (operation == "Check") return new AssistantFileDto(row.ExpiresAt);
        var bytes = await files.ContentAsync(access.Tenant, access.Actor, file, version,
            clock.GetUtcNow().ToUnixTimeMilliseconds(), ct);
        if (operation == "Lines")
        {
            var first = call.GetProperty("first").GetInt32();
            var last = call.GetProperty("last").GetInt32();
            var text = System.Text.Encoding.UTF8.GetString(bytes);
            if (text.StartsWith('\uFEFF')) text = text[1..];
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Skip(first - 1).Take(last - first + 1).ToArray();
            if (lines.Length != last - first + 1 || lines.Sum(line => System.Text.Encoding.UTF8.GetByteCount(line)) > 65536)
                throw new AssistantFileFailure(404);
            return new AssistantFileDto(row.ExpiresAt, JsonSerializer.SerializeToElement(new { lines }));
        }
        return new AssistantFileDto(row.ExpiresAt, bytes: bytes,
            fileName: operation == "Original" ? payload.GetProperty("fileName").GetString() : null);
    }
}
