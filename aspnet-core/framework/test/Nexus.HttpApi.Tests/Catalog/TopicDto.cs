namespace Nexus.HttpApi.Tests.Catalog;

public sealed class TopicDto
{
    private readonly int _id;

    public TopicDto(int id)
    {
        _id = id;
    }

    public int Id
    {
        get { return _id; }
    }
}
