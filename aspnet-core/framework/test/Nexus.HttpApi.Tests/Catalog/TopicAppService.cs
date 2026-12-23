using Volo.Abp;

namespace Nexus.HttpApi.Tests.Catalog;

[RemoteService(true)]
public class TopicAppService : TopicReader, ITopicAppService
{
    public TopicAppService()
    {
    }
}
