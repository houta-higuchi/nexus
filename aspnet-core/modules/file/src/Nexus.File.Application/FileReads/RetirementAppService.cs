using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nexus.File.Files;
using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public class RetirementAppService : ApplicationService, IRetirementAppService
{
    private readonly IRecycleRepository bin;
    private readonly IIndexReadRequest request;
    private readonly IConfiguration settings;
    private readonly ILogger<RetirementAppService> log;

    public RetirementAppService(IRecycleRepository bin, IIndexReadRequest request, IConfiguration settings,
        ILogger<RetirementAppService> log)
    {
        this.bin = bin;
        this.request = request;
        this.settings = settings;
        this.log = log;
    }

    public virtual async Task<RetirementDto> RetirementAsync(RetirementInput input, CancellationToken ct)
    {
        var decision = request.Require(input.FileId, input.VersionId, "FileRead.Retirement");
        var scope = settings.GetSection("File:Authorization:Retirement");
        var tenant = settings["File:Source:Tenant"];
        var client = decision.GetProperty("subject").GetProperty("clientId").GetString();
        var retired = !string.IsNullOrWhiteSpace(tenant) && tenant == scope["Tenant"] && client == scope["ClientId"] &&
            scope["RestoreExcluded"] == "true" && scope["BackupExcluded"] == "true" &&
            scope.GetSection("Files").GetChildren().Any(s => s.Value == input.FileId.ToString("D")) &&
            await bin.RetiredAsync(tenant, input.FileId, input.VersionId, ct);
        log.LogInformation("Version retirement {DecisionId} {ClientId} {FileId} {VersionId} {Retired}",
            decision.GetProperty("decisionId").GetString(), client, input.FileId, input.VersionId, retired);
        return new RetirementDto(input.FileId, input.VersionId, retired);
    }
}
