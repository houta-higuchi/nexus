using Nexus.Observability.Configuration;

namespace Nexus.Agent.TestBase.Hosting;

internal static class AgentPolicy
{
    public static void Configure(TelemetryPolicy policy)
    {
        foreach (var name in new[] { "invoke_agent knowledge", "invoke_agent reviewer", "decision",
            "retrieval knowledge", "chat nexus-chat", "execute_tool lookup", "execute_tool verify",
            "http.client", "http.server" })
            policy.AllowOperation(name);
        policy.AllowLog("Agent completed {nexus.ai.outcome}");
        policy.AllowAttribute("http.request.method", value => value is "POST");
        policy.AllowAttribute("http.response.status_code", value => value is 200L);
        policy.AllowAttribute("gen_ai.agent.name", value => value is "knowledge" or "reviewer");
        policy.AllowAttribute("gen_ai.provider.name", value => value is "nexus.synthetic");
        policy.AllowAttribute("gen_ai.operation.name", value => value is "invoke_agent" or "retrieval" or "chat" or "execute_tool");
        policy.AllowAttribute("gen_ai.request.model", value => value is "nexus-chat");
        policy.AllowAttribute("gen_ai.response.model", value => value is "nexus-chat-v1");
        policy.AllowAttribute("gen_ai.tool.name", value => value is "lookup" or "verify");
        policy.AllowAttribute("gen_ai.data_source.id", value => value is "knowledge");
        policy.AllowAttribute("gen_ai.response.time_to_first_chunk", value => value is double and > 0);
        policy.AllowAttribute("nexus.ai.outcome", value => value is "success" or "failure" or "cancelled" or "limit");
        policy.AllowAttribute("nexus.ai.retry", value => value is bool);
        policy.AllowAttribute("nexus.ai.usage", value => value is "unknown" or "known");
        policy.AllowAttribute("nexus.ai.token.type", value => value is "input" or "output" or "cache_read");
        policy.AllowAttribute("error.type", value => value is "timeout");
        foreach (var key in new[] { "nexus.ai.iterations", "nexus.ai.iteration", "nexus.ai.candidates",
            "gen_ai.usage.input_tokens", "gen_ai.usage.output_tokens", "gen_ai.usage.cache_read.input_tokens" })
            policy.AllowAttribute(key, value => value is long and >= 0);

        string[] dimensions = ["gen_ai.agent.name", "gen_ai.request.model"];
        double[] seconds = [0.001, 0.005, 0.01, 0.05, 0.1, 0.5, 1, 2, 5, 10];
        policy.AllowMetric("nexus.ai.agent.iterations", "{iteration}", [.. dimensions, "nexus.ai.outcome"], [0, 1, 2, 3, 4, 8, 16]);
        policy.AllowMetric("nexus.ai.model.attempts", "{attempt}", dimensions);
        policy.AllowMetric("nexus.ai.model.retries", "{retry}", dimensions);
        policy.AllowMetric("nexus.ai.tool.calls", "{call}", [.. dimensions, "gen_ai.tool.name"]);
        policy.AllowMetric("nexus.ai.tokens", "{token}", [.. dimensions, "nexus.ai.token.type"]);
        policy.AllowMetric("nexus.ai.usage.unknown", "{attempt}", dimensions);
        policy.AllowMetric("nexus.ai.model.first_token", "s", dimensions, seconds);
        policy.AllowMetric("nexus.ai.operation.duration", "s", [.. dimensions, "gen_ai.operation.name"], seconds);
        policy.AllowMetric("nexus.ai.retrieval.candidates", "{document}", dimensions, [0, 1, 5, 10, 20, 50]);
    }
}
