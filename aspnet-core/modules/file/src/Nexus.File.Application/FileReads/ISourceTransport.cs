namespace Nexus.File.FileReads;

public interface ISourceTransport
{
    HttpClient CreateClient(string name);
    Task PublishAsync(Guid scope, byte[] body, CancellationToken ct);
}
