using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.Agent.TestBase.Execution;
using Nexus.HttpClients.Requests;
using Nexus.Observability.Extensions;

namespace Nexus.Agent.TestBase.Hosting;

public static class AgentWorkload
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.Agent.Http");
    private static readonly Uri Tools = new Uri("https://tools.nexus.test");

    public static async Task Main(string[] args)
    {
        await ReplayAsync(args);
    }

    public static async Task<string> ReplayAsync(string[] args, Action<IConfiguration>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.WebHost.UseTestServer();
        configure?.Invoke(builder.Configuration);
        var scenario = builder.Configuration["Scenario"] ?? "normal";
        if (scenario is not ("normal" or "failure" or "cancelled" or "limit" or "child" or "unknown"))
            throw new ArgumentException("Unknown scenario");
        builder.Services.AddNexusObservability(builder.Configuration, builder.Environment.EnvironmentName);
        builder.Services.ConfigureNexusTelemetry(AgentPolicy.Configure);
        await using var app = builder.Build();
        var logger = app.Services.GetRequiredService<ILogger<KnowledgeAgent>>();
        var agent = new KnowledgeAgent(InvokeAsync, logger);
        app.MapPost("/ask", async (HttpContext context) =>
        {
            using var span = StartServer(default);
            using var reader = new StreamReader(context.Request.Body);
            var question = await reader.ReadToEndAsync(context.RequestAborted);
            return await agent.RunAsync(question, scenario, context.RequestAborted);
        });
        // 仅进程内 TestServer 可达。生产服务通过已校验的证书识别同伴。
        app.MapPost("/tools/{name}", async (HttpContext context) =>
        {
            ActivityContext.TryParse(context.Request.Headers["traceparent"], null, true, out var parent);
            using var span = StartServer(parent);
            using var reader = new StreamReader(context.Request.Body);
            var input = await reader.ReadToEndAsync(context.RequestAborted);
            return input == "sentinel-tool-input" ? Results.Text("sentinel-tool-output") : Results.BadRequest();
        });
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var request = new StringContent("sentinel-question");
        using var response = await client.PostAsync("/ask", request);
        var answer = await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        await app.StopAsync();
        return answer;

        async Task<string> InvokeAsync(string name, string input, CancellationToken token)
        {
            using var tools = new HttpClient(new HttpTraceHandler("http.client", () => Tools)
            {
                InnerHandler = app.GetTestServer().CreateHandler()
            }) { BaseAddress = Tools };
            using var content = new StringContent(input);
            using var result = await tools.PostAsync("/tools/" + name, content, token);
            return await result.EnsureSuccessStatusCode().Content.ReadAsStringAsync(token);
        }
    }

    private static Activity? StartServer(ActivityContext parent)
    {
        Activity.Current = null;
        var activity = Source.StartActivity("http.server", ActivityKind.Server, parent);
        activity?.SetTag("http.request.method", "POST");
        return activity;
    }
}
