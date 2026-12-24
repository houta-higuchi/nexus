using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Xunit;

namespace Nexus.Architecture.Tests.Rules;

public sealed class StructureRuleTests
{
    public StructureRuleTests()
    {
    }

    [Theory]
    [InlineData("app.MapGet(\"/api/iam/config\", ReadDisplaySettings);", true)]
    [InlineData("app.MapGet(\"/api/settings/{key}\", (string key, IConfiguration c) => c[key]);", false)]
    [InlineData("app.MapGet(\"/api/settings\", (string key, IConfiguration c) => c.GetValue<string>(key));", false)]
    [InlineData("app.MapGet(\"/api/settings\", (IConfiguration c) => c.AsEnumerable());", false)]
    [InlineData("app.MapGet(\"/api/settings/{key}\", (string key, Catalog c) => c[key]);", true)]
    [InlineData("app.MapGet(\"/api/iam/config\", (IConfiguration c) => c[\"Public:Theme\"]);", true)]
    [InlineData("app.MapGet(\"/api/config/{key}\", Read);", false)]
    [InlineData("app.MapForwarder(\"/nacos/{**path}\", target);", false)]
    [InlineData("[HttpGet(\"configuration\")] void Export() {}", false)]
    [InlineData("app.MapGet(\"/api/iam/audit\", List);", true)]
    [InlineData("var url = config[\"Nacos:ServerUrl\"];", true)]
    public void Http_routes_do_not_offer_configuration_queries_or_proxies(string code, bool expected)
    {
        var result = SourceRules.Check("Nexus.WebGateway", "Program.cs", code);
        Assert.Equal(expected, result == null);
    }

    [Theory]
    [InlineData("test/Nexus.Architecture.Tests/Nexus.Architecture.Tests.csproj", true)]
    [InlineData("test/Nexus.Desk/Nexus.Desk.csproj", false)]
    [InlineData("framework/test/Nexus.TestBase/Nexus.TestBase.csproj", true)]
    [InlineData("framework/test/Nexus.Core.Tests/Nexus.Core.Tests.csproj", true)]
    [InlineData("framework/src/Nexus.Core/Nexus.Core.csproj", true)]
    [InlineData("services/src/Nexus.Desk/Nexus.Desk.csproj", true)]
    [InlineData("services/Nexus.Desk/Nexus.Desk.csproj", false)]
    [InlineData("modules/iam/test/Nexus.Iam.Domain.Tests/Nexus.Iam.Domain.Tests.csproj", true)]
    [InlineData("modules/iam/src/Nexus.Iam.Domain.Tests/Nexus.Iam.Domain.Tests.csproj", false)]
    [InlineData("modules/iam/src/Nexus.Iam.Domain/Other.csproj", false)]
    [InlineData("modules/files/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj", false)]
    public void Projects_follow_their_module_and_build_role(string path, bool expected)
    {
        Assert.Equal(expected, ProjectLayout.IsValid(path));
    }

    [Theory]
    [InlineData("Nexus.Iam.Domain", "Users/Entities/User.cs", true)]
    [InlineData("Nexus.Iam.Domain", "Users/User.cs", false)]
    [InlineData("Nexus.Iam.Domain", "Users/Utils/User.cs", false)]
    [InlineData("Nexus.Iam.Domain", "Users/Dtos/User.cs", false)]
    [InlineData("Nexus.AuthServer", "Program.cs", true)]
    [InlineData("Nexus.AuthServer", "Login.cs", false)]
    [InlineData("Nexus.AuthServer", "Authentication/Common/Login.cs", false)]
    [InlineData("Nexus.Iam.HttpApi", "Controllers/Users/UserController.cs", true)]
    [InlineData("Nexus.Iam.HttpApi", "Controllers/UserController.cs", false)]
    [InlineData("Nexus.Iam.EntityFrameworkCore", "Configurations/Users/UserConfiguration.cs", true)]
    [InlineData("Nexus.Iam.EntityFrameworkCore", "Configurations/UserConfiguration.cs", false)]
    public void Sources_belong_in_responsibility_directories(string project, string path, bool expected)
    {
        Assert.Equal(expected, ProjectLayout.HasValidDirectory(project, path));
    }

