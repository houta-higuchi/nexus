using System.Reflection;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.FileSystemGlobbing;
using Nexus.Architecture.Tests.Rules;
using Volo.Abp.Application.Services;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.Architecture.Tests.Solution;

public sealed class ArchitectureTests
{
    private readonly string root;
    private readonly string[] projects;

    public ArchitectureTests()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !System.IO.File.Exists(Path.Combine(directory.FullName, "Nexus.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        root = directory.FullName;
        projects = XDocument.Load(Path.Combine(root, "Nexus.slnx")).Descendants("Project")
            .Select(p => p.Attribute("Path")!.Value).ToArray();
    }

    [Fact]
    public void Admin_access_cannot_accept_permission_names_as_a_substitute_for_an_operation()
    {
        var contract = Assembly.Load("Nexus.Iam.Application.Contracts").GetType("Nexus.Iam.Authorization.IAdminAccess", true)!;
        Assert.DoesNotContain(contract.GetMethods(), method =>
            method.GetParameters().Any(parameter => parameter.ParameterType == typeof(string[])));
    }

    [Fact]
    public void Online_entry_points_cannot_use_the_frozen_matrix_or_migration_switch()
    {
        var violations = new List<string>();
        foreach (var project in projects.Where(p => p.Contains("/src/")))
        {
            var folder = Path.GetDirectoryName(Path.Combine(root, project))!;
            foreach (var source in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                var path = RelativePath(root, source);
                if (path.Split('/').Any(p => p is "bin" or "obj" or "Migrations") ||
                    path is "modules/iam/src/Nexus.Iam.Domain/Authorization/Policies/LegacyOperations.cs"
                        or "modules/iam/src/Nexus.Iam.Domain/Authorization/DomainServices/GrantComparison.cs") continue;
                var text = System.IO.File.ReadAllText(source);
                if (!text.Contains("LegacyOperations") && !text.Contains("GrantComparison") &&
                    !text.Contains("File:Authorization:Migration")) continue;
                var syntax = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
                foreach (var key in syntax.DescendantNodes().OfType<LiteralExpressionSyntax>()
                    .Where(t => t.Token.ValueText == "File:Authorization:Migration"))
                {
                    // The removed setting can only trigger a startup error.
                    if (key.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault()?.Statement is not ThrowStatementSyntax)
                        violations.Add(path);
                }
                var names = syntax.DescendantNodes().OfType<SimpleNameSyntax>().Select(n => n.Identifier.ValueText);
                if (names.Contains("LegacyOperations") || names.Contains("GrantComparison") &&
                    path is not ("services/src/Nexus.DbMigrator/Commands/MigrationCommand.cs"
                        or "modules/iam/src/Nexus.Iam.Domain/Authorization/DomainServices/IamMigration.cs"))
                    violations.Add(path);
            }
        }
        Assert.Empty(violations);
    }

    [Fact]
    public void Product_business_methods_use_the_repository_without_authorization_or_tenant_overrides()
    {
        var path = Path.Combine(root, "modules/iam/test/Nexus.Iam.IntegrationTests/Products/ProductService.cs");
        var syntax = CSharpSyntaxTree.ParseText(System.IO.File.ReadAllText(path)).GetCompilationUnitRoot();
        Assert.DoesNotContain(syntax.Usings, u => u.Name?.ToString().StartsWith("Nexus.Iam.") == true);
        var names = syntax.DescendantNodes().OfType<SimpleNameSyntax>().Select(n => n.Identifier.ValueText);
        Assert.DoesNotContain(names, name => name is "IgnoreQueryFilters" or "Disable" or "CurrentTenant"
            or "TenantId" or "OwnerId" or "OrganizationId" or "CurrentUser" or "HttpContext"
            or "ProductDatabase" or "DbContext" or "IsInRole" or "SaveChanges" or "SaveChangesAsync"
            or "ExecuteUpdate" or "ExecuteUpdateAsync" or "ExecuteDelete" or "ExecuteDeleteAsync"
            or "IAdminAccess" or "IAdminDecision" or "AuthorizationExecution" or "RowAuthorization");
    }

    [Fact]
    public void Solution_projects_and_source_files_follow_the_layout()
    {
        var onDisk = new[] { "framework", "gateways", "modules", "services", "test" }
            .SelectMany(area => Directory.EnumerateFiles(Path.Combine(root, area), "*.csproj", SearchOption.AllDirectories))
            .Select(file => RelativePath(root, file))
            .Where(path => !path.Split('/').Any(p => p is "bin" or "obj"));
        Assert.Equal(onDisk.Order(), projects.Order());

        var errors = new List<string>();
        foreach (var project in projects)
        {
            Assert.True(ProjectLayout.IsValid(project), project);
            var folder = Path.GetDirectoryName(Path.Combine(root, project))!;
            Assert.True(System.IO.File.Exists(Path.Combine(folder, "README.md")), project);
            foreach (var source in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                var path = RelativePath(folder, source);
                if (path.Split('/')[0] is "bin" or "obj") continue;
                var name = Path.GetFileName(folder);
                var entry = path == "Program.cs" ? Assembly.Load(name).EntryPoint?.DeclaringType?.Name : null;
                var error = SourceRules.Check(name, path, System.IO.File.ReadAllText(source), entry, project.StartsWith("framework/"));
                if (error != null) errors.Add($"{RelativePath(root, source)} {error}");
            }
        }
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    [Fact]
    public void Layer_references_and_module_dependencies_match()
    {
        var references = projects.ToDictionary(project => project, DirectReferences);
        const string nacos = "framework/src/Nexus.Configuration.Nacos/Nexus.Configuration.Nacos.csproj";
        const string iamHost = "services/src/Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.csproj";
        Assert.Contains(nacos, references[iamHost]);
        Assert.DoesNotContain(Reachable(nacos), path => path.StartsWith("modules/", StringComparison.Ordinal));

        var modules = projects.Where(p => System.IO.File.Exists(ModuleFile(p))).ToHashSet();
        foreach (var (project, direct) in references)
        {
            var source = modules.Contains(project) ? System.IO.File.ReadAllText(ModuleFile(project)) : null;
            Assert.True(ModuleRules.IsValid(project, source, direct, Reachable(project), modules), project);
            if (project.Split('/')[^3] == "test") continue;

            var assembly = Assembly.Load(Path.GetFileNameWithoutExtension(project));
            foreach (var reference in assembly.GetReferencedAssemblies())
                Assert.True(DependencyRules.CanUse(project, reference.Name!), $"{project} -> {reference.Name}");
            var entries = assembly.GetExportedTypes().Where(t => t.IsSubclassOf(typeof(AbpModule)));
            if (source == null)
            {
                Assert.Empty(entries);
                continue;
            }
            var entry = Assert.Single(entries);
            Assert.Equal(ModuleRules.ModuleName(project), entry.Name);
            var dependsOn = entry.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(a => a.GetDependedTypes()).Select(t => t.Assembly.GetName().Name!)
                .Where(n => n.StartsWith("Nexus.", StringComparison.Ordinal));
            Assert.Equal(direct.Where(modules.Contains).Select(Path.GetFileNameWithoutExtension).Order(), dependsOn.Order());
        }

        IEnumerable<string> Reachable(string project)
        {
            var seen = new HashSet<string>();
            var queue = new Queue<string>(references[project]);
            while (queue.TryDequeue(out var reference))
            {
                if (!seen.Add(reference)) continue;
                yield return reference;
                foreach (var dependency in references[reference]) queue.Enqueue(dependency);
            }
        }
    }

    private string ModuleFile(string path) =>
        Path.Combine(root, Path.GetDirectoryName(path)!, ModuleRules.ModuleName(path) + ".cs");

    private string[] DirectReferences(string project)
    {
        var file = Path.Combine(root, project);
        var document = XDocument.Load(file);
        foreach (var item in document.Descendants().Where(e => e.Name.LocalName is "PackageReference" or "FrameworkReference" or "Reference"))
        {
            if (item.Attribute("Include")?.Value is not { } name) continue;
            Assert.True(DependencyRules.CanUse(project, name), $"{project} -> {name}");
        }

        var references = new List<string>();
        foreach (var item in document.Descendants("ProjectReference"))
        {
            var target = Path.GetFullPath(item.Attribute("Include")!.Value.Replace('\\', '/'), Path.GetDirectoryName(file)!);
            var pattern = RelativePath(root, target);
            var matches = new Matcher(StringComparison.Ordinal).AddInclude(pattern).Match(projects).Files.ToArray();
            Assert.True(matches.Length > 0, $"{project} -> {pattern}");
            foreach (var match in matches)
            {
                Assert.True(DependencyRules.CanReference(project, match.Path), $"{project} -> {match.Path}");
                references.Add(match.Path);
            }
        }
        return references.ToArray();
    }

    [Fact]
    public void Published_error_codes_are_well_formed_and_unique_across_production_assemblies()
    {
        var codes = projects.Where(project => project.Split('/')[^3] == "src")
            .Select(project => Assembly.Load(Path.GetFileNameWithoutExtension(project)))
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.Name.EndsWith("ErrorCodes", StringComparison.Ordinal))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string?)field.GetRawConstantValue() ?? "")
            .ToArray();

