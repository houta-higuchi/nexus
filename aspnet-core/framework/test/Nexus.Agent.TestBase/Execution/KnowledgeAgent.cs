using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace Nexus.Agent.TestBase.Execution;

public sealed class KnowledgeAgent
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.Agent");
    private static readonly Meter Meter = new Meter("Nexus.Agent");
    private static readonly Histogram<long> Iterations = Meter.CreateHistogram<long>("nexus.ai.agent.iterations", "{iteration}");
    private static readonly Counter<long> Attempts = Meter.CreateCounter<long>("nexus.ai.model.attempts", "{attempt}");
    private static readonly Counter<long> Retries = Meter.CreateCounter<long>("nexus.ai.model.retries", "{retry}");
    private static readonly Counter<long> Calls = Meter.CreateCounter<long>("nexus.ai.tool.calls", "{call}");
    private static readonly Counter<long> Tokens = Meter.CreateCounter<long>("nexus.ai.tokens", "{token}");
    private static readonly Counter<long> Unknown = Meter.CreateCounter<long>("nexus.ai.usage.unknown", "{attempt}");
    private static readonly Histogram<double> FirstToken = Meter.CreateHistogram<double>("nexus.ai.model.first_token", "s");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("nexus.ai.operation.duration", "s");
    private static readonly Histogram<long> Candidates = Meter.CreateHistogram<long>("nexus.ai.retrieval.candidates", "{document}");
    private readonly Func<string, string, CancellationToken, Task<string>> invoke;
    private readonly ILogger<KnowledgeAgent> logger;

    public KnowledgeAgent(Func<string, string, CancellationToken, Task<string>> invoke, ILogger<KnowledgeAgent> logger)
    {
        this.invoke = invoke;
        this.logger = logger;
    }

    public Task<string> RunAsync(string question, string scenario, CancellationToken token) =>
        ExecuteAsync("knowledge", question, scenario, token);

    private async Task<string> ExecuteAsync(string name, string question, string scenario, CancellationToken token)
    {
        var tags = new TagList { { "gen_ai.agent.name", name }, { "gen_ai.request.model", "nexus-chat" } };
        using var run = Start("invoke_agent", name, tags);
        var outcome = "failure";
        var limit = scenario == "limit" ? 2 : 3;
        long iteration = 0;
        try
        {
            var prompt = Retrieve(question, tags);
            if (scenario == "child") prompt += await ExecuteAsync("reviewer", question, "review", token);
            while (iteration < limit)
            {
                iteration++;
                using var decision = Source.StartActivity("decision");
                decision?.SetTag("nexus.ai.iteration", iteration);
                if (scenario == "cancelled")
                {
                    using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
                    cancellation.Cancel();
                    cancellation.Token.ThrowIfCancellationRequested();
                }
                token.ThrowIfCancellationRequested();
                string result;
                try
                {
                    result = await ModelAsync(prompt, tags, timeout: iteration == 2 || scenario == "failure",
                        retry: false, known: scenario != "unknown", token: token);
                }
                catch (TimeoutException) when (scenario != "failure")
                {
                    Retries.Add(1, tags);
                    result = await ModelAsync(prompt, tags, timeout: false, retry: true,
                        known: scenario != "unknown", token: token);
                }
                if (iteration == 3 || scenario == "review")
                {
                    outcome = "success";
                    return result;
                }
                if (iteration == 1)
                {
                    var outputs = await Task.WhenAll(ToolAsync("lookup", tags, token), ToolAsync("verify", tags, token));
                    prompt += string.Concat(outputs);
                }
            }
            outcome = "limit";
            return outcome;
        }
        catch (TimeoutException) when (scenario == "failure")
        {
            return outcome;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            if (token.IsCancellationRequested) throw;
            return outcome;
        }
        finally
        {
            run?.SetTag("nexus.ai.outcome", outcome);
            run?.SetTag("nexus.ai.iterations", iteration);
            if (outcome is "failure" or "limit") run?.SetStatus(ActivityStatusCode.Error);
            tags.Add("nexus.ai.outcome", outcome);
            Iterations.Record(iteration, tags);
            logger.LogInformation("Agent completed {nexus.ai.outcome}", outcome);
        }
    }

    private static Activity? Start(string operation, string target, TagList tags, ActivityKind kind = ActivityKind.Internal)
    {
        var span = Source.StartActivity(operation + " " + target, kind);
        span?.SetTag("gen_ai.provider.name", "nexus.synthetic");
        span?.SetTag("gen_ai.operation.name", operation);
        foreach (var tag in tags) span?.SetTag(tag.Key, tag.Value);
        return span;
    }

    private static string Retrieve(string question, TagList tags)
    {
        using var span = Start("retrieval", "knowledge", tags);
        var start = Stopwatch.GetTimestamp();
        span?.SetTag("gen_ai.data_source.id", "knowledge");
        var documents = Enumerable.Range(1, 5).Select(i => $"sentinel-document-{i}").ToArray();
        span?.SetTag("nexus.ai.candidates", documents.LongLength);
        // 合成私密内容用于检验应用出口白名单。
        span?.SetTag("gen_ai.retrieval.query.text", question);
        span?.SetTag("vector", "sentinel-vector");
        span?.SetTag("gen_ai.retrieval.documents", string.Join(',', documents));
        Candidates.Record(documents.LongLength, tags);
        tags.Add("gen_ai.operation.name", "retrieval");
        var prompt = "sentinel-prompt" + question + documents[0];
        Duration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
        return prompt;
    }

    private static async Task<string> ModelAsync(string prompt, TagList tags, bool timeout, bool retry,
        bool known, CancellationToken token)
    {
        using var span = Start("chat", "nexus-chat", tags, ActivityKind.Client);
        var start = Stopwatch.GetTimestamp();
        span?.SetTag("gen_ai.input.messages", prompt);
        span?.SetTag("nexus.ai.retry", retry);
        var missing = true;
        Attempts.Add(1, tags);
        try
        {
            if (timeout)
            {
                span?.SetStatus(ActivityStatusCode.Error);
                span?.SetTag("error.type", "timeout");
                throw new TimeoutException();
            }
            await Task.Delay(5, token);
            var first = Stopwatch.GetElapsedTime(start).TotalSeconds;
            FirstToken.Record(first, tags);
            span?.SetTag("gen_ai.response.time_to_first_chunk", first);
            span?.SetTag("gen_ai.response.model", "nexus-chat-v1");
            span?.SetTag("gen_ai.output.messages", "sentinel-answer");
            if (known)
            {
                Usage("input", "gen_ai.usage.input_tokens", 120);
                Usage("output", "gen_ai.usage.output_tokens", 30);
                Usage("cache_read", "gen_ai.usage.cache_read.input_tokens", 20);
                missing = false;
            }
            return "sentinel-answer";
        }
        finally
        {
            span?.SetTag("nexus.ai.usage", missing ? "unknown" : "known");
            if (missing) Unknown.Add(1, tags);
            tags.Add("gen_ai.operation.name", "chat");
            Duration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
        }

        void Usage(string type, string key, long count)
        {
            span?.SetTag(key, count);
            var dimensions = tags;
            dimensions.Add("nexus.ai.token.type", type);
            Tokens.Add(count, dimensions);
        }
    }

    private async Task<string> ToolAsync(string name, TagList tags, CancellationToken token)
    {
        tags.Add("gen_ai.tool.name", name);
        using var tool = Start("execute_tool", name, tags);
        var start = Stopwatch.GetTimestamp();
        Calls.Add(1, tags);
        try
        {
            tool?.SetTag("gen_ai.tool.call.arguments", "sentinel-tool-input");
            var output = await invoke(name, "sentinel-tool-input", token);
            tool?.SetTag("gen_ai.tool.call.result", output);
            return output;
        }
        finally
        {
            tags.Add("gen_ai.operation.name", "execute_tool");
            Duration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
        }
    }
}