    [Theory]
    [InlineData("Role", "public class Role { public enum Category { A } }", true)]
    [InlineData("Role", "public class Role<T> {}", true)]
    [InlineData("Role", "public interface IRole {}", false)]
    [InlineData("Role", "public enum Role {} public delegate void Notify();", false)]
    [InlineData("Role", "public record Role; public struct Policy {}", false)]
    [InlineData("Role", "internal class Metadata {}", true)]
    [InlineData("Role", "public class Role(string name) {}", false)]
    [InlineData("Role", "public class Role { public int Number { get; set; } }", false)]
    [InlineData("Role", "public class Role { public string Name => string.Empty; }", false)]
    [InlineData("Role", "public class Role { void Load() => provider.GetService<Role>(); }", false)]
    [InlineData("Role", "public class Role { void Load() => provider.GetRequiredKeyedService<Role>(1); }", false)]
    [InlineData("Role", "public class Role {} // GetService", true)]
    public void Only_one_explicit_public_top_level_declaration_matches_its_file(
        string file, string declaration, bool expected)
    {
        var result = SourceRules.Check("Nexus.Iam.Domain", $"Roles/Entities/{file}.cs",
            "namespace Nexus.Iam.Roles; " + declaration);
        Assert.Equal(expected, result == null);
    }

    [Theory]
    [InlineData("Nexus.Iam.Application", "Organizations/Departments/DepartmentAppService.cs", "Nexus.Iam.Organizations.Departments", "class DepartmentAppService", true)]
    [InlineData("Nexus.Iam.Application", "Organizations/Departments/DepartmentAppService.cs", "Nexus.Iam.Organizations", "class DepartmentAppService", false)]
    [InlineData("Nexus.Iam.Application.Contracts", "Organizations/Departments/IDepartmentAppService.cs", "Nexus.Iam.Organizations.Departments", "interface IDepartmentAppService", true)]
    [InlineData("Nexus.Iam.Application.Contracts", "Organizations/Departments/Inputs/CreateDepartmentInput.cs", "Nexus.Iam.Organizations.Departments", "class CreateDepartmentInput", true)]
    [InlineData("Nexus.Iam.Domain", "Organizations/Departments/Entities/Department.cs", "Nexus.Iam.Organizations.Departments", "class Department", true)]
    [InlineData("Nexus.Iam.Domain", "Users/Repositories/IUserRepository.cs", "Nexus.Iam.Users", "interface IUserRepository", true)]
    [InlineData("Nexus.Iam.Domain", "Users/Entities/IUserRepository.cs", "Nexus.Iam.Users", "interface IUserRepository", false)]
    [InlineData("Nexus.Iam.Domain", "Users/Entities/UserDto.cs", "Nexus.Iam.Users", "class UserDto", false)]
    [InlineData("Nexus.Iam.Application.Contracts", "Users/Inputs/EditInput.cs", "Nexus.Iam.Users", "class EditInput", true)]
    [InlineData("Nexus.Iam.Application.Contracts", "Users/Inputs/EditInput.cs", "Nexus.Iam.Users.Inputs", "class EditInput", false)]
    [InlineData("Nexus.Iam.Application.Contracts", "Users/Inputs/UserDto.cs", "Nexus.Iam.Users", "class UserDto", false)]
    [InlineData("Nexus.Iam.EntityFrameworkCore", "Repositories/Users/EfCoreUserRepository.cs", "Nexus.Iam.EntityFrameworkCore.Users", "class EfCoreUserRepository", true)]
    [InlineData("Nexus.Iam.EntityFrameworkCore", "Data/EfCoreUserRepository.cs", "Nexus.Iam.EntityFrameworkCore", "class EfCoreUserRepository", false)]
    [InlineData("Nexus.Iam.HttpApi", "Controllers/Users/UserController.cs", "Nexus.Iam.HttpApi.Users", "class UserController", true)]
    [InlineData("Nexus.Iam.HttpApi", "Controllers/Users/UserController.cs", "Nexus.Iam.HttpApi.Controllers.Users", "class UserController", false)]
    [InlineData("Nexus.Iam.Domain.Tests", "Users/UserTests.cs", "Nexus.Iam.Domain.Tests.Users", "class UserTests", true)]
    [InlineData("Nexus.EntityFrameworkCore", "Registration/Registration.cs", "Nexus.EntityFrameworkCore.Registration", "class Registration", true)]
    [InlineData("Nexus.Application.Contracts", "Pagination/PageInput.cs", "Nexus.Application.Contracts.Pagination", "class PageInput", true)]
    [InlineData("Nexus.HttpApi", "Publishing/Endpoint.cs", "Nexus.HttpApi.Publishing", "class Endpoint", true)]
    [InlineData("Nexus.Bff", "Endpoints/Callback.cs", "Nexus.Bff", "class Callback", false)]
    public void Namespace_and_declaration_belong_to_the_same_layer_and_responsibility(
        string project, string path, string ns, string type, bool expected)
    {
        var result = SourceRules.Check(project, path, $"namespace {ns}; public {type} {{}}",
            framework: project is "Nexus.EntityFrameworkCore" or "Nexus.Application.Contracts" or "Nexus.HttpApi" or "Nexus.Bff");
        Assert.Equal(expected, result == null);
    }

