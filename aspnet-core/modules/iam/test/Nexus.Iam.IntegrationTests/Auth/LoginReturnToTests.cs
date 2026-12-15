using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.IntegrationTests.Support;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auth;

public class LoginReturnToTests
{
    [Fact]
    public async Task Login_InvalidReturnTo_ReturnsBadRequestWithoutSession()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var issuerAuthorize = $"{AuthFlowHelper.DefaultIssuer}{AuthFlowHelper.AuthorizePath}";
        var invalidReturnTos = new (string Label, string? ReturnTo)[]
        {
            ("外部 URL", "http://evil.example.com/api/oauth/authorize?client_id=iam-admin&state=x"),
            ("其他路径", $"{AuthFlowHelper.DefaultIssuer}/api/oauth/token?client_id=iam-admin"),
            ("相对地址", "/api/oauth/authorize?client_id=iam-admin"),
            ("空字符串", string.Empty),
            ("null 值", null),
            ("含 userinfo", "http://user:pass@localhost:5000/api/oauth/authorize?client_id=iam-admin"),
            ("含 fragment", $"{issuerAuthorize}?client_id=iam-admin#frag"),
            ("不同端口", "http://localhost:5001/api/oauth/authorize?client_id=iam-admin"),
            ("不同协议", "https://localhost:5000/api/oauth/authorize?client_id=iam-admin")
        };

        using var client = AuthFlowHelper.CreateNoCookieClient(host);

        foreach (var item in invalidReturnTos)
        {
            var response = await AuthFlowHelper.PostLoginAsync(
                client,
                AuthFlowHelper.DefaultUsername,
                AuthFlowHelper.DefaultPassword,
                item.ReturnTo);
            var body = await response.Content.ReadAsStringAsync();

            Assert.True(
                response.StatusCode == HttpStatusCode.BadRequest,
                $"{item.Label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
            Assert.True(
                AuthFlowHelper.HasNoStoreCacheControl(response),
                $"{item.Label}: 非法 returnTo 响应必须设置 Cache-Control: no-store");

            var cookies = AuthFlowHelper.ParseSetCookies(response);
            Assert.Null(AuthFlowHelper.FindCookie(cookies, AuthFlowHelper.DefaultCookieName));

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            Assert.Equal(IamErrorCodes.ValidationError, root.GetProperty("code").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));

            var hasFieldError = root.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Object
                && errors.EnumerateObject().Any(property =>
                    string.Equals(property.Name, "returnTo", StringComparison.OrdinalIgnoreCase));
            Assert.True(
                hasFieldError,
                $"{item.Label}: 400 响应必须包含 returnTo 字段错误，响应体: {body}");
        }

        var sessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        Assert.Empty(sessions);
    }
}
