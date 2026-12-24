using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Nexus.Architecture.Tests.Rules;

internal static class ModuleRules
{
    public static bool IsValid(string path, string? source, string[] references, IEnumerable<string> reachable,
        IReadOnlySet<string>? modules = null)
    {
        if (!references.All(r => DependencyRules.CanReference(path, r))) return false;
        if (reachable.Contains(path, StringComparer.OrdinalIgnoreCase)) return false;
        if (source == null)
            return path.StartsWith("framework/") || ProjectLayout.IsTest(Path.GetFileNameWithoutExtension(path));

        // 纯库只参与编译依赖检查，不能被列为待装配的模块。
        if (modules != null)
        {
            references = references.Where(modules.Contains).ToArray();
            reachable = reachable.Where(modules.Contains);
        }

        var classes = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.Identifier.ValueText == ModuleName(path)).ToArray();
        if (classes is not [var module] || module.BaseList?.Types.Any(t =>
                t.Type.GetLastToken().ValueText == "AbpModule") != true)
            return false;
        var aliases = module.Ancestors().SelectMany(scope => scope.ChildNodes().OfType<UsingDirectiveSyntax>())
            .Where(u => u.Alias != null).ToArray();

        string Resolve(TypeSyntax type, bool attribute = false)
        {
            var name = type.GetLastToken().ValueText;
            if (type is not IdentifierNameSyntax) return name;
            var alias = aliases.FirstOrDefault(u => u.Alias!.Name.Identifier.ValueText == name ||
                attribute && u.Alias!.Name.Identifier.ValueText == name + "Attribute");
            return alias?.NamespaceOrType.GetLastToken().ValueText ?? name;
        }

        var dependencies = module.AttributeLists.SelectMany(list => list.Attributes)
            .Where(a => Resolve(a.Name, attribute: true) is "DependsOn" or "DependsOnAttribute")
            .SelectMany(a => a.DescendantNodes().OfType<TypeOfExpressionSyntax>())
            .Select(t => Resolve(t.Type))
            .Where(t => t.StartsWith("Nexus", StringComparison.Ordinal)).ToHashSet();

        // 集成测试通过多个宿主引用业务层，测试模块只装配实际使用的模块。
        if (path.EndsWith(".IntegrationTests.csproj", StringComparison.Ordinal))
            return dependencies.IsSubsetOf(reachable.Select(ModuleName)) &&
                dependencies.IsSupersetOf(references.Where(r => r.Contains("/test/")).Select(ModuleName));
        return dependencies.SetEquals(references.Select(ModuleName));
    }

    public static string ModuleName(string path) => Path.GetFileNameWithoutExtension(path).Replace(".", "") + "Module";
}
