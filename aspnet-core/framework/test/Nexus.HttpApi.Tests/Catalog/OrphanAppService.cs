using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
using Volo.Abp;

namespace Nexus.HttpApi.Tests.Catalog;

[RemoteService(true)]
public class OrphanAppService : TopicReader, INexusReadOnlyAppService<TopicDto, int, PageInput>
{
    public OrphanAppService()
    {
    }
}
