using Xunit;

namespace Nexus.Architecture.Tests.Rules;

public sealed class DependencyRuleTests
{
    public DependencyRuleTests()
    {
    }

    [Fact]
    public void A_transitive_cycle_cannot_hide_behind_a_pure_library()
    {
        const string source = "framework/src/Nexus.Observability/Nexus.Observability.csproj";
        const string target = "framework/src/Nexus.AspNetCore/Nexus.AspNetCore.csproj";
        Assert.False(ModuleRules.IsValid(source, null, [target], [target, source]));
        Assert.False(DependencyRules.CanReference(source, "modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj"));
        Assert.False(DependencyRules.CanReference("modules/acme/src/Nexus.Acme.HttpApi/Nexus.Acme.HttpApi.csproj", source));
    }

    [Theory]
    [InlineData("framework/src/Nexus.Core/Nexus.Core.csproj", true)]
    [InlineData("framework/test/Nexus.Core.Tests/Nexus.Core.Tests.csproj", true)]
    [InlineData("modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj", false)]
    [InlineData("services/src/Nexus.Desk/Nexus.Desk.csproj", false)]
    public void Only_technical_libraries_and_plain_tests_can_omit_modules(string path, bool valid)
    {
        Assert.Equal(valid, ModuleRules.IsValid(path, null, [], []));
    }

    [Theory]
    [InlineData("modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj", "modules/file/src/Nexus.File.Domain/Nexus.File.Domain.csproj", true)]
    [InlineData("modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj", "modules/file/src/Nexus.File.Application/Nexus.File.Application.csproj", false)]
    [InlineData("modules/file/src/Nexus.File.Application/Nexus.File.Application.csproj", "modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj", false)]
    [InlineData("modules/iam/src/Nexus.Iam.Application/Nexus.Iam.Application.csproj", "modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj", false)]
    [InlineData("modules/iam/src/Nexus.Iam.Storage/Nexus.Iam.Storage.csproj", "modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj", false)]
    [InlineData("framework/src/Nexus.HttpApi/Nexus.HttpApi.csproj", "modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj", false)]
    [InlineData("framework/src/Nexus.Domain/Nexus.Domain.csproj", "framework/src/Nexus.Domain.Shared/Nexus.Domain.Shared.csproj", true)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "framework/src/Nexus.Application/Nexus.Application.csproj", true)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "framework/src/Nexus.EntityFrameworkCore/Nexus.EntityFrameworkCore.csproj", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Domain/Nexus.Acme.Domain.csproj", "modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "modules/iam/src/Nexus.Iam.Domain/Nexus.Iam.Domain.csproj", false)]
    [InlineData("services/src/Nexus.Desk/Nexus.Desk.csproj", "framework/test/Nexus.TestBase/Nexus.TestBase.csproj", false)]
    public void Declaring_a_module_does_not_authorize_an_invalid_reference(string path, string reference, bool valid)
    {
        var source = $"[DependsOn(typeof({ModuleRules.ModuleName(reference)}))] public class {ModuleRules.ModuleName(path)} : AbpModule {{}}";
        Assert.Equal(valid, ModuleRules.IsValid(path, source, [reference], [reference]));
    }

    [Theory]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "Microsoft.EntityFrameworkCore", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "Npgsql", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "OpenTelemetry.Api", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "Nexus.Observability", false)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "SigNoz.SDK", false)]
    [InlineData("modules/acme/src/Nexus.Acme.HttpApi/Nexus.Acme.HttpApi.csproj", "Serilog.Sinks.Grafana.Loki", false)]
    [InlineData("framework/src/Nexus.Observability/Nexus.Observability.csproj", "Grafana.OpenTelemetry", false)]
    [InlineData("framework/src/Nexus.Observability/Nexus.Observability.csproj", "OpenTelemetry.Api", true)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "Nexus.Configuration.Nacos", false)]
    [InlineData("services/src/Nexus.Desk/Nexus.Desk.csproj", "Nexus.Configuration.Nacos", true)]
    [InlineData("modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj", "Volo.Abp.Ddd.Application", true)]
    [InlineData("modules/acme/src/Nexus.Acme.EntityFrameworkCore/Nexus.Acme.EntityFrameworkCore.csproj", "Npgsql", true)]
    [InlineData("framework/src/Nexus.Core/Nexus.Core.csproj", "Volo.Abp.Core", false)]
    [InlineData("framework/src/Nexus.Core/Nexus.Core.csproj", "Microsoft.AspNetCore.App", false)]
    [InlineData("framework/src/Nexus.Core/Nexus.Core.csproj", "System.Runtime", true)]
    [InlineData("modules/file/src/Nexus.File.Application/Nexus.File.Application.csproj", "AWSSDK.S3", false)]
    [InlineData("modules/file/src/Nexus.File.Domain/Nexus.File.Domain.csproj", "AWSSDK.Core", false)]
    [InlineData("services/src/Nexus.File.Worker/Nexus.File.Worker.csproj", "AWSSDK.S3", false)]
    [InlineData("modules/file/src/Nexus.File.Storage/Nexus.File.Storage.csproj", "AWSSDK.S3", true)]
    public void Packages_and_compiled_references_respect_the_same_boundaries(string path, string dependency, bool valid)
    {
        Assert.Equal(valid, DependencyRules.CanUse(path, dependency));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("[DependsOn(typeof(NexusAcmeDomainModule))]", true)]
    [InlineData("[DependsOn(typeof(NexusCoreModule))]", false)]
    public void Only_the_loadable_direct_module_is_required(string declaration, bool valid)
    {
        const string path = "modules/acme/src/Nexus.Acme.Application/Nexus.Acme.Application.csproj";
        const string domain = "modules/acme/src/Nexus.Acme.Domain/Nexus.Acme.Domain.csproj";
        const string core = "framework/src/Nexus.Core/Nexus.Core.csproj";
        var source = $"{declaration} public class NexusAcmeApplicationModule : AbpModule {{}}";
        Assert.Equal(valid, ModuleRules.IsValid(path, source, [core, domain], [core, domain], new HashSet<string> { domain }));
    }
}
