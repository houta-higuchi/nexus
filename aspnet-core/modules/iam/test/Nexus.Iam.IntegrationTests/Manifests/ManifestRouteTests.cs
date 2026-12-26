using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Manifests;
using Volo.Abp;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Manifests;

public sealed class ManifestRouteTests
{
    public ManifestRouteTests()
    {
    }

    [Theory]
    [InlineData("GET", "/files/operations", true)]
    [InlineData("GET", "/files/{number:int}", true)]
    [InlineData("POST", "/files/{other:guid}", true)]
    [InlineData("GET", "/files/{other:guid}", false)]
    [InlineData("GET", "/FILES/{anything}", false)]
    [InlineData("GET", "/files/00000000-0000-0000-0000-000000000001", false)]
    public void Candidate_routes_account_for_parameter_types_methods_and_discriminators(string method, string path, bool valid)
    {
        var source = System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "product-manifest.json"));
        var candidate = JsonNode.Parse(source)!;
        var routes = JsonNode.Parse("""
            [{"method":"GET","path":"/files/{id}","parameterTypes":{"id":"uuid"}},
             {"method":"POST","path":"/batch","selector":{"source":"json","name":"action","value":"move","maxBytes":128}},
             {"method":"POST","path":"/batch","selector":{"source":"json","name":"action","value":"copy","maxBytes":128}},
             {"method":"POST","path":"/run/{op}","selector":{"source":"path","name":"op","value":"start"}},
             {"method":"POST","path":"/run/{task}","selector":{"source":"path","name":"task","value":"stop"}}]
            """)!.AsArray();
        candidate["apis"]![0]!["routes"] = routes;
        routes.Add(JsonSerializer.SerializeToNode(new { method, path }));
        void Analyze() => PermissionManifest.ValidateRoutes([JsonSerializer.SerializeToElement(candidate)]);
        if (!valid)
        {
            Assert.Equal("Nexus.Iam:ManifestRoute", Assert.Throws<BusinessException>(Analyze).Code);
            return;
        }
        Analyze();
        routes[2]!["selector"]!["value"] = "move";
        Assert.Equal("Nexus.Iam:ManifestRoute", Assert.Throws<BusinessException>(Analyze).Code);
    }
}
