using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Auditing;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Registration;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Nexus.TestBase.Fixtures;
using Volo.Abp;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Pagination;

public class PaginationTests
{
    public PaginationTests()
    {
    }

    [Fact]
    public async Task Management_lists_keep_their_response_shapes_and_reject_invalid_pages_with_empty_400Async()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Applications", "IAM.Audit", "IAM.Sessions", "IAM.Clients", "IAM.Roles");
        using var api = (await fixture.LoginAsync()).Api;

        foreach (var path in new[] { "users?page=1&pageSize=20", "sessions" })
        {
            var page = await api.GetFromJsonAsync<JsonElement>("/api/iam/" + path);
            Assert.Equal(["items", "total"], page.EnumerateObject().Select(property => property.Name).Order());
            Assert.True(page.GetProperty("total").GetInt32() > 0);
            Assert.NotEmpty(page.GetProperty("items").EnumerateArray());
        }

        foreach (var path in new[] { "applications", "clients", "audit", "roles", "roles/permissions" })
        {
            var rows = await api.GetFromJsonAsync<JsonElement>("/api/iam/" + path);
            Assert.NotEmpty(rows.EnumerateArray());
        }

        foreach (var path in new[] { "applications?page=40000000", "audit?page=107374182", "roles?page=42949672" })
        {
            var rows = await api.GetFromJsonAsync<JsonElement>("/api/iam/" + path);
            Assert.Empty(rows.EnumerateArray());
        }

        foreach (var path in new[]
        {
            "users?page=0", "users?pageSize=101", "users?page=21474837&pageSize=100",
            "applications?page=40000001", "clients?page=40000001", "roles?page=42949673",
            "roles/permissions?page=0", "sessions?page=107374183", "audit?page=107374183"
        })
        {
            using var response = await api.GetAsync("/api/iam/" + path);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        }
    }

    [Fact]
    public Task Direct_calls_reject_invalid_pagination_with_the_original_error_code() =>
        ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
        {
            var users = services.GetRequiredService<IUserAppService>();
            var registration = services.GetRequiredService<IRegistrationAppService>();
            var roles = services.GetRequiredService<IRoleAppService>();
            var sessions = services.GetRequiredService<ISessionAppService>();
            var audit = services.GetRequiredService<IAuditAppService>();

            await InvalidAsync(() => users.GetListAsync(null, null, 0));
            await InvalidAsync(() => users.GetListAsync(null, int.MaxValue, null));
            await InvalidAsync(() => registration.GetApplicationsAsync(40_000_001));
            await InvalidAsync(() => registration.GetClientsAsync(0));
            await InvalidAsync(() => roles.GetListAsync(42_949_673));
            await InvalidAsync(() => roles.GetPermissionsAsync(-1));
            await InvalidAsync(() => sessions.GetListAsync(107_374_183));
            await InvalidAsync(() => audit.GetListAsync(null, 0));
        });

    private static async Task InvalidAsync(Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<BusinessException>(action);
        Assert.Equal("Nexus.Iam:InvalidRequest", exception.Code);
    }
}
