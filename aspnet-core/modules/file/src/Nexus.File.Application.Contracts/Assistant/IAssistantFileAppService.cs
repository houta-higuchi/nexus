using Volo.Abp.Application.Services;

namespace Nexus.File.Assistant;

public interface IAssistantFileAppService : IApplicationService
{
    Task<AttachmentCreatedDto> AttachmentCreateAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentCheckAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentContentAsync(CancellationToken ct);
    Task<AttachmentLinesDto> AttachmentLinesAsync(AttachmentLinesInput input, CancellationToken ct);
    Task<AssistantFileDto> AttachmentOriginalAsync(CancellationToken ct);
    Task<StatisticsManifestDto> StatisticsFreezeAsync(StatisticsFreezeInput input, CancellationToken ct);
    Task<StatisticsPageDto> StatisticsPageAsync(StatisticsPageInput input, CancellationToken ct);
    Task<AssistantFileDto> StatisticsInputAsync(CancellationToken ct);
    Task<AssistantFileDto> StatisticsCheckAsync(CancellationToken ct);
}
