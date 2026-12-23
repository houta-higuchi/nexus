using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Nexus.Architecture.Tests.Rules;

internal static class SourceRules
{
    public static string? Check(string project, string path, string source, string? entryType = null,
        bool framework = false)
    {
        var root = CSharpSyntaxTree.ParseText(source, path: path).GetCompilationUnitRoot();
        if (IsGenerated(project, path, root)) return null;
        if (!ProjectLayout.HasValidDirectory(project, path, framework)) return "目录不符合职责约定";
        var topLevel = root.Members.OfType<GlobalStatementSyntax>().Any();
        if (!topLevel || root.Members.Any(m => m is not GlobalStatementSyntax))
        {
            var expected = ProjectLayout.ExpectedNamespace(project, path, framework);
            if (root.Members is not [FileScopedNamespaceDeclarationSyntax ns] || ns.Name.ToString() != expected)
                return "需要文件范围命名空间 " + expected;
        }

        var declarations = root.DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .Where(d => d.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)
            .Where(d => d is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
            .ToArray();
        var exported = declarations.Where(d => d.Modifiers.Any(SyntaxKind.PublicKeyword)).ToArray();
        if (exported.Length > 1) return "一个文件最多声明一个公开顶级类型";
        foreach (var type in declarations)
        {
            var name = type is BaseTypeDeclarationSyntax named ? named.Identifier.ValueText :
                ((DelegateDeclarationSyntax)type).Identifier.ValueText;
            var entry = path == "Program.cs" && name == entryType && type is ClassDeclarationSyntax host &&
                host.Members.OfType<MethodDeclarationSyntax>().Any(m =>
                    m.Identifier.ValueText == "Main" && m.Modifiers.Any(SyntaxKind.StaticKeyword));
            if (!entry && type.Modifiers.Any(SyntaxKind.PublicKeyword) && name != Path.GetFileNameWithoutExtension(path))
                return "公开顶级类型需要同名文件 " + name + ".cs";
            if (!framework && !ProjectLayout.HasValidRole(project, path, name, type is InterfaceDeclarationSyntax))
                return "类型职责与项目或目录不一致 " + name;
        }

        if (root.DescendantNodes().OfType<TypeDeclarationSyntax>().Any(t => t.ParameterList != null))
            return "需要显式构造函数";
        if (root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Any(p =>
            p.ExpressionBody != null || p.AccessorList?.Accessors.Any(a => a.Body == null) == true))
            return "需要显式属性访问器";
        if (!ProjectLayout.IsTest(project) && path.Contains('/') &&
            root.DescendantNodes().OfType<SimpleNameSyntax>().Any(n =>
                n.Identifier.ValueText is "RequestServices" or "LazyServiceProvider" or "IServiceProvider"
                    or "GetRequiredService" or "GetService" or "GetServices" or "GetKeyedService"
                    or "GetRequiredKeyedService" or "FromServices" or "FromServicesAttribute"
                    or "FromKeyedServices" or "FromKeyedServicesAttribute"))
            return "服务只能在装配边界解析";
        return null;
    }

    private static bool IsGenerated(string project, string path, CompilationUnitSyntax root)
    {
        if (project.EndsWith(".EntityFrameworkCore", StringComparison.Ordinal) &&
            path.Split('/') is ["Migrations", var file] &&
            (file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal) ||
             file.Length > 15 && file[14] == '_' && file.Take(14).All(char.IsAsciiDigit)))
            return true;

        // 隔离集成样例与迁移同项目，只有 EF 生成的迁移类使用带时间戳的文件名。
        if (project.EndsWith(".IntegrationTests", StringComparison.Ordinal) &&
            path.Split('/') is ["Migrations", var migration] &&
            migration.Length > 18 && migration[14] == '_' && migration.Take(14).All(char.IsAsciiDigit) &&
            root.Members is [NamespaceDeclarationSyntax ns] && ns.Name.ToString() == project + ".Migrations" &&
            ns.Members is [ClassDeclarationSyntax type] && type.Modifiers.Any(SyntaxKind.PartialKeyword) &&
            migration[15..] == type.Identifier.ValueText + ".cs" &&
            type.BaseList?.Types is [var parent] && parent.Type.ToString() == "Migration" &&
            type.Members is [MethodDeclarationSyntax up, MethodDeclarationSyntax down] &&
            up.Identifier.ValueText == "Up" && down.Identifier.ValueText == "Down" &&
            up.Modifiers.Any(SyntaxKind.OverrideKeyword) && down.Modifiers.Any(SyntaxKind.OverrideKeyword))
            return true;

        return path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase) ||
            root.GetLeadingTrivia().Any(t =>
                (t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)) &&
                t.ToString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase));
    }
}
