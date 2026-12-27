using Volo.Abp.Application.Services;

namespace Nexus.File.Assistant;

public interface IAssistantFileAppService : IApplicationService
{
    Task<AssistantFileDto> AttachmentCreateAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentCheckAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentContentAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentLinesAsync(CancellationToken ct);
    Task<AssistantFileDto> AttachmentOriginalAsync(CancellationToken ct);
    Task<AssistantFileDto> StatisticsFreezeAsync(CancellationToken ct);
    Task<AssistantFileDto> StatisticsPageAsync(CancellationToken ct);
    Task<AssistantFileDto> StatisticsInputAsync(CancellationToken ct);
    Task<AssistantFileDto> StatisticsCheckAsync(CancellationToken ct);
}
