using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Bootstrap;

public class ConcurrencyProtocolTests
{
    public ConcurrencyProtocolTests()
    {
    }

    [Fact]
    public async Task The_same_stale_user_update_returns_admin_conflict_and_profile_precondition_failedAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Audit");
        using var api = (await fixture.LoginAsync()).Api;
        using var profile = fixture.Auth();
        await SignInAsync(profile, fixture.Password);
        var page = await api.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader");
        var id = Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        // A skipped update affects zero rows, just like a lost optimistic write.
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var db = await services.Contexts.GetDbContextAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION skip_stale_write() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RETURN NULL; END; $$;
                CREATE TRIGGER stale_write BEFORE UPDATE ON "AbpUsers"
                FOR EACH ROW WHEN (NEW."Name" = 'stale' OR OLD."IsActive" <> NEW."IsActive"
                    OR OLD."IsDeleted" <> NEW."IsDeleted") EXECUTE FUNCTION skip_stale_write();
                """);
        });

        using var invalid = await profile.PostAsJsonAsync("/auth/profile", new { name = " " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var admin = await api.PutAsJsonAsync($"/api/iam/users/{id}",
            new { userName = "reader", name = "stale", email = "reader@example.org" });
        using var personal = await profile.PostAsJsonAsync("/auth/profile",
            new { name = "stale", email = "reader@example.org" });
        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.PreconditionFailed),
            (admin.StatusCode, personal.StatusCode));
        var error = await admin.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Nexus.Iam:ConcurrencyConflict", error.GetProperty("code").GetString());
        Assert.Empty(await personal.Content.ReadAsStringAsync());

        using var disable = await api.PutAsJsonAsync($"/api/iam/users/{id}/active", new { isActive = false });
        using var delete = await api.DeleteAsync($"/api/iam/users/{id}");
        foreach (var response in new[] { disable, delete })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var conflict = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Nexus.Iam:ConcurrencyConflict", conflict.GetProperty("code").GetString());
        }
        var audit = await api.GetStringAsync("/api/iam/audit");
        Assert.DoesNotContain("UserDisabled", audit);
        Assert.DoesNotContain("UserDeleted", audit);
    }

    private static async Task SignInAsync(HttpClient client, string password)
    {
        using var context = await client.GetAsync("/auth/context");
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        var csrf = context.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", csrf);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());
        using var login = await client.PostAsJsonAsync("/auth/login", new { userName = "reader", password });
        login.EnsureSuccessStatusCode();
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", $"{cookie}; {csrf}");
        var profile = await client.GetFromJsonAsync<JsonElement>("/auth/profile");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", profile.GetProperty("csrfToken").GetString());
    }
}
