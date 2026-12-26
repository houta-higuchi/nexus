using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    public Task DenyLatestAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Latest"]).ToArray());

    public Task DenyCurrentAsync() => PermitAsync(onlineRole, "File", ["QaMetadata", "QaCheck", "QaContent"], true);

    public async Task<Guid> PublishDuringModelCheckAsync(JsonElement task)
    {
        var wake = WorkerAsync("before-model", new[] { task });
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(70));
            while (!ExecutionSteps.Contains("before-model"))
            {
                Assert.False(wake.IsCompleted, string.Join(" ", ExecutionSteps));
                await Task.Delay(100, deadline.Token);
            }
            return await VersionPublication.AppendAsync(fileApp.Services.CreateScope(), document, 4, fifth);
        }
        finally
        {
            InjectModelFault("continue");
            await wake;
        }
    }
}
