using System.Data;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;

namespace Nexus.File.Assistant;

[DisableAuditing]
public class AssistantFileAppService : ApplicationService, IAssistantFileAppService
{
    private readonly IAssistantFileRequest request;
    private readonly PrivateAttachments attachments;
    private readonly StatisticsManifests statistics;

    public AssistantFileAppService(IAssistantFileRequest request, PrivateAttachments attachments, StatisticsManifests statistics)
    {
        this.request = request;
        this.attachments = attachments;
        this.statistics = statistics;
    }

    [UnitOfWork(true, IsolationLevel.ReadCommitted)]
    public virtual Task<AttachmentCreatedDto> AttachmentCreateAsync(CancellationToken ct) =>
        attachments.CreateAsync(request.Require("FileAttachment.Create"), ct);

    [UnitOfWork(true, IsolationLevel.ReadCommitted)]
    public virtual Task<AssistantFileDto> AttachmentCheckAsync(CancellationToken ct) =>
        attachments.CheckAsync(request.Require("FileAttachment.Check"), ct);

    [UnitOfWork(true, IsolationLevel.ReadCommitted)]
    public virtual Task<AssistantFileDto> AttachmentContentAsync(CancellationToken ct) =>
        attachments.ContentAsync(request.Require("FileAttachment.Content"), ct);

    [UnitOfWork(true, IsolationLevel.ReadCommitted)]
    public virtual Task<AttachmentLinesDto> AttachmentLinesAsync(AttachmentLinesInput input, CancellationToken ct) =>
        attachments.LinesAsync(request.Require("FileAttachment.Lines"), input, ct);

    [UnitOfWork(true, IsolationLevel.ReadCommitted)]
    public virtual Task<AssistantFileDto> AttachmentOriginalAsync(CancellationToken ct) =>
        attachments.OriginalAsync(request.Require("FileAttachment.Original"), ct);

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual Task<StatisticsManifestDto> StatisticsFreezeAsync(StatisticsFreezeInput input, CancellationToken ct) =>
        statistics.FreezeAsync(request.Require("FileStatistics.Freeze"), input, ct);

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual Task<StatisticsPageDto> StatisticsPageAsync(StatisticsPageInput input, CancellationToken ct) =>
        statistics.PageAsync(request.Require("FileStatistics.Page"), input, ct);

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual Task<AssistantFileDto> StatisticsInputAsync(CancellationToken ct) =>
        statistics.InputAsync(request.Require("FileStatistics.Input"), ct);

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual Task<AssistantFileDto> StatisticsCheckAsync(CancellationToken ct) =>
        statistics.CheckAsync(request.Require("FileStatistics.Check"), ct);
}
