using Nexus.File.Errors;
namespace Nexus.File.Assistant;

public interface IAssistantFileRequest
{
    AssistantFileCall Require(string operation);

    static string Operation(string method) => method switch
    {
        nameof(IAssistantFileAppService.AttachmentCreateAsync) => "FileAttachment.Create",
        nameof(IAssistantFileAppService.AttachmentCheckAsync) => "FileAttachment.Check",
        nameof(IAssistantFileAppService.AttachmentContentAsync) => "FileAttachment.Content",
        nameof(IAssistantFileAppService.AttachmentLinesAsync) => "FileAttachment.Lines",
        nameof(IAssistantFileAppService.AttachmentOriginalAsync) => "FileAttachment.Original",
        nameof(IAssistantFileAppService.StatisticsFreezeAsync) => "FileStatistics.Freeze",
        nameof(IAssistantFileAppService.StatisticsPageAsync) => "FileStatistics.Page",
        nameof(IAssistantFileAppService.StatisticsCheckAsync) => "FileStatistics.Check",
        nameof(IAssistantFileAppService.StatisticsInputAsync) => "FileStatistics.Input",
        _ => throw new AssistantFileFailure(AssistantFileErrorCodes.Operation)
    };
}
