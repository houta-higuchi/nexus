using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Auditing;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auditing;

public sealed class AuditTelemetryTests
{
    public AuditTelemetryTests()
    {
    }

    [Fact]
    public async Task Disconnected_exporters_preserve_denials_in_the_authorized_audit_queryAsync()
    {
        using var endpoint = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        endpoint.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var previous = Console.Error;
        using var output = new StringWriter();
        try
        {
            Console.SetError(output);
            await using var fixture = new AdminFixture();
            var options = fixture.Settings.GetSection("Nexus:Observability");
            options["Enabled"] = "true";
            options["ServiceName"] = "nexus-iam-api";
            options["Otlp:Endpoint"] = $"http://{endpoint.LocalEndPoint}";
            var auth = new ConfigurationManager();
            auth["Nexus:Observability:ServiceName"] = "nexus-auth-server";
            await fixture.StartAsync(authOverrides: auth);
            await fixture.GrantAsync("IAM.Audit");
            using var api = (await fixture.LoginAsync()).Api;
            using var denied = await api.GetAsync("/api/iam/sessions");
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            var id = Assert.Single(denied.Headers.GetValues("X-Correlation-Id"));
            using var replica = await fixture.ReplicaAsync(api);
            var rows = await replica.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit?requestId=" + id);
            var row = Assert.Single(rows!);
            Assert.Equal(id, row.RequestId);
            Assert.Equal("SessionQueryDenied", row.Action);
            Assert.Equal("拒绝", row.Result);
        }
        finally
        {
            Console.SetError(previous);
        }

        foreach (var service in new[] { "nexus-iam-api", "nexus-auth-server" })
            Assert.Matches($"service={service} signal=traces state=failed .*failures=[1-9][0-9]* dropped=[1-9]", output.ToString());
    }
}
