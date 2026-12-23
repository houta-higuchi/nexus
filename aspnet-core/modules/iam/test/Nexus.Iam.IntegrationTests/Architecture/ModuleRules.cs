using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Nexus.Iam.IntegrationTests.Architecture;

internal static class ModuleRules
{
    public static bool IsValid(string path, string source, string[] references, IEnumerable<string> reachable)
    {
        if (path.Split('/') is ["modules", var owner, "src", ..])
        {
            foreach (var reference in references)
            {
                if (reference.Split('/') is ["modules", var other, ..] && owner != other &&
                    !reference.EndsWith(".Application.Contracts.csproj", StringComparison.Ordinal))
                    return false;
            }
        }

        var classes = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.Identifier.ValueText == ModuleName(path)).ToArray();
        if (classes is not [var module] || module.BaseList?.Types.Any(t =>
                t.Type.GetLastToken().ValueText == "AbpModule") != true)
            return false;
        var dependencies = module.AttributeLists.SelectMany(list => list.Attributes)
            .Where(a => a.Name.GetLastToken().ValueText is "DependsOn" or "DependsOnAttribute")
            .SelectMany(a => a.DescendantNodes().OfType<TypeOfExpressionSyntax>())
            .Select(t => t.Type.GetLastToken().ValueText)
            .Where(t => t.StartsWith("Nexus", StringComparison.Ordinal)).ToHashSet();

        // 集成测试通过多个宿主引用业务层，测试模块只装配实际使用的模块。
        if (path.EndsWith(".IntegrationTests.csproj", StringComparison.Ordinal))
            return dependencies.IsSubsetOf(reachable.Select(ModuleName)) &&
                dependencies.IsSupersetOf(references.Where(r => r.Contains("/test/")).Select(ModuleName));
        return dependencies.SetEquals(references.Select(ModuleName));
    }

    public static string ModuleName(string path) => Path.GetFileNameWithoutExtension(path).Replace(".", "") + "Module";
}