    [Theory]
    [InlineData("Data/Model.g.cs", "", true)]
    [InlineData("Data/Model.cs", "// <auto-generated/>", true)]
    [InlineData("Data/Model.cs", "// handwritten", false)]
    [InlineData("Data/Model.cs", "", false)]
    [InlineData("Migrations/20261222162400_Initial.cs", "", true)]
    [InlineData("Migrations/IamDbContextModelSnapshot.cs", "", true)]
    [InlineData("Migrations/Model.cs", "", false)]
    [InlineData("Data/Migrations/Model.cs", "", false)]
    public void Only_generated_sources_and_ef_history_are_exempt(string path, string heading, bool expected)
    {
        var result = SourceRules.Check("Nexus.Iam.EntityFrameworkCore", path, heading + "\npublic class Other {}");
        Assert.Equal(expected, result == null);
    }

    [Theory]
    [InlineData("Migrations/20261222162400_Initial.cs", "Initial : Migration", true)]
    [InlineData("Migrations/20261222162400_Initial.cs", "Initial", false)]
    [InlineData("Migrations/20261222162400_Initial.cs", "Other : Migration", false)]
    [InlineData("Migrations/Initial.cs", "Initial : Migration", false)]
    [InlineData("Data/20261222162400_Initial.cs", "Initial : Migration", false)]
    public void Integration_migrations_require_matching_ef_declarations(string path, string declaration, bool expected)
    {
        var source = $$"""
            namespace Nexus.Sample.IntegrationTests.Migrations
            {
                public partial class {{declaration}}
                {
                    protected override void Up(MigrationBuilder migrationBuilder) {}
                    protected override void Down(MigrationBuilder migrationBuilder) {}
                }
            }
            """;
        var result = SourceRules.Check("Nexus.Sample.IntegrationTests", path, source, framework: true);
        Assert.Equal(expected, result == null);
    }

    [Theory]
    [InlineData(typeof(PublicationRuleTests.ReportController), true)]
    [InlineData(typeof(UploadController), true)]
    [InlineData(typeof(MixedController), false)]
    [InlineData(typeof(InheritedController), false)]
    [InlineData(typeof(LocalController), false)]
    public void Protocol_exceptions_are_limited_to_individual_actions_with_remote_contracts(
        Type controller, bool expected)
    {
        Assert.Equal(expected, ControllerRules.HasValidActions(controller));
    }

    private abstract class ExportController : ControllerBase
    {
        protected ExportController()
        {
        }

        public IActionResult Get() => Ok();
    }

