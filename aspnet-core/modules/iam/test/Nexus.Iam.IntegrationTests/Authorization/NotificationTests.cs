using System.Text.Json;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.HttpApi.Host;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using RabbitMQ.Client;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Authorization;

public sealed class NotificationTests
{
    public NotificationTests()
    {
    }

    [Fact]
    public async Task Only_committed_changes_are_delivered_after_the_broker_returnsAsync()
    {
        await using var hosts = new TestEnvironment();
        await hosts.StartPostgreSqlAsync(IamDatabase.InitializeAsync);
        Task CreateAsync(string name, bool rollback) => Inspection.RunAsync<IdentityFixture>(hosts.Settings, async fixture =>
        {
            var db = await fixture.Contexts.GetDbContextAsync();
            db.Add(new IdentityRole(Guid.NewGuid(), name));
            await db.SaveChangesAsync();
            if (rollback) throw new OperationCanceledException();
        });
        await Assert.ThrowsAsync<OperationCanceledException>(() => CreateAsync("RolledBack", true));
        await CreateAsync("Committed", false);

        const string exchange = "AuthorizationTest";
        var secret = Guid.NewGuid().ToString("N");
        await using var broker = new ContainerBuilder()
            .WithImage("rabbitmq:4.2.9-management")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "sender")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", secret)
            .WithEnvironment("RABBITMQ_SERVER_ADDITIONAL_ERL_ARGS", "+S 2:2")
            .WithPortBinding(5672, true)
            .WithCreateParameterModifier(p => p.HostConfig.PortBindings["5672/tcp"].Single().HostIP = "127.0.0.1")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(5672))
            .Build();
        await broker.StartAsync();
        var factory = new ConnectionFactory
        {
            HostName = broker.Hostname, Port = broker.GetMappedPublicPort(5672), UserName = "sender", Password = secret
        };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true);
        var queue = (await channel.QueueDeclareAsync()).QueueName;
        await channel.QueueBindAsync(queue, exchange, "Nexus.Iam.PermissionChanged.v1");

        var settings = hosts.Settings;
        settings["Authorization:Notifications:Enabled"] = "true";
        settings["RabbitMQ:Connections:Default:HostName"] = factory.HostName;
        settings["RabbitMQ:Connections:Default:Port"] = factory.Port.ToString();
        settings["RabbitMQ:Connections:Default:UserName"] = factory.UserName;
        settings["RabbitMQ:Connections:Default:Password"] = secret;
        settings["RabbitMQ:EventBus:ExchangeName"] = exchange;
        settings["RabbitMQ:EventBus:ClientName"] = "iam-sender";
        await hosts.StartHostAsync(await IamHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer()));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var result = await channel.BasicGetAsync(queue, true, timeout.Token);
            if (result == null)
            {
                await Task.Delay(100, timeout.Token);
                continue;
            }
            using var body = JsonDocument.Parse(result.Body);
            var message = body.RootElement;
            Assert.Equal("default", message.GetProperty("tenant").GetString());
            Assert.True(message.GetProperty("version").GetInt64() > 0);
            Assert.NotEqual(Guid.Empty, message.GetProperty("eventId").GetGuid());
            Assert.NotEqual(default, message.GetProperty("occurredAt").GetDateTimeOffset());
            var id = message.GetProperty("objectId").GetString();
            Assert.NotEqual("RolledBack", id);
            if (id != "Committed") continue;
            Assert.Equal("RoleChanged", message.GetProperty("kind").GetString());
            break;
        }
    }
}
