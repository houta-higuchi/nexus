namespace Nexus.Architecture.Tests.Rules;

internal static class DependencyRules
{
    private static readonly string[] TelemetryVendors = new string[]
    {
        "SigNoz", "Grafana", "Datadog", "NewRelic", "Dynatrace", "Azure.Monitor", "ApplicationInsights"
    };

    public static string Layer(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return string.Join(".", name.Split('.').Skip(path.StartsWith("modules/") ? 2 : 1));
    }

    public static bool CanReference(string path, string reference)
    {
        var consumer = path.Split('/');
        var target = reference.Split('/');
        if (consumer[0] == "framework" && target[0] != "framework") return false;
        if (consumer[^3] == "test") return true;
        if (target[^3] == "test") return false;

        var layer = Layer(path);
        var dependency = Layer(reference);
        if (consumer[0] == "framework")
            return layer != "Core" || dependency == "Core";
        if (consumer[0] != "modules") return true;
        if (target[0] == "framework")
        {
            if (dependency == "Core" || layer == dependency) return true;
            return layer switch
            {
                "Domain" or "Application.Contracts" => dependency == "Domain.Shared",
                "Application" => dependency is "Domain" or "Application.Contracts" or "Domain.Shared",
                "EntityFrameworkCore" => dependency == "Domain" || dependency.StartsWith("EntityFrameworkCore."),
                "HttpApi" => dependency is "Application.Contracts" or "AspNetCore",
                _ => false
            };
        }
        if (target[0] != "modules") return false;
        if (consumer[1] != target[1])
            return layer == "Application" && dependency == "Application.Contracts";
        return layer switch
        {
            "Domain" or "Application.Contracts" => dependency == "Domain.Shared",
            "Application" => dependency is "Domain" or "Application.Contracts",
            "EntityFrameworkCore" => dependency == "Domain",
            "Storage" when consumer[1] == "file" => dependency == "Domain",
            "HttpApi" => dependency == "Application.Contracts",
            _ => false
        };
    }

    public static bool CanUse(string path, string dependency)
    {
        if (path.Split('/')[^3] == "test") return true;
        if ((path.StartsWith("modules/file/") || path.StartsWith("services/src/Nexus.File.")) &&
            dependency.StartsWith("AWSSDK.", StringComparison.OrdinalIgnoreCase))
            return path == "modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj";
        var layer = Layer(path);
        if ((path.StartsWith("modules/") || path.StartsWith("framework/")) &&
            TelemetryVendors.Any(token => dependency.Contains(token, StringComparison.OrdinalIgnoreCase)))
            return false;
        if (path.StartsWith("modules/") &&
            (dependency.Contains("Nacos", StringComparison.OrdinalIgnoreCase) ||
             dependency.Contains("OpenTelemetry", StringComparison.OrdinalIgnoreCase) ||
             dependency.StartsWith("Nexus.Observability", StringComparison.OrdinalIgnoreCase)))
            return false;
        var database = dependency.Contains("EntityFrameworkCore") || dependency.StartsWith("Npgsql");
        var web = dependency.Contains("AspNetCore");
        if (path.StartsWith("framework/") && layer == "Core")
            return !web && !database && !dependency.StartsWith("Volo.Abp");
        if (path.StartsWith("modules/") || path.StartsWith("framework/"))
        {
            if (layer is "Domain" or "Domain.Shared" or "Application" or "Application.Contracts")
                return !web && !database;
            if (layer == "HttpApi") return !database;
        }
        return true;
    }
}
