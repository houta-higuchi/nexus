using System.Reflection;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.HttpApi.Users;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Permissions;
using Nexus.Iam.TestBase.Fixtures;
using Nexus.Iam.Users;
using Volo.Abp.Application.Services;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Architecture;

public class ArchitectureTests
{
    public ArchitectureTests()
    {
    }

    private static readonly Dictionary<string, string[]> Allowed = new Dictionary<string, string[]>()
    {
        ["Domain.Shared"] = Array.Empty<string>(),
        ["Domain"] = new string[] { "Domain.Shared" },
        ["Application.Contracts"] = new string[] { "Domain.Shared" },
        ["Application"] = new string[] { "Domain", "Application.Contracts" },
        ["EntityFrameworkCore"] = new string[] { "Domain" },
        ["HttpApi"] = new string[] { "Application.Contracts" }
    };

    private static DirectoryInfo SolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Nexus.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory;
    }

    [Fact]
    public void Solution_projects_and_source_files_follow_the_layout()
    {
        var root = SolutionDirectory().FullName;
        var projects = XDocument.Load(Path.Combine(root, "Nexus.slnx")).Descendants("Project")
            .Select(p => p.Attribute("Path")!.Value).ToArray();
        var onDisk = new[] { "framework", "gateways", "modules", "services" }
            .SelectMany(area => Directory.EnumerateFiles(Path.Combine(root, area), "*.csproj", SearchOption.AllDirectories))
            .Select(file => RelativePath(root, file))
            .Where(path => !path.Split('/').Any(p => p is "bin" or "obj"));
        Assert.Equal(onDisk.Order(), projects.Order());

        var references = new Dictionary<string, string[]>();
        var errors = new List<string>();
        foreach (var project in projects)
        {
            Assert.True(ProjectLayout.IsValid(project), project);
            var file = Path.Combine(root, project);
            var folder = Path.GetDirectoryName(file)!;
            Assert.True(File.Exists(Path.Combine(folder, "README.md")), project);
            references[project] = XDocument.Load(file).Descendants("ProjectReference")
                .Select(r => Path.GetFullPath(r.Attribute("Include")!.Value.Replace('\\', '/'), folder))
                .Select(target => RelativePath(root, target)).ToArray();
            Assert.All(references[project], target => Assert.Contains(target, projects));

            foreach (var source in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                var path = RelativePath(folder, source);
                if (path.Split('/')[0] is "bin" or "obj") continue;
                var entryType = path == "Program.cs"
                    ? Assembly.Load(Path.GetFileName(folder)).EntryPoint?.DeclaringType?.Name
                    : null;
                var error = SourceRules.Check(Path.GetFileName(folder), path, File.ReadAllText(source), entryType);
                if (error != null) errors.Add($"{RelativePath(root, source)} {error}");
            }
        }
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));

        const string nacos = "framework/src/Nexus.Configuration.Nacos/Nexus.Configuration.Nacos.csproj";
        const string iamHost = "services/src/Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.csproj";
        Assert.Contains(nacos, references[iamHost]);
        Assert.DoesNotContain(Reachable(nacos), path => path.StartsWith("modules/", StringComparison.Ordinal));

        foreach (var (project, direct) in references)
        {
            var module = Path.Combine(root, Path.GetDirectoryName(project)!, ModuleRules.ModuleName(project) + ".cs");
            Assert.True(File.Exists(module), project);
            Assert.True(ModuleRules.IsValid(project, File.ReadAllText(module), direct, Reachable(project)), project);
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

    private static string RelativePath(string root, string file) =>
        Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');

    [Fact]
    public void Every_http_action_uses_its_injected_contract_or_a_protocol_binding()
    {
        var controllers = typeof(UserController).Assembly.GetExportedTypes()
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ControllerBase)));
        Assert.All(controllers, controller => Assert.True(ControllerRules.HasValidActions(controller), controller.FullName));
    }

    [Fact]
    public void Contracts_publish_the_builtin_permission_names_and_definition_provider()
    {
        var contracts = typeof(IUserAppService).Assembly;
        Assert.Same(contracts, typeof(IamPermissions).Assembly);
        Assert.Equal(["IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
            "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench"], IamPermissions.Names);
        Assert.Single(contracts.GetExportedTypes(), type =>
            type.Namespace == "Nexus.Iam.Permissions" &&
            type.IsSubclassOf(typeof(Volo.Abp.Authorization.Permissions.PermissionDefinitionProvider)));
    }

    [Fact]
    public void Layer_references_and_module_dependencies_match()
    {
        var directory = SolutionDirectory();
        var root = Path.Combine(directory.FullName, "modules", "iam", "src");
        foreach (var (layer, dependencies) in Allowed)
        {
            var name = "Nexus.Iam." + layer;
            var project = XDocument.Load(Path.Combine(root, name, name + ".csproj"));
            var references = project.Descendants("ProjectReference")
                .Select(x => Path.GetFileNameWithoutExtension(x.Attribute("Include")!.Value));
            Assert.DoesNotContain(project.Descendants("PackageReference"), package =>
                package.Attribute("Include")?.Value.Contains("Nacos", StringComparison.OrdinalIgnoreCase) == true);
            var assembly = Assembly.Load(name);
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
                reference.Name!.Contains("Nacos", StringComparison.OrdinalIgnoreCase));
            var module = Assert.Single(assembly.GetExportedTypes(), t => t.IsSubclassOf(typeof(AbpModule)));
            var dependsOn = module.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(a => a.GetDependedTypes()).Select(t => t.Assembly.GetName().Name!)
                .Where(n => n.StartsWith("Nexus.", StringComparison.Ordinal));
            var expected = dependencies.Select(d => "Nexus.Iam." + d).Order().ToArray();
            Assert.Equal(expected, references.Order());
            Assert.Equal(expected, dependsOn.Order());
            if (layer != "EntityFrameworkCore")
                Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a =>
                    a.Name!.Contains("EntityFrameworkCore") || a.Name.StartsWith("Npgsql"));
        }
    }

    [Fact]
    public async Task Api_description_exposes_the_Iam_contracts_for_client_generation()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = fixture.Api();
        var definition = await api.GetStringAsync("/api/abp/api-definition?includeTypes=true");
        foreach (var contract in typeof(IUserAppService).Assembly.GetTypes()
                     .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)))
        {
            if (contract.GetCustomAttribute<Volo.Abp.RemoteServiceAttribute>()?.IsEnabled == false)
                Assert.DoesNotContain(contract.FullName!, definition);
            else
                Assert.Contains(contract.FullName!, definition);
        }
        Assert.Contains("Nexus.Iam.Users.IUserAppService", definition);
        foreach (var type in new[]
        {
            "Applications.CreateApplicationInput", "Applications.UpdateApplicationInput", "Applications.ApplicationSummaryDto",
            "Registration.CreateClientInput", "Registration.UpdateClientInput", "Registration.ClientSummaryDto",
            "Roles.CreateRoleInput", "Roles.UpdateRoleInput", "Roles.RoleSummaryDto",
            "Users.CreateUserInput", "Users.UpdateUserInput", "Users.UserSummaryDto"
        })
            Assert.Contains("Nexus.Iam." + type, definition);
        Assert.DoesNotContain("Nexus.Iam.Authentication.LoginApplicationDto", definition);
        Assert.DoesNotContain(nameof(IamDbContext), definition);
    }

    [Fact]
    public Task Remote_interfaces_resolve_from_the_container_and_are_implemented_by_controllers() =>
        ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(services =>
        {
            foreach (var contract in typeof(IUserAppService).Assembly.GetTypes()
                         .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)))
            {
                Assert.NotNull(services.GetRequiredService(contract));
                if (contract.GetCustomAttribute<Volo.Abp.RemoteServiceAttribute>()?.IsEnabled == false)
                {
                    Assert.DoesNotContain(typeof(UserController).Assembly.GetExportedTypes(), contract.IsAssignableFrom);
                    continue;
                }
                var controller = Assert.Single(typeof(UserController).Assembly.GetExportedTypes(),
                    type => type.IsSubclassOf(typeof(ControllerBase)) && contract.IsAssignableFrom(type));
                Assert.Contains(Assert.Single(controller.GetConstructors()).GetParameters(),
                    p => p.ParameterType == contract);
            }
            return Task.CompletedTask;
        });
}
