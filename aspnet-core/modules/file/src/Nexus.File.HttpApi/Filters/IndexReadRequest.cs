using Nexus.File.Errors;
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using Nexus.File.FileReads;
using Volo.Abp.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class IndexReadRequest : IIndexReadRequest
{
    private readonly IHttpContextAccessor accessor;

    private readonly IDataProtectionProvider protection;

    public IndexReadRequest(IHttpContextAccessor accessor, IDataProtectionProvider protection)
    {
        this.protection = protection;
        this.accessor = accessor;
    }

    private ITimeLimitedDataProtector Cursor(string binding) =>
        protection.CreateProtector("File.Source.Members.v1", binding).ToTimeLimitedDataProtector();

    public string Next(string binding, int page, Guid after) =>
        Cursor(binding).Protect($"{page}:{after:D}", TimeSpan.FromMinutes(2));

    public (int Page, Guid After) Page(string binding, string? cursor)
    {
        if (cursor == null) return (1, Guid.Empty);
        try
        {
            var parts = Cursor(binding).Unprotect(cursor).Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out var page) && page > 1 &&
                Guid.TryParse(parts[1], out var after) && after != Guid.Empty) return (page, after);
        }
        catch (System.Security.Cryptography.CryptographicException) { }
        throw new Nexus.File.VersionGrants.VersionGrantFailure(VersionGrantErrorCodes.Cursor);
    }

    public JsonElement RequireScope(Guid scope, string operation)
    {
        var http = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!http.Items.Remove(typeof(IndexReadRequest), out var item) || item is not JsonElement decision ||
            decision.GetProperty("entry").GetProperty("operation").GetString() != operation ||
            !Guid.TryParse(http.Request.RouteValues["scopeId"]?.ToString(), out var bound) || scope != bound)
            throw new AbpAuthorizationException();
        return decision;
    }

    public JsonElement Require(Guid fileId, Guid versionId, string operation)
    {
        var http = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!http.Items.Remove(typeof(IndexReadRequest), out var item) || item is not JsonElement decision ||
            decision.GetProperty("entry").GetProperty("operation").GetString() != operation)
            throw new AbpAuthorizationException();
        if (operation == "FileRead.Retirement")
        {
            if (!http.Items.Remove(typeof(FileReads.RetirementController), out var target) ||
                target is not (Guid boundFile, Guid boundVersion) || boundFile != fileId || boundVersion != versionId)
                throw new AbpAuthorizationException();
        }
        else if (!Guid.TryParse(http.Request.RouteValues["fileId"]?.ToString(), out var file) || fileId != file ||
            !Guid.TryParse(http.Request.RouteValues["versionId"]?.ToString(), out var version) || versionId != version)
            throw new AbpAuthorizationException();
        return decision;
    }
}
