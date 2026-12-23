using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Nexus.Sample.IntegrationTests.Architecture;

public sealed class SampleArchitectureTests
{
    public SampleArchitectureTests()
    {
    }

    [Theory]
    [InlineData("class ProductController {}")]
    [InlineData("interface IProductRepository {}")]
    [InlineData("class Store : EfCoreRepository<CatalogDbContext, Product, Guid> {}")]
    [InlineData("services.AddTransient<IProductRepository, ProductRepository>();")]
    [InlineData("app.UseRouting();")]
    [InlineData("builder.ApplyConfiguration(new ProductConfiguration());")]
    [InlineData("query.Skip(offset).Take(size);")]
    public void Detects_manual_wiring_or_paging(string source)
    {
        Assert.True(HasManualInfrastructure(source));
    }

    [Fact]
    public void Standard_path_relies_on_module_registration_and_inherited_crud()
    {
        var root = ProjectDirectory();
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)[0]
                is not ("obj" or "bin" or "Architecture" or "Migrations" or "SpecialQueries"))
            .Where(path => !path.EndsWith("Tests.cs", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(files);
        Assert.All(files, path => Assert.False(HasManualInfrastructure(File.ReadAllText(path)), path));
        var calls = files.SelectMany(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path))
            .GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Select(call => call.Expression).OfType<MemberAccessExpressionSyntax>()
            .Select(access => access.Name.Identifier.ValueText).ToArray();
        foreach (var name in new[] { "AddNexusDbContext", "ApplyNexusConfigurations",
                     "AddMapperlyObjectMapper", "AddNexusCrudControllers" })
            Assert.Single(calls, call => call == name);
    }

    private static string ProjectDirectory([CallerFilePath] string path = "") =>
        Directory.GetParent(path)!.Parent!.FullName;

    private static bool HasManualInfrastructure(string source)
    {
        var nodes = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().ToArray();
        if (nodes.OfType<TypeDeclarationSyntax>().Any(type =>
            type.Identifier.ValueText.EndsWith("Controller", StringComparison.Ordinal) ||
            type.Identifier.ValueText.EndsWith("Repository", StringComparison.Ordinal)))
            return true;
        if (nodes.OfType<BaseTypeSyntax>().Any(type => type.Type.DescendantNodesAndSelf()
                .OfType<SimpleNameSyntax>().Any(name => name.Identifier.ValueText is
                    "ControllerBase" or "Controller" or "AbpController" or "EfCoreRepository" or "IRepository")))
            return true;

        return nodes.OfType<InvocationExpressionSyntax>().Select(call => call.Expression)
            .OfType<MemberAccessExpressionSyntax>().Select(access => access.Name.Identifier.ValueText)
            .Any(name => name.StartsWith("Use", StringComparison.Ordinal) && name != "UseTestServer"
                || name is "MapControllers" or "MapGet" or "MapPost" or "MapPut" or "MapDelete"
                    or "AddRepository" or "AddDefaultRepositories" or "AddTransient" or "AddSingleton"
                    or "AddScoped" or "ApplyConfiguration" or "Skip" or "Take" or "PageBy" or "GetOffset");
    }
}