        Assert.NotEmpty(codes);
        Assert.Empty(ErrorCodeRules.InvalidOrDuplicate(codes));
    }

    [Fact]
    public void Every_http_action_uses_its_injected_contract_or_a_protocol_binding()
    {
        var layers = projects.Where(p => p.Split('/') is ["modules", _, "src", ..])
            .ToDictionary(p => p, p => Assembly.Load(Path.GetFileNameWithoutExtension(p)).GetExportedTypes());
        var controllers = layers.Where(p => DependencyRules.Layer(p.Key) == "HttpApi").SelectMany(p => p.Value)
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ControllerBase))).ToArray();
        Assert.All(controllers, c => Assert.True(ControllerRules.HasValidActions(c), c.FullName));

        var services = layers.Where(p => DependencyRules.Layer(p.Key) == "Application").SelectMany(p => p.Value)
            .Where(t => t.IsClass && !t.IsAbstract).ToArray();
        var contracts = layers.Where(p => DependencyRules.Layer(p.Key) == "Application.Contracts").SelectMany(p => p.Value)
            .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t));
        foreach (var contract in contracts)
        {
            Assert.True(ControllerRules.HasValidContract(contract), contract.FullName);
            var service = Assert.Single(services, contract.IsAssignableFrom);
            Assert.True(ControllerRules.HasValidPublication(contract, service, controllers), contract.FullName);
        }
    }

    private static string RelativePath(string root, string file) =>
        Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
}
