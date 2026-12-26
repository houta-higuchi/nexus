using Microsoft.Extensions.Configuration;
using Nexus.File.FileReads;
using RabbitMQ.Client;

namespace Nexus.File.Worker.BackgroundServices;

internal sealed class SourceTransport : ISourceTransport
{
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;

    public SourceTransport(IConfiguration settings, IHttpClientFactory clients)
    {
        this.settings = settings;
        this.clients = clients;
    }

    public HttpClient CreateClient(string name) => clients.CreateClient(name);

    public async Task PublishAsync(Guid scope, byte[] body, CancellationToken ct)
    {
        if (!Uri.TryCreate(settings["File:Source:Broker"], UriKind.Absolute, out var uri) ||
            uri.Scheme != "amqps" && !(uri.Scheme == "amqp" && uri.IsLoopback) || uri.UserInfo.Length == 0)
            throw new InvalidOperationException();
        var factory = new ConnectionFactory { Uri = uri, AutomaticRecoveryEnabled = false };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        const string route = "File.SourceChanged.v1";
        // Require a routed, persistent delivery and a positive publisher confirmation.
        await channel.BasicPublishAsync($"{route}.{scope:N}", route, true,
            new BasicProperties { Persistent = true, ContentType = "application/json" }, body, ct);
    }
}
