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
        var product = project == "Nexus.Iam.IntegrationTests" && path.StartsWith("Products/", StringComparison.Ordinal)
            && !path.EndsWith("Tests.cs", StringComparison.Ordinal);
        if (product || !framework && !ProjectLayout.IsTest(project) &&
            project.Split('.') is ["Nexus", _, "Domain" or "Application" or "HttpApi", ..])
        {
            var violation = CheckDataAccess(root, product);
            if (violation != null) return violation;
        }
        if (!ProjectLayout.IsTest(project) && HasConfigurationRoute(root))
            return "禁止公开配置中心的查询、导出或转发路由";
        return null;
    }

    private static string? CheckDataAccess(CompilationUnitSyntax root, bool product)
    {
        foreach (var reference in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var name = reference.Identifier.ValueText;
            if (name is "FromSql" or "FromSqlRaw" or "FromSqlInterpolated" or "SqlQuery" or "SqlQueryRaw"
                or "ExecuteSql" or "ExecuteSqlAsync" or "ExecuteSqlRaw" or "ExecuteSqlRawAsync"
                or "ExecuteSqlInterpolated" or "ExecuteSqlInterpolatedAsync" or "StoredProcedure" or "CommandText"
                or "Npgsql" or "NpgsqlConnection" or "NpgsqlCommand" or "NpgsqlDataSource" or "Dapper"
                or "DbConnection" or "IDbConnection" or "SqlConnection" or "SqlCommand" or "DbCommand"
                or "GetDbConnection" or "CreateCommand" or "IgnoreQueryFilters" or "IDataFilter"
                or "ExecuteUpdate" or "ExecuteUpdateAsync" or "ExecuteDelete" or "ExecuteDeleteAsync")
                return "禁止绕过受控仓储访问数据 " + name;

            if (!product) continue;

            if (name == "DbSet" || reference is GenericNameSyntax { Identifier.ValueText: "Set" } set &&
                !IsRegisteredProductSource(set))
                return "隔离商品不得通过完整性检查直接查询客户或订单";

            // This sample shares a test assembly with IAM and File hosts, outside project reference checks.
            if (name is "IamDbContext" or "FileDbContext" or "ChangeTracker" or "Local" or "Disable"
                or "Find" or "FindAsync")
                return "禁止直接读取模块或跟踪数据 " + name;
            if (name != "Nexus") continue;
            var module = reference.Identifier.GetNextToken().GetNextToken();
            if (module.ValueText == "File" || module.ValueText == "Iam" &&
                module.GetNextToken().GetNextToken().ValueText is not ("IntegrationTests" or "Errors" or "Pagination" or "HttpApi"))
                return "隔离商品只能引用公开的宿主适配与契约 " + module.ValueText;
        }
        return null;
    }

    private static bool IsRegisteredProductSource(GenericNameSyntax set)
    {
        // Only the existing product queries and their relation adapters own separate query roots.
        if (set.TypeArgumentList.Arguments is not [IdentifierNameSyntax entity]) return false;
        if (entity.Identifier.ValueText is "Product" or "ProductPart" or "ProjectMembership") return true;
        if (entity.Identifier.ValueText != "OrderingCustomer" ||
            set.Parent?.Parent is not InvocationExpressionSyntax source) return false;

        // Customer reads must enter row authorization before any predicate or projection.
        if (source.Parent is MemberAccessExpressionSyntax
            { Name.Identifier.ValueText: "AsNoTracking", Parent: InvocationExpressionSyntax read })
            source = read;
        return source.Parent is ArgumentSyntax { Parent: ArgumentListSyntax arguments } argument &&
            arguments.Arguments.First() == argument &&
            arguments.Parent is InvocationExpressionSyntax
                { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Filter" or "Original" } };
    }

    private static bool HasConfigurationRoute(CompilationUnitSyntax root)
    {
        var mappings = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(call => call.Expression is MemberAccessExpressionSyntax member &&
                member.Name.Identifier.ValueText is "Map" or "MapGet" or "MapPost" or "MapMethods" or
                    "MapPut" or "MapDelete" or "MapPatch" or "MapGroup" or "MapForwarder")
            .Select(call => call.ArgumentList.Arguments);
        var attributes = root.DescendantNodes().OfType<AttributeSyntax>()
            .Where(attr => attr.Name.GetLastToken().ValueText is "Route" or "HttpGet" or "HttpPost" or
                "HttpPut" or "HttpDelete" or "HttpPatch")
            .Select(attr => attr.ArgumentList?.Arguments.FirstOrDefault()?.Expression);
        return attributes.Any(IsConfigurationPath) || mappings.Any(args =>
            IsConfigurationPath(args.FirstOrDefault()?.Expression) ||
            args.LastOrDefault()?.Expression is ParenthesizedLambdaExpressionSyntax handler &&
            ReadsConfiguration(handler));
    }

    private static bool IsConfigurationPath(ExpressionSyntax? expression)
    {
        if (expression is not LiteralExpressionSyntax literal) return false;
        var segments = literal.Token.ValueText.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Contains("nacos") ||
            segments is ["config" or "configs" or "configuration" or "configurations", ..] or
                ["api", "config" or "configs" or "configuration" or "configurations", ..];
    }

    private static bool ReadsConfiguration(ParenthesizedLambdaExpressionSyntax handler)
    {
        var names = handler.ParameterList.Parameters
            .Where(p => p.Type?.GetLastToken().ValueText == "IConfiguration")
            .Select(p => p.Identifier.ValueText).ToHashSet();
        if (names.Count == 0) return false;

        foreach (var name in handler.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (!names.Contains(name.Identifier.ValueText)) continue;
            if (name.Parent is ElementAccessExpressionSyntax index && index.Expression == name &&
                index.ArgumentList.Arguments.FirstOrDefault()?.Expression is not LiteralExpressionSyntax)
                return true;
            if (name.Parent is MemberAccessExpressionSyntax member && member.Expression == name &&
                member.Parent is InvocationExpressionSyntax call &&
                (member.Name.Identifier.ValueText is "AsEnumerable" or "GetChildren" ||
                 member.Name.Identifier.ValueText is "GetValue" or "GetSection" or "GetRequiredSection" &&
                 call.ArgumentList.Arguments.FirstOrDefault()?.Expression is not LiteralExpressionSyntax))
                return true;
        }
        return false;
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
