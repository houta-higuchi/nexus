namespace Nexus.Architecture.Tests.Rules;

internal static class ProjectLayout
{
    public static bool IsValid(string path)
    {
        var parts = path.Split('/');
        var name = Path.GetFileNameWithoutExtension(path);
        if (parts is ["test", _, _])
            return IsTest(name) && parts[1] == name && parts[2] == name + ".csproj";
        if (parts is ["modules", var module, _, _, _])
        {
            if (!name.StartsWith($"Nexus.{module}.", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        else if (parts is not ["framework" or "gateways" or "services", _, _, _])
            return false;

        return parts[^3] == (IsTest(name) ? "test" : "src") && parts[^2] == name && parts[^1] == name + ".csproj";
    }

    public static bool HasValidDirectory(string project, string path, bool framework = false)
    {
        var parts = path.Split('/');
        if (parts.Length == 1)
            return path == "Program.cs" || path == project.Replace(".", "") + "Module.cs";
        if (parts.Any(p => p is "Misc" or "Common" or "Helpers" or "Utils"))
            return false;
        if (framework) return true;
        if (project.EndsWith(".Domain", StringComparison.Ordinal))
            return parts[0] == "Data" || parts.Length >= 3 && !parts.Contains("Dtos");
        if (project.EndsWith(".EntityFrameworkCore", StringComparison.Ordinal))
            return parts[0] is "Data" or "Interceptors" ||
                parts[0] is "Configurations" or "Repositories" && parts.Length >= 3;
        if (project.EndsWith(".HttpApi", StringComparison.Ordinal))
            return parts[0] is "Attributes" or "Filters" or "ModelBinders" or "Converters" ||
                parts[0] is "Controllers" or "Requests" or "Responses" && parts.Length >= 3;
        return true;
    }

    public static bool IsTest(string name) =>
        name.EndsWith("Tests", StringComparison.Ordinal) || name.EndsWith(".TestBase", StringComparison.Ordinal);

    public static string ExpectedNamespace(string project, string path, bool framework)
    {
        var directories = path.Split('/')[..^1];
        var layer = framework ? "" : string.Join(".", project.Split('.').Skip(2));
        if (layer is "Domain.Shared" or "Domain" or "Application.Contracts" or "Application")
        {
            var module = project[..^(layer.Length + 1)];
            if (directories.Length > 1 && directories[^1] is
                "Constants" or "Enums" or "Entities" or "ValueObjects" or "DomainServices" or "Policies" or
                "Repositories" or "ReadModels" or "Results" or "Specifications" or "Exceptions" or
                "Events" or "EventHandlers" or "Inputs" or "Outputs" or "Mappings" or "Validators" or
                "Queries" or "Workflows" or "BackgroundJobs")
                directories = directories[..^1];
            return string.Join(".", directories.Prepend(module));
        }
        if (layer is "EntityFrameworkCore" or "HttpApi")
            directories = directories.Skip(1).ToArray();
        return string.Join(".", directories.Prepend(project));
    }

    public static bool HasValidRole(string project, string path, string name, bool isInterface)
    {
        if (IsTest(project)) return true;
        var parts = path.Split('/');
        if (name.EndsWith("Input", StringComparison.Ordinal) || name.EndsWith("Dto", StringComparison.Ordinal))
        {
            if (!project.EndsWith(".Application.Contracts", StringComparison.Ordinal)) return false;
            if (name.EndsWith("Input", StringComparison.Ordinal))
                return parts is [_, .., "Inputs", _];
            return parts is [_, .., "Outputs", _] or ["Pagination", _];
        }
        if (name.EndsWith("Repository", StringComparison.Ordinal))
            return isInterface
                ? project.EndsWith(".Domain", StringComparison.Ordinal) && parts is [_, .., "Repositories", _]
                : project.EndsWith(".EntityFrameworkCore", StringComparison.Ordinal) && parts is ["Repositories", _, .., _];
        if (name.EndsWith("Controller", StringComparison.Ordinal))
            return project.EndsWith(".HttpApi", StringComparison.Ordinal) && parts is ["Controllers", _, .., _];
        return true;
    }
}
