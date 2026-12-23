using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.HttpApi.Tests.Publication;

public sealed class PublicationTests
{
    public PublicationTests()
    {
    }

    [Fact]
    public async Task Only_declared_crud_and_read_actions_are_routable_and_described_onceAsync()
    {
        await using var environment = new TestEnvironment();
        var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
            web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("api/app/") == true)
            .Select(endpoint => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single()
                + " " + endpoint.RoutePattern.RawText).Order();
        Assert.Equal(["DELETE api/app/note/{id}", "GET api/app/note", "GET api/app/note/{id}", "GET api/app/topic",
            "GET api/app/topic/{id}", "POST api/app/note", "PUT api/app/note/{id}"], routes);
        var definition = await client.GetStringAsync("/api/abp/api-definition?includeTypes=true");
        Assert.Contains("ITopicAppService", definition);
        Assert.DoesNotContain("DraftAppService", definition);
        Assert.DoesNotContain("OrphanAppService", definition);
        using var description = JsonDocument.Parse(definition);
        var actions = description.RootElement.GetProperty("modules").EnumerateObject()
            .SelectMany(module => module.Value.GetProperty("controllers").EnumerateObject())
            .SelectMany(controller => controller.Value.GetProperty("actions").EnumerateObject())
            .Select(action => action.Value)
            .Where(action => action.GetProperty("url").GetString()!.StartsWith("api/app/"))
            .ToArray();
        foreach (var (verb, type) in new[] { ("POST", "CreateNoteInput"), ("PUT", "UpdateNoteInput") })
        {
            var action = Assert.Single(actions, item => item.GetProperty("httpMethod").GetString() == verb);
            Assert.Contains(type, action.GetProperty("parameters").GetRawText());
        }
        var descriptions = actions
            .Select(action => action.GetProperty("httpMethod").GetString() + " " + action.GetProperty("url").GetString())
            .Order();
        Assert.Equal(routes, descriptions);
        var result = await client.GetFromJsonAsync<JsonElement>("/api/app/topic?page=3&pageSize=7");
        Assert.Equal(15, result.GetProperty("items")[0].GetProperty("id").GetInt32());
        Assert.Equal(19, (await client.GetFromJsonAsync<JsonElement>("/api/app/topic/19")).GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Crud_binds_the_key_and_body_and_returns_an_empty_delete_responseAsync()
    {
        await using var environment = new TestEnvironment();
        var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
            web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        using var created = await client.PostAsJsonAsync("/api/app/note", new { quantity = 7 });
        created.EnsureSuccessStatusCode();
        Assert.Equal(7, (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        using var updated = await client.PutAsJsonAsync("/api/app/note/10", new { adjustment = 3 });
        updated.EnsureSuccessStatusCode();
        Assert.Equal(13, (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        using var invalid = await client.PostAsJsonAsync("/api/app/note", new { quantity = 101 });
        Assert.Equal(400, (int)invalid.StatusCode);
        using var denied = await client.DeleteAsync("/api/app/note/6");
        Assert.Equal(401, (int)denied.StatusCode);
        using var deleted = await client.DeleteAsync("/api/app/note/10");
        Assert.Equal(204, (int)deleted.StatusCode);
        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("/api/app/note/1", 404)]
    [InlineData("/api/app/note/2", 409)]
    [InlineData("/api/app/note/3", 409)]
    [InlineData("/api/app/note/4", 500)]
    [InlineData("/api/app/note/5", 503)]
    [InlineData("/api/app/note/6", 401)]
    [InlineData("/api/app/note/6", 403)]
    [InlineData("/api/app/note/7", 400)]
    [InlineData("/api/app/note/8", 503)]
    [InlineData("/dependency", 503)]
    [InlineData("/cancel", 500)]
    [InlineData("/api/app/topic?page=0", 400)]
    [InlineData("/api/app/topic/invalid", 400)]
    public async Task Errors_preserve_the_protocol_without_disclosing_exception_detailsAsync(string path, int status)
    {
        await using var environment = new TestEnvironment();
        var app = await NexusApplication.CreateAsync<NexusHttpApiTestsModule>([], environment.Settings,
            web => web.UseTestServer());
        app.MapGet("/dependency", IResult () => throw new HttpRequestException("private-host"));
        app.MapGet("/cancel", IResult () => throw new OperationCanceledException("private-cancel"));
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        if (status == 403) client.DefaultRequestHeaders.Add("Authorization", "Test reader");
        using var response = await client.GetAsync(path);
        Assert.Equal(status, (int)response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-", body);
        using var document = JsonDocument.Parse(body);
        var error = document.RootElement.GetProperty("error");
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        if (path == "/api/app/note/2")
            Assert.Equal("Nexus.Catalog:Duplicate", error.GetProperty("code").GetString());
    }
}