    private sealed class InheritedController : ExportController
    {
        public InheritedController(PublicationRuleTests.IReport service)
        {
        }

        public IActionResult Upload(IFormFile file) => Ok();
    }

    private sealed class UploadController : ControllerBase
    {
        public UploadController(PublicationRuleTests.IReport service)
        {
        }

        public IActionResult Upload(IFormFile file) => Ok();
        [NonAction]
        public IActionResult Helper() => Ok();
        public Task<Stream> Download() => Task.FromResult(Stream.Null);
    }

    private sealed class MixedController : ControllerBase
    {
        public MixedController(PublicationRuleTests.IReport service)
        {
        }

        public IActionResult Upload(IFormFile file) => Ok();
        public IActionResult Get() => Ok();
    }

    [RemoteService(false)]
    private interface ILocalService : IApplicationService
    {
    }

    private sealed class LocalController : ControllerBase
    {
        public LocalController(ILocalService service)
        {
        }

        public IActionResult Upload(IFormFile file) => Ok();
    }

    [Theory]
    [InlineData("Nexus.Iam.Domain", "NexusIamDomainModule", true)]
    [InlineData("Nexus.Iam.Domain", "NexusIamApplicationModule", false)]
    [InlineData("Nexus.File.Domain", "NexusFileDomainModule", false)]
    [InlineData("Nexus.File.Application.Contracts", "NexusFileApplicationContractsModule", true)]
    public void Modules_require_declared_dependencies_and_consume_only_external_contracts(
        string reference, string dependency, bool expected)
    {
        var source = $"[DependsOn(typeof({dependency}))] public class NexusIamApplicationModule : AbpModule {{}}";
        var target = $"modules/{reference.Split('.')[1].ToLowerInvariant()}/src/{reference}/{reference}.csproj";
        const string project = "modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj";
        Assert.Equal(expected, ModuleRules.IsValid(project, source, [target], [target]));
    }

    [Theory]
    [InlineData("DependsOn", "DomainAlias", false)]
    [InlineData("Dependency", "NexusIamDomainModule", false)]
    [InlineData("Dependency", "DomainAlias", false)]
    [InlineData("Dependency", "ApplicationAlias", true)]
    public void Module_aliases_cannot_hide_a_transitive_dependency(string attribute, string type, bool expected)
    {
        const string project = "services/src/Nexus.Desk/Nexus.Desk.csproj";
        const string direct = "modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj";
        const string indirect = "modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj";
        var required = type == "ApplicationAlias" ? "" : "[DependsOn(typeof(NexusIamApplicationModule))]";
        var source = $$"""
            using Volo.Abp.Modularity;
            using Nexus.Iam;
            using DomainAlias = global::Nexus.Iam.NexusIamDomainModule;
            using ApplicationAlias = Nexus.Iam.NexusIamApplicationModule;
            using Dependency = Volo.Abp.Modularity.DependsOnAttribute;
            {{required}}
            [{{attribute}}(typeof({{type}}))]
            public class NexusDeskModule : AbpModule {}
            """;
        Assert.Equal(expected, ModuleRules.IsValid(project, source, [direct], [direct, indirect]));
    }

    [Theory]
    [InlineData("Program.cs", "Host", "public static void Main() {}", true)]
    [InlineData("Program.cs", null, "public static void Main() {}", false)]
    [InlineData("Program.cs", "Other", "public static void Main() {}", false)]
    [InlineData("Program.cs", "Host", "public static void Start() {}", false)]
    [InlineData("Program.cs", "Host", "public void Main() {}", false)]
    [InlineData("Program.cs", "Host", "public static void Main() {} } public class Extra {", false)]
    public void Only_the_executable_entry_type_can_use_the_Program_filename(
        string path, string? entryType, string members, bool expected)
    {
        var result = SourceRules.Check("Nexus.Desk", path,
            $"namespace Nexus.Desk; public class Host {{ {members} }}", entryType);
        Assert.Equal(expected, result == null);
    }
}
