using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.Entities;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Users;

public class UsersApiTests
{
    private const string UsersPath = "/api/users";

    private static readonly string[] UserDtoPropertyNames =
    {
        "id",
        "username",
        "displayName",
        "enabled",
        "createdAt",
        "updatedAt"
    };

    private static readonly string[] RolePropertyNames =
    {
        "role",
        "roles",
        "isAdmin",
        "is_admin",
        "admin",
        "permissions"
    };

    [Fact]
    public async Task Users_ListGet_PaginationKeywordSortAndNoPassword()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        var baseTime = admin.CreatedAt;
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var id4 = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var id5 = Guid.Parse("00000000-0000-0000-0000-000000000005");

        var seededUsers = new[]
        {
            CreateSeedUser(id1, "alpha-one", "显示名一", baseTime.AddMinutes(-50)),
            CreateSeedUser(id2, "Alpha-Two", "显示名二", baseTime.AddMinutes(-40)),
            CreateSeedUser(id3, "beta-alpha", "显示名三", baseTime.AddMinutes(-30)),
            CreateSeedUser(id4, "tie-user-a", "Alpha 不在用户名", baseTime.AddMinutes(-20)),
            CreateSeedUser(id5, "tie-user-b", "显示名五", baseTime.AddMinutes(-20))
        };
        await host.ExecuteAsync(async db =>
        {
            db.Users.AddRange(seededUsers);
            await db.SaveChangesAsync();
        });

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);
        var forbiddenSecrets = new[]
        {
            admin.PasswordHash,
            seededUsers[0].PasswordHash,
            adminAccessToken
        };

        // 默认分页：page=1、pageSize=20，稳定排序 createdAt desc、id asc。
        using (var response = await SendJsonAsync(client, HttpMethod.Get, UsersPath, adminAccessToken))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(
                response.StatusCode == HttpStatusCode.OK,
                $"默认用户列表预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            AssertNoSecretsInBody(body, "默认用户列表", forbiddenSecrets);
            Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("pbkdf2", body, StringComparison.OrdinalIgnoreCase);

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            AssertSuccessEnvelope(root, "默认用户列表", body);
            var data = RequireDataObject(root, "默认用户列表", body);
            Assert.Equal(6, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());

            var items = RequireItemsArray(data, "默认用户列表", body);
            Assert.Equal(6, items.GetArrayLength());
            var usernames = ReadUsernames(items, "默认用户列表");
            Assert.Equal(
                new[] { "admin", "tie-user-a", "tie-user-b", "beta-alpha", "Alpha-Two", "alpha-one" },
                usernames);
        }

        // 自定义分页。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?page=2&pageSize=2",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "自定义分页", forbiddenSecrets);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "自定义分页", body);
            Assert.Equal(6, data.GetProperty("total").GetInt32());
            Assert.Equal(2, data.GetProperty("page").GetInt32());
            Assert.Equal(2, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "自定义分页", body);
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(
                new[] { "tie-user-b", "beta-alpha" },
                ReadUsernames(items, "自定义分页"));
        }

        // pageSize 边界：1。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?page=1&pageSize=1",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "pageSize=1", forbiddenSecrets);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "pageSize=1", body);
            Assert.Equal(6, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(1, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "pageSize=1", body);
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(new[] { "admin" }, ReadUsernames(items, "pageSize=1"));
        }

        // pageSize 边界：100。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?page=1&pageSize=100",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "pageSize=100", forbiddenSecrets);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "pageSize=100", body);
            Assert.Equal(6, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(100, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "pageSize=100", body);
            Assert.Equal(6, items.GetArrayLength());
        }

        // pageSize 超上限 100 属于非法分页参数。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?page=1&pageSize=101",
                   adminAccessToken))
        {
            await AssertValidationErrorAsync(
                response,
                "pageSize=101",
                new[] { "pageSize" },
                adminAccessToken);
        }

        // keyword：按用户名包含匹配，大小写不敏感，且不匹配 displayName。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?keyword=ALPHA",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "keyword=ALPHA", forbiddenSecrets);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "keyword=ALPHA", body);
            Assert.Equal(3, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "keyword=ALPHA", body);
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal(
                new[] { "beta-alpha", "Alpha-Two", "alpha-one" },
                ReadUsernames(items, "keyword=ALPHA"));
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "?keyword=no-such-user-xyz",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "keyword 无匹配", forbiddenSecrets);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "keyword 无匹配", body);
            Assert.Equal(0, data.GetProperty("total").GetInt32());
            Assert.Equal(0, RequireItemsArray(data, "keyword 无匹配", body).GetArrayLength());
        }

        // GET /api/users/{id} 存在场景。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + id4,
                   adminAccessToken))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(
                response.StatusCode == HttpStatusCode.OK,
                $"用户详情预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
            AssertNoSecretsInBody(body, "用户详情", forbiddenSecrets);
            Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            AssertSuccessEnvelope(root, "用户详情", body);
            var data = RequireDataObject(root, "用户详情", body);
            AssertUserDto(data, "用户详情");
            Assert.Equal(id4.ToString(), data.GetProperty("id").GetString());
            Assert.Equal("tie-user-a", data.GetProperty("username").GetString());
            Assert.Equal("Alpha 不在用户名", data.GetProperty("displayName").GetString());
            Assert.True(data.GetProperty("enabled").GetBoolean());
        }

        // GET /api/users/{id} 不存在场景。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + Guid.NewGuid(),
                   adminAccessToken))
        {
            await AssertNotFoundAsync(response, "不存在的用户详情", adminAccessToken);
        }
    }

    [Fact]
    public async Task Users_CreateUpdateResetPasswordDelete_AndNewUserCanLogin()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        const string username = "newbie-user";
        const string initialDisplayName = "新用户";
        const string initialPassword = "NewUser123";
        const string updatedDisplayName = "更新后的新用户";
        const string resetPassword = "ResetPass456";
        var hasher = new PasswordHasher();
        var userId = Guid.Empty;

        // 1. 创建用户。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   adminAccessToken,
                   new
                   {
                       username,
                       displayName = initialDisplayName,
                       password = initialPassword,
                       enabled = true
                   }))
        {
            var created = await AssertUserResponseAsync(
                response,
                "创建用户",
                username,
                initialDisplayName,
                true,
                initialPassword,
                adminAccessToken);
            userId = created.Id;
            Assert.NotEqual(Guid.Empty, userId);
        }

        var createdUser = await RequireUserAsync(host, userId);
        Assert.Equal(username, createdUser.Username);
        Assert.Equal(initialDisplayName, createdUser.DisplayName);
        Assert.True(createdUser.Enabled);
        Assert.NotEqual(initialPassword, createdUser.PasswordHash);
        Assert.DoesNotContain(initialPassword, createdUser.PasswordHash, StringComparison.Ordinal);
        Assert.True(
            createdUser.PasswordHash.StartsWith("pbkdf2-sha256$", StringComparison.Ordinal),
            "创建用户后数据库密码必须为 PBKDF2 哈希格式");
        Assert.True(
            hasher.Verify(initialPassword, createdUser.PasswordHash),
            "创建用户后数据库密码哈希必须可校验原始密码");
        Assert.False(hasher.Verify("WrongPassword123", createdUser.PasswordHash));

        // 2. 编辑 displayName/enabled，GET 验证。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   UsersPath + "/" + userId,
                   adminAccessToken,
                   new { displayName = updatedDisplayName, enabled = false }))
        {
            var updated = await AssertUserResponseAsync(
                response,
                "更新显示名并禁用",
                username,
                updatedDisplayName,
                false,
                initialPassword,
                resetPassword,
                adminAccessToken);
            Assert.Equal(userId, updated.Id);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            var fetched = await AssertUserResponseAsync(
                response,
                "更新后查看用户",
                username,
                updatedDisplayName,
                false,
                initialPassword,
                resetPassword,
                adminAccessToken);
            Assert.Equal(userId, fetched.Id);
        }

        var disabledUser = await RequireUserAsync(host, userId);
        Assert.False(disabledUser.Enabled);
        Assert.Equal(username, disabledUser.Username);
        Assert.Equal(updatedDisplayName, disabledUser.DisplayName);

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   UsersPath + "/" + userId,
                   adminAccessToken,
                   new { displayName = updatedDisplayName, enabled = true }))
        {
            var reenabled = await AssertUserResponseAsync(
                response,
                "重新启用用户",
                username,
                updatedDisplayName,
                true,
                initialPassword,
                resetPassword,
                adminAccessToken);
            Assert.Equal(userId, reenabled.Id);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            await AssertUserResponseAsync(
                response,
                "重新启用后查看用户",
                username,
                updatedDisplayName,
                true,
                initialPassword,
                resetPassword,
                adminAccessToken);
        }

        // 3. 重置密码：旧密码登录失败，新密码登录成功。
        var beforeReset = await RequireUserAsync(host, userId);
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath + "/" + userId + "/password",
                   adminAccessToken,
                   new { newPassword = resetPassword }))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "重置密码",
                initialPassword,
                resetPassword,
                beforeReset.PasswordHash,
                adminAccessToken);
        }

        var afterReset = await RequireUserAsync(host, userId);
        Assert.True(
            afterReset.TokenVersion > beforeReset.TokenVersion,
            "重置密码必须递增用户 TokenVersion");
        Assert.NotEqual(beforeReset.PasswordHash, afterReset.PasswordHash);
        Assert.NotEqual(resetPassword, afterReset.PasswordHash);
        Assert.DoesNotContain(resetPassword, afterReset.PasswordHash, StringComparison.Ordinal);
        Assert.True(
            afterReset.PasswordHash.StartsWith("pbkdf2-sha256$", StringComparison.Ordinal),
            "重置密码后数据库密码必须为 PBKDF2 哈希格式");
        Assert.True(hasher.Verify(resetPassword, afterReset.PasswordHash));
        Assert.False(hasher.Verify(initialPassword, afterReset.PasswordHash));

        var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
        using (var oldPasswordLogin = await AuthFlowHelper.PostLoginAsync(
                   client,
                   username,
                   initialPassword,
                   returnTo))
        {
            await AssertLoginUnauthorizedAsync(
                oldPasswordLogin,
                "重置后旧密码登录",
                initialPassword);
        }

        var sessionToken = await LoginAndAssertSuccessAsync(
            client,
            username,
            resetPassword,
            "重置后新密码登录",
            resetPassword,
            admin.PasswordHash);

        // 4. 删除用户：会话、授权码、撤销记录级联清理，旧令牌失效。
        var flowForDelete = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var tokenA = flowForDelete.Tokens.AccessToken;
        var unusedCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);

        using (var logoutResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + tokenA))
        {
            await AssertEmptySuccessResponseAsync(
                logoutResponse,
                "删除前登出以产生撤销记录",
                tokenA,
                adminAccessToken);
        }

        var flowForDeleteCheck = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var tokenForDeleteCheck = flowForDeleteCheck.Tokens.AccessToken;

        var sessionsBeforeDelete = await host.QueryAsync(db => db.Sessions
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.Contains(
            sessionsBeforeDelete,
            item => AuthFlowHelper.IsSha256HashOf(sessionToken, item.TokenHash)
                && item.IsActive(DateTime.UtcNow));

        var codesBeforeDelete = await host.QueryAsync(db => db.AuthorizationCodes
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.Contains(
            codesBeforeDelete,
            item => AuthFlowHelper.IsSha256HashOf(unusedCode.Code, item.CodeHash)
                && item.IsUsable(DateTime.UtcNow));

        var revokedBeforeDelete = await host.QueryAsync(db => db.RevokedTokens
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.NotEmpty(revokedBeforeDelete);

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "删除用户",
                tokenA,
                tokenForDeleteCheck,
                resetPassword,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            await AssertNotFoundAsync(response, "删除后查看用户", tokenForDeleteCheck, adminAccessToken);
        }

        var remainingUser = await host.QueryAsync(db => db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId));
        Assert.Null(remainingUser);
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.Sessions.AsNoTracking().CountAsync(item => item.UserId == userId)));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.AuthorizationCodes.AsNoTracking().CountAsync(item => item.UserId == userId)));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.RevokedTokens.AsNoTracking().CountAsync(item => item.UserId == userId)));

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath,
                   tokenForDeleteCheck))
        {
            await AssertUnauthorizedEnvelopeAsync(
                response,
                "删除后旧令牌访问用户列表",
                tokenForDeleteCheck);
        }

        using (var deletedLogin = await AuthFlowHelper.PostLoginAsync(
                   client,
                   username,
                   resetPassword,
                   AuthFlowHelper.CreateAuthorizeReturnTo()))
        {
            await AssertLoginUnauthorizedAsync(deletedLogin, "删除后登录", resetPassword);
        }
    }

    [Fact]
    public async Task Users_InvalidInputOrDuplicate_ReturnsFieldErrorsOrConflict_WithoutPartialWrites()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        Assert.Equal(AuthFlowHelper.DefaultUsername, admin.Username);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        var initialUsers = await host.QueryAsync(db => db.Users.AsNoTracking().ToListAsync());
        Assert.Single(initialUsers);
        var baselineCount = initialUsers.Count;

        var longUsername = new string('a', 33);
        var longDisplayName = new string('d', 65);
        var longPassword = new string('a', 128) + "1";

        var invalidCreates = new (string Label, Dictionary<string, object?> Payload, string[] ExpectedFields, string? Secret)[]
        {
            ("用户名过短", CreateUserPayload(username: "ab", displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("用户名过长", CreateUserPayload(username: longUsername, displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("用户名以连字符开头", CreateUserPayload(username: "-abc", displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("用户名包含空格", CreateUserPayload(username: "bad user", displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("用户名包含非法字符", CreateUserPayload(username: "user@name", displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("用户名为空", CreateUserPayload(username: string.Empty, displayName: "合法显示名", password: "ValidPass123"), new[] { "username" }, null),
            ("显示名为空", CreateUserPayload(username: "valid-user-1", displayName: string.Empty, password: "ValidPass123"), new[] { "displayName" }, null),
            ("显示名全空白", CreateUserPayload(username: "valid-user-2", displayName: "   ", password: "ValidPass123"), new[] { "displayName" }, null),
            ("显示名过长", CreateUserPayload(username: "valid-user-3", displayName: longDisplayName, password: "ValidPass123"), new[] { "displayName" }, null),
            ("密码过短", CreateUserPayload(username: "valid-user-4", displayName: "合法显示名", password: "Abc123"), new[] { "password" }, "Abc123"),
            ("密码无字母", CreateUserPayload(username: "valid-user-5", displayName: "合法显示名", password: "12345678"), new[] { "password" }, "12345678"),
            ("密码无数字", CreateUserPayload(username: "valid-user-6", displayName: "合法显示名", password: "abcdefgh"), new[] { "password" }, "abcdefgh"),
            ("密码过长", CreateUserPayload(username: "valid-user-7", displayName: "合法显示名", password: longPassword), new[] { "password" }, longPassword),
            ("缺少显示名与密码", CreateUserPayload(username: "missing-fields"), new[] { "displayName", "password" }, null),
            ("缺少用户名与密码", CreateUserPayload(displayName: "缺用户名"), new[] { "username", "password" }, null)
        };

        foreach (var invalid in invalidCreates)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Post,
                UsersPath,
                adminAccessToken,
                invalid.Payload);
            await AssertValidationErrorAsync(
                response,
                invalid.Label,
                invalid.ExpectedFields,
                invalid.Secret,
                adminAccessToken);
        }

        // 失败创建不产生部分写入。
        var usersAfterInvalidCreates = await host.QueryAsync(db => db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(baselineCount, usersAfterInvalidCreates.Count);
        Assert.Equal(
            initialUsers.Select(user => user.Id).OrderBy(id => id).ToArray(),
            usersAfterInvalidCreates.Select(user => user.Id).OrderBy(id => id).ToArray());

        // 非法分页/关键字参数。
        var invalidQueries = new (string Label, string Query, string[] ExpectedFields)[]
        {
            ("pageSize=0", "?pageSize=0", new[] { "pageSize" }),
            ("pageSize=101", "?pageSize=101", new[] { "pageSize" }),
            ("page=0", "?page=0", new[] { "page" }),
            ("keyword 过长", "?keyword=" + new string('k', 65), new[] { "keyword" })
        };
        foreach (var invalidQuery in invalidQueries)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Get,
                UsersPath + invalidQuery.Query,
                adminAccessToken);
            await AssertValidationErrorAsync(
                response,
                invalidQuery.Label,
                invalidQuery.ExpectedFields,
                adminAccessToken);
        }

        // 创建有效基准用户，用于重复用户名与非法更新/重置断言。
        const string dupUsername = "dup-user";
        const string dupDisplayName = "重复测试用户";
        const string dupPassword = "DupUser123";
        var dupId = Guid.Empty;
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   adminAccessToken,
                   new
                   {
                       username = dupUsername,
                       displayName = dupDisplayName,
                       password = dupPassword,
                       enabled = true
                   }))
        {
            var created = await AssertUserResponseAsync(
                response,
                "创建重复测试基准用户",
                dupUsername,
                dupDisplayName,
                true,
                dupPassword,
                adminAccessToken);
            dupId = created.Id;
        }

        var baselineUser = await RequireUserAsync(host, dupId);
        var countBeforeDuplicate = await host.QueryAsync(db => db.Users.AsNoTracking().CountAsync());
        Assert.Equal(baselineCount + 1, countBeforeDuplicate);

        // 重复用户名 -> 409，无新增用户。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   adminAccessToken,
                   new
                   {
                       username = dupUsername,
                       displayName = "另一个显示名",
                       password = "OtherPass123",
                       enabled = true
                   }))
        {
            await AssertConflictAsync(response, "重复用户名", "OtherPass123", dupPassword);
        }

        var countAfterDuplicate = await host.QueryAsync(db => db.Users.AsNoTracking().CountAsync());
        Assert.Equal(countBeforeDuplicate, countAfterDuplicate);

        // 非法更新 displayName -> 400，数据不变。
        var invalidUpdates = new (string Label, Dictionary<string, object?> Payload, string[] ExpectedFields)[]
        {
            ("更新显示名为空", CreateUpdatePayload(string.Empty, true), new[] { "displayName" }),
            ("更新显示名全空白", CreateUpdatePayload("   ", true), new[] { "displayName" }),
            ("更新显示名过长", CreateUpdatePayload(new string('x', 65), true), new[] { "displayName" })
        };
        foreach (var invalidUpdate in invalidUpdates)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Put,
                UsersPath + "/" + dupId,
                adminAccessToken,
                invalidUpdate.Payload);
            await AssertValidationErrorAsync(
                response,
                invalidUpdate.Label,
                invalidUpdate.ExpectedFields,
                adminAccessToken);
        }

        // 弱新密码重置 -> 400，密码与 TokenVersion 不变。
        var invalidResets = new (string Label, Dictionary<string, object?> Payload, string[] ExpectedFields, string? Secret)[]
        {
            ("重置密码过短", CreateResetPayload("Abc123"), new[] { "newPassword" }, "Abc123"),
            ("重置密码无字母", CreateResetPayload("12345678"), new[] { "newPassword" }, "12345678"),
            ("重置密码无数字", CreateResetPayload("abcdefgh"), new[] { "newPassword" }, "abcdefgh"),
            ("重置密码过长", CreateResetPayload(longPassword), new[] { "newPassword" }, longPassword),
            ("重置密码缺失", CreateResetPayload(null), new[] { "newPassword" }, null)
        };
        foreach (var invalidReset in invalidResets)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Post,
                UsersPath + "/" + dupId + "/password",
                adminAccessToken,
                invalidReset.Payload);
            await AssertValidationErrorAsync(
                response,
                invalidReset.Label,
                invalidReset.ExpectedFields,
                invalidReset.Secret,
                adminAccessToken);
        }

        var unchangedUser = await RequireUserAsync(host, dupId);
        Assert.Equal(baselineUser.Username, unchangedUser.Username);
        Assert.Equal(baselineUser.DisplayName, unchangedUser.DisplayName);
        Assert.Equal(baselineUser.Enabled, unchangedUser.Enabled);
        Assert.Equal(baselineUser.PasswordHash, unchangedUser.PasswordHash);
        Assert.Equal(baselineUser.TokenVersion, unchangedUser.TokenVersion);
        Assert.Equal(baselineUser.UpdatedAt, unchangedUser.UpdatedAt);
        Assert.Equal(
            countBeforeDuplicate,
            await host.QueryAsync(db => db.Users.AsNoTracking().CountAsync()));
    }

    [Fact]
    public async Task Users_DisableResetDelete_InvalidatesTokensSessionsAndCodes_ReenableDoesNotRevive()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        const string username = "lifecycle-user";
        const string displayName = "生命周期用户";
        const string initialPassword = "Lifecycle123";
        const string resetPassword = "Lifecycle456";
        var hasher = new PasswordHasher();
        var userId = Guid.Empty;

        // 创建目标用户。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   adminAccessToken,
                   new
                   {
                       username,
                       displayName,
                       password = initialPassword,
                       enabled = true
                   }))
        {
            var created = await AssertUserResponseAsync(
                response,
                "创建生命周期测试用户",
                username,
                displayName,
                true,
                initialPassword,
                adminAccessToken);
            userId = created.Id;
        }

        var initialUser = await RequireUserAsync(host, userId);
        var initialVersion = initialUser.TokenVersion;

        var initialSession = await LoginAndAssertSuccessAsync(
            client,
            username,
            initialPassword,
            "初始登录",
            initialPassword,
            adminAccessToken);
        var initialFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, initialSession);
        var initialToken = initialFlow.Tokens.AccessToken;
        var parsedInitial = AuthFlowHelper.ParseJwt(initialToken);
        Assert.Equal(initialVersion, (int)parsedInitial.GetRequiredLong("ver"));

        var initialCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, initialSession);

        // 预置条件：旧令牌可用、会话活跃、授权码可用。
        using (var response = await SendJsonAsync(client, HttpMethod.Get, UsersPath, initialToken))
        {
            await RequireOkBodyAsync(response, "禁用前访问用户列表", initialToken, adminAccessToken);
        }

        async Task AssertSessionInactiveAsync(string sessionToken, string label)
        {
            var sessions = await host.QueryAsync(db => db.Sessions
                .AsNoTracking()
                .Where(item => item.UserId == userId)
                .ToListAsync());
            Assert.All(
                sessions,
                item => Assert.False(
                    item.IsActive(DateTime.UtcNow),
                    $"{label}: 会话必须被删除或撤销"));
            Assert.DoesNotContain(
                sessions,
                item => AuthFlowHelper.IsSha256HashOf(sessionToken, item.TokenHash)
                    && item.IsActive(DateTime.UtcNow));
        }

        async Task AssertCodeUnusableAsync(AuthorizationCodeResult code, string label)
        {
            var codes = await host.QueryAsync(db => db.AuthorizationCodes
                .AsNoTracking()
                .Where(item => item.UserId == userId)
                .ToListAsync());
            Assert.All(
                codes,
                item => Assert.False(
                    item.IsUsable(DateTime.UtcNow),
                    $"{label}: 未使用授权码必须失效"));
            Assert.DoesNotContain(
                codes,
                item => AuthFlowHelper.IsSha256HashOf(code.Code, item.CodeHash)
                    && item.IsUsable(DateTime.UtcNow));
        }

        async Task AssertOldTokenRejectedAsync(string token, string label)
        {
            using (var response = await SendJsonAsync(client, HttpMethod.Get, UsersPath, token))
            {
                await AssertUnauthorizedEnvelopeAsync(response, label + "（用户列表）", token);
            }

            using (var response = await AuthFlowHelper.GetUserInfoAsync(client, "Bearer " + token))
            {
                await AssertInvalidTokenOAuthAsync(response, label + "（userinfo）", token);
            }
        }

        // 1. 禁用用户。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   UsersPath + "/" + userId,
                   adminAccessToken,
                   new { displayName, enabled = false }))
        {
            var disabled = await AssertUserResponseAsync(
                response,
                "禁用用户",
                username,
                displayName,
                false,
                initialPassword,
                adminAccessToken);
            Assert.Equal(userId, disabled.Id);
        }

        var afterDisable = await RequireUserAsync(host, userId);
        Assert.False(afterDisable.Enabled);
        Assert.Equal(initialVersion + 1, afterDisable.TokenVersion);
        Assert.True(
            hasher.Verify(initialPassword, afterDisable.PasswordHash),
            "禁用用户不应修改密码哈希");

        await AssertOldTokenRejectedAsync(initialToken, "禁用后旧令牌");
        await AssertSessionInactiveAsync(initialSession, "禁用后旧会话");
        await AssertAuthorizeRedirectsToLoginAsync(client, initialSession, "禁用后旧会话授权");
        await AssertTokenExchangeInvalidGrantAsync(client, initialCode, "禁用后未使用授权码");

        using (var disabledLogin = await AuthFlowHelper.PostLoginAsync(
                   client,
                   username,
                   initialPassword,
                   AuthFlowHelper.CreateAuthorizeReturnTo()))
        {
            await AssertLoginUnauthorizedAsync(disabledLogin, "禁用后登录", initialPassword);
        }

        // 2. 重新启用：不复活旧令牌，新的登录可用。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   UsersPath + "/" + userId,
                   adminAccessToken,
                   new { displayName, enabled = true }))
        {
            var reenabled = await AssertUserResponseAsync(
                response,
                "重新启用用户",
                username,
                displayName,
                true,
                initialPassword,
                adminAccessToken);
            Assert.Equal(userId, reenabled.Id);
        }

        var afterReenable = await RequireUserAsync(host, userId);
        Assert.True(afterReenable.Enabled);
        Assert.Equal(afterDisable.TokenVersion, afterReenable.TokenVersion);
        await AssertOldTokenRejectedAsync(initialToken, "重新启用后旧令牌");

        var reenabledSession = await LoginAndAssertSuccessAsync(
            client,
            username,
            initialPassword,
            "重新启用后登录",
            initialPassword,
            adminAccessToken);
        var reenabledFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, reenabledSession);
        var reenabledToken = reenabledFlow.Tokens.AccessToken;
        var parsedReenabled = AuthFlowHelper.ParseJwt(reenabledToken);
        Assert.Equal(afterReenable.TokenVersion, (int)parsedReenabled.GetRequiredLong("ver"));

        using (var response = await SendJsonAsync(client, HttpMethod.Get, UsersPath, reenabledToken))
        {
            await RequireOkBodyAsync(response, "重新启用后新令牌访问", reenabledToken, adminAccessToken);
        }

        var codeBeforeReset = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            reenabledSession);

        // 3. 重置密码：旧令牌、会话、授权码失效；旧密码失败，新密码成功。
        var beforeReset = await RequireUserAsync(host, userId);
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath + "/" + userId + "/password",
                   adminAccessToken,
                   new { newPassword = resetPassword }))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "重置生命周期用户密码",
                initialPassword,
                resetPassword,
                beforeReset.PasswordHash,
                adminAccessToken);
        }

        var afterReset = await RequireUserAsync(host, userId);
        Assert.Equal(beforeReset.TokenVersion + 1, afterReset.TokenVersion);
        Assert.NotEqual(beforeReset.PasswordHash, afterReset.PasswordHash);
        Assert.True(hasher.Verify(resetPassword, afterReset.PasswordHash));
        Assert.False(hasher.Verify(initialPassword, afterReset.PasswordHash));

        await AssertOldTokenRejectedAsync(reenabledToken, "重置密码后旧令牌");
        await AssertSessionInactiveAsync(reenabledSession, "重置密码后旧会话");
        await AssertAuthorizeRedirectsToLoginAsync(client, reenabledSession, "重置密码后旧会话授权");
        await AssertCodeUnusableAsync(codeBeforeReset, "重置密码后未使用授权码");
        await AssertTokenExchangeInvalidGrantAsync(client, codeBeforeReset, "重置密码后交换授权码");

        using (var oldPasswordLogin = await AuthFlowHelper.PostLoginAsync(
                   client,
                   username,
                   initialPassword,
                   AuthFlowHelper.CreateAuthorizeReturnTo()))
        {
            await AssertLoginUnauthorizedAsync(oldPasswordLogin, "重置密码后旧密码登录", initialPassword);
        }

        var resetSession = await LoginAndAssertSuccessAsync(
            client,
            username,
            resetPassword,
            "重置密码后新密码登录",
            resetPassword,
            adminAccessToken);
        var resetFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, resetSession);
        var resetToken = resetFlow.Tokens.AccessToken;
        var parsedReset = AuthFlowHelper.ParseJwt(resetToken);
        Assert.Equal(afterReset.TokenVersion, (int)parsedReset.GetRequiredLong("ver"));

        using (var response = await SendJsonAsync(client, HttpMethod.Get, UsersPath, resetToken))
        {
            await RequireOkBodyAsync(response, "重置密码后新令牌访问", resetToken, adminAccessToken);
        }

        // 4. 删除用户：级联清理会话、授权码、撤销记录；旧令牌和登录均失败。
        var deleteLogoutFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, resetSession);
        var tokenToLogout = deleteLogoutFlow.Tokens.AccessToken;
        using (var logoutResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + tokenToLogout))
        {
            await AssertEmptySuccessResponseAsync(
                logoutResponse,
                "删除前仅用 Bearer 登出以生成撤销记录",
                tokenToLogout,
                adminAccessToken);
        }

        var deleteCheckFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, resetSession);
        var tokenForDeleteCheck = deleteCheckFlow.Tokens.AccessToken;
        var codeBeforeDelete = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            resetSession);

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath,
                   tokenForDeleteCheck))
        {
            await RequireOkBodyAsync(response, "删除前访问用户列表", tokenForDeleteCheck, adminAccessToken);
        }

        var activeSessionsBeforeDelete = await host.QueryAsync(db => db.Sessions
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.Contains(
            activeSessionsBeforeDelete,
            item => AuthFlowHelper.IsSha256HashOf(resetSession, item.TokenHash)
                && item.IsActive(DateTime.UtcNow));

        var usableCodesBeforeDelete = await host.QueryAsync(db => db.AuthorizationCodes
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.Contains(
            usableCodesBeforeDelete,
            item => AuthFlowHelper.IsSha256HashOf(codeBeforeDelete.Code, item.CodeHash)
                && item.IsUsable(DateTime.UtcNow));

        var revokedBeforeDelete = await host.QueryAsync(db => db.RevokedTokens
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToListAsync());
        Assert.NotEmpty(revokedBeforeDelete);

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "删除生命周期用户",
                tokenForDeleteCheck,
                resetToken,
                resetPassword,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + userId,
                   adminAccessToken))
        {
            await AssertNotFoundAsync(
                response,
                "删除后查看生命周期用户",
                tokenForDeleteCheck,
                adminAccessToken);
        }

        var deletedUser = await host.QueryAsync(db => db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId));
        Assert.Null(deletedUser);
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.Sessions.AsNoTracking().CountAsync(item => item.UserId == userId)));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.AuthorizationCodes.AsNoTracking().CountAsync(item => item.UserId == userId)));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.RevokedTokens.AsNoTracking().CountAsync(item => item.UserId == userId)));

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath,
                   tokenForDeleteCheck))
        {
            await AssertUnauthorizedEnvelopeAsync(
                response,
                "删除后旧令牌访问用户列表",
                tokenForDeleteCheck);
        }

        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + tokenForDeleteCheck))
        {
            await AssertInvalidTokenOAuthAsync(response, "删除后旧令牌访问 userinfo", tokenForDeleteCheck);
        }

        using (var deletedLogin = await AuthFlowHelper.PostLoginAsync(
                   client,
                   username,
                   resetPassword,
                   AuthFlowHelper.CreateAuthorizeReturnTo()))
        {
            await AssertLoginUnauthorizedAsync(deletedLogin, "删除后登录", resetPassword);
        }
    }

    [Fact]
    public async Task Users_RequireBearer_AllowAnyAuthenticatedUser_WithoutRolesOrAppsGating()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        Assert.Equal(AuthFlowHelper.DefaultUsername, admin.Username);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        const string operatorUsername = "normal-operator";
        const string operatorDisplayName = "普通操作员";
        const string operatorPassword = "Operator123";
        var operatorId = Guid.Empty;

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   adminAccessToken,
                   new
                   {
                       username = operatorUsername,
                       displayName = operatorDisplayName,
                       password = operatorPassword,
                       enabled = true
                   }))
        {
            var created = await AssertUserResponseAsync(
                response,
                "创建普通操作员用户",
                operatorUsername,
                operatorDisplayName,
                true,
                operatorPassword,
                adminAccessToken);
            operatorId = created.Id;
        }

        var operatorUser = await RequireUserAsync(host, operatorId);

        // 普通用户登录并获取访问令牌；令牌中不得包含角色/管理员/权限声明。
        var operatorSession = await LoginAndAssertSuccessAsync(
            client,
            operatorUsername,
            operatorPassword,
            "普通操作员登录",
            operatorPassword,
            adminAccessToken);
        var operatorFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            operatorSession);
        var operatorToken = operatorFlow.Tokens.AccessToken;
        var parsedOperatorToken = AuthFlowHelper.ParseJwt(operatorToken);
        Assert.Equal(operatorId.ToString(), parsedOperatorToken.GetRequiredString("sub"));
        Assert.Equal(operatorUser.TokenVersion, (int)parsedOperatorToken.GetRequiredLong("ver"));
        Assert.False(parsedOperatorToken.HasClaim("role"), "令牌不得包含 role 声明");
        Assert.False(parsedOperatorToken.HasClaim("roles"), "令牌不得包含 roles 声明");
        Assert.False(parsedOperatorToken.HasClaim("isAdmin"), "令牌不得包含 isAdmin 声明");
        Assert.False(parsedOperatorToken.HasClaim("is_admin"), "令牌不得包含 is_admin 声明");
        Assert.False(parsedOperatorToken.HasClaim("admin"), "令牌不得包含 admin 声明");
        Assert.False(parsedOperatorToken.HasClaim("permissions"), "令牌不得包含 permissions 声明");

        // 生成已撤销令牌。
        var revokeFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, operatorSession);
        var revokedToken = revokeFlow.Tokens.AccessToken;
        using (var logoutResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + revokedToken))
        {
            await AssertEmptySuccessResponseAsync(
                logoutResponse,
                "撤销普通用户测试令牌",
                revokedToken,
                operatorToken,
                adminAccessToken);
        }

        var revokedCount = await host.QueryAsync(db => db.RevokedTokens
            .AsNoTracking()
            .CountAsync(item => item.UserId == operatorId));
        Assert.True(revokedCount >= 1, "登出后必须存在对应的令牌撤销记录");

        // 生成已过期令牌与签名密钥错误令牌。
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expiredPayload = AuthFlowHelper.CreateAccessTokenPayload(
            operatorId,
            clientId: AuthFlowHelper.DefaultClientId,
            tokenVersion: operatorUser.TokenVersion,
            issuedAtSeconds: nowUnix - 7200,
            lifetimeSeconds: 3600);
        var expiredToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            expiredPayload,
            AuthFlowHelper.TestSigningKey);

        var wrongKeyPayload = AuthFlowHelper.CreateAccessTokenPayload(
            operatorId,
            clientId: AuthFlowHelper.DefaultClientId,
            tokenVersion: operatorUser.TokenVersion);
        var wrongKeyToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            wrongKeyPayload,
            "another-integration-test-signing-key-0123456789abcdef");

        const string malformedToken = "not-a-jwt";
        var missingUserId = Guid.NewGuid();
        const string shouldNotCreateUsername = "should-not-create";
        const string shouldNotPassword = "ShouldNot123";

        var unauthorizedTokens = new (string Label, string? Token)[]
        {
            ("缺失令牌", null),
            ("格式非法令牌", malformedToken),
            ("错误签名密钥令牌", wrongKeyToken),
            ("已过期令牌", expiredToken),
            ("已撤销令牌", revokedToken)
        };

        var endpoints = new (string Label, HttpMethod Method, string Path, object? Body)[]
        {
            ("用户列表", HttpMethod.Get, UsersPath, null),
            (
                "创建用户",
                HttpMethod.Post,
                UsersPath,
                new
                {
                    username = shouldNotCreateUsername,
                    displayName = "不应创建",
                    password = shouldNotPassword,
                    enabled = true
                }),
            (
                "用户详情",
                HttpMethod.Get,
                UsersPath + "/" + missingUserId,
                null),
            (
                "更新用户",
                HttpMethod.Put,
                UsersPath + "/" + missingUserId,
                new { displayName = "不应更新", enabled = false }),
            (
                "重置密码",
                HttpMethod.Post,
                UsersPath + "/" + missingUserId + "/password",
                new { newPassword = shouldNotPassword }),
            ("删除用户", HttpMethod.Delete, UsersPath + "/" + missingUserId, null)
        };

        foreach (var tokenCase in unauthorizedTokens)
        {
            foreach (var endpoint in endpoints)
            {
                using var response = await SendJsonAsync(
                    client,
                    endpoint.Method,
                    endpoint.Path,
                    tokenCase.Token,
                    endpoint.Body);
                await AssertUnauthorizedEnvelopeAsync(
                    response,
                    $"{tokenCase.Label}访问{endpoint.Label}",
                    tokenCase.Token,
                    shouldNotPassword);
            }
        }

        // 未认证/非法令牌请求不得产生任何写入。
        Assert.Equal(
            2,
            await host.QueryAsync(db => db.Users.AsNoTracking().CountAsync()));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.Users
                .AsNoTracking()
                .CountAsync(item => item.Username == shouldNotCreateUsername)));
        Assert.Equal(
            operatorDisplayName,
            (await RequireUserAsync(host, operatorId)).DisplayName);

        // 删除全部应用（iam_apps）后仍允许普通认证用户访问，证明无应用级门控。
        await host.ExecuteAsync(async db =>
        {
            var apps = await db.Apps.ToListAsync();
            db.Apps.RemoveRange(apps);
            await db.SaveChangesAsync();
        });
        Assert.Equal(0, await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));

        // 普通已认证用户可执行列表/详情与完整管理操作。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath,
                   operatorToken))
        {
            var body = await RequireOkBodyAsync(
                response,
                "普通用户获取用户列表",
                operatorToken,
                adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "普通用户获取用户列表", body);
            Assert.Equal(2, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "普通用户获取用户列表", body);
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(
                new[] { operatorUsername, "admin" },
                ReadUsernames(items, "普通用户获取用户列表"));
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + operatorId,
                   operatorToken))
        {
            await AssertUserResponseAsync(
                response,
                "普通用户查看自己的详情",
                operatorUsername,
                operatorDisplayName,
                true,
                operatorToken,
                adminAccessToken);
        }

        const string managedUsername = "managed-by-operator";
        const string managedInitialDisplayName = "被普通用户创建";
        const string managedPassword = "Managed123";
        const string managedUpdatedDisplayName = "被普通用户更新";
        const string managedNewPassword = "ManagedNew456";
        var managedId = Guid.Empty;

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath,
                   operatorToken,
                   new
                   {
                       username = managedUsername,
                       displayName = managedInitialDisplayName,
                       password = managedPassword,
                       enabled = true
                   }))
        {
            var created = await AssertUserResponseAsync(
                response,
                "普通用户创建用户",
                managedUsername,
                managedInitialDisplayName,
                true,
                managedPassword,
                operatorToken,
                adminAccessToken);
            managedId = created.Id;
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   UsersPath + "/" + managedId,
                   operatorToken,
                   new { displayName = managedUpdatedDisplayName, enabled = false }))
        {
            await AssertUserResponseAsync(
                response,
                "普通用户更新用户",
                managedUsername,
                managedUpdatedDisplayName,
                false,
                managedPassword,
                operatorToken,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   UsersPath + "/" + managedId + "/password",
                   operatorToken,
                   new { newPassword = managedNewPassword }))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "普通用户重置密码",
                managedPassword,
                managedNewPassword,
                operatorToken,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   UsersPath + "/" + managedId,
                   operatorToken))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "普通用户删除用户",
                managedPassword,
                managedNewPassword,
                operatorToken,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath + "/" + managedId,
                   operatorToken))
        {
            await AssertNotFoundAsync(
                response,
                "普通用户查看已删除用户",
                operatorToken,
                adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   UsersPath,
                   operatorToken))
        {
            var body = await RequireOkBodyAsync(
                response,
                "普通用户删除后重新获取用户列表",
                operatorToken,
                adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "普通用户删除后重新获取用户列表", body);
            Assert.Equal(2, data.GetProperty("total").GetInt32());
            Assert.Equal(
                new[] { operatorUsername, "admin" },
                ReadUsernames(RequireItemsArray(data, "普通用户删除后重新获取用户列表", body),
                    "普通用户删除后重新获取用户列表"));
        }
    }

    private static async Task<IamUser> GetAdminAsync(IamTestHost host)
    {
        return await host.QueryAsync(db => db.Users
            .AsNoTracking()
            .SingleAsync(user => user.Username == AuthFlowHelper.DefaultUsername));
    }

    private static async Task<IamUser> RequireUserAsync(IamTestHost host, Guid userId)
    {
        return await host.QueryAsync(db => db.Users
            .AsNoTracking()
            .SingleAsync(user => user.Id == userId));
    }

    private static IamUser CreateSeedUser(
        Guid id,
        string username,
        string displayName,
        DateTime createdAt)
    {
        var user = TestDataFactory.CreateUser(
            id: id,
            username: username,
            displayName: displayName,
            enabled: true);
        user.CreatedAt = createdAt;
        user.UpdatedAt = createdAt;
        return user;
    }

    private static async Task<string> GetAdminAccessTokenAsync(HttpClient client)
    {
        var sessionToken = await LoginAndAssertSuccessAsync(
            client,
            AuthFlowHelper.DefaultUsername,
            AuthFlowHelper.DefaultPassword,
            "管理员登录",
            AuthFlowHelper.DefaultPassword);
        var flow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        return flow.Tokens.AccessToken;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string? accessToken = null,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            request.Headers.TryAddWithoutValidation(
                "Authorization",
                "Bearer " + accessToken);
        }

        if (body is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json");
        }

        return await client.SendAsync(request);
    }

    private static async Task<string> RequireOkBodyAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);
        using var document = JsonDocument.Parse(body);
        AssertSuccessEnvelope(document.RootElement, label, body);
        return body;
    }

    private static async Task<ParsedUserResponse> AssertUserResponseAsync(
        HttpResponseMessage response,
        string label,
        string? expectedUsername = null,
        string? expectedDisplayName = null,
        bool? expectedEnabled = null,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        AssertSuccessEnvelope(root, label, body);
        var data = RequireDataObject(root, label, body);
        AssertUserDto(data, label);

        var id = Guid.Parse(data.GetProperty("id").GetString()!);
        var username = data.GetProperty("username").GetString()!;
        var displayName = data.GetProperty("displayName").GetString()!;
        var enabled = data.GetProperty("enabled").GetBoolean();

        if (expectedUsername is not null)
        {
            Assert.Equal(expectedUsername, username);
        }

        if (expectedDisplayName is not null)
        {
            Assert.Equal(expectedDisplayName, displayName);
        }

        if (expectedEnabled.HasValue)
        {
            Assert.Equal(expectedEnabled.Value, enabled);
        }

        return new ParsedUserResponse
        {
            Id = id,
            Username = username,
            DisplayName = displayName,
            Enabled = enabled,
            Body = body
        };
    }

    private static async Task AssertEmptySuccessResponseAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        AssertSuccessEnvelope(root, label, body);
        if (root.TryGetProperty("data", out var dataElement))
        {
            Assert.True(
                dataElement.ValueKind == JsonValueKind.Null,
                $"{label}: 空成功响应 data 必须为 null，实际: {dataElement.GetRawText()}");
        }
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response,
        string label,
        string[] expectedFields,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"{label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 响应体必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.Number
                && codeElement.TryGetInt32(out var code)
                && code == IamErrorCodes.ValidationError,
            $"{label}: code 预期 {IamErrorCodes.ValidationError}，响应体: {body}");
        Assert.True(
            root.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(messageElement.GetString()),
            $"{label}: message 必须为非空字符串，响应体: {body}");
        if (root.TryGetProperty("data", out var dataElement))
        {
            Assert.True(
                dataElement.ValueKind == JsonValueKind.Null,
                $"{label}: 校验失败响应 data 必须为 null，实际: {dataElement.GetRawText()}");
        }

        Assert.True(
            root.TryGetProperty("errors", out var errorsElement)
                && errorsElement.ValueKind == JsonValueKind.Object,
            $"{label}: 400 响应必须包含 errors 对象，响应体: {body}");
        foreach (var field in expectedFields)
        {
            Assert.True(
                TryGetPropertyIgnoreCase(errorsElement, field, out var fieldErrors),
                $"{label}: errors 必须包含字段 '{field}'，实际: {errorsElement.GetRawText()}");
            Assert.True(
                fieldErrors.ValueKind == JsonValueKind.Array
                    && fieldErrors.GetArrayLength() > 0,
                $"{label}: 字段 '{field}' 的错误数组必须非空，实际: {fieldErrors.GetRawText()}");
            foreach (var item in fieldErrors.EnumerateArray())
            {
                Assert.True(
                    item.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(item.GetString()),
                    $"{label}: 字段 '{field}' 的错误消息必须为非空字符串");
            }
        }

        AssertNoRoleProperties(root, label);
    }

    private static async Task AssertConflictAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        await AssertApiErrorEnvelopeAsync(
            response,
            label,
            HttpStatusCode.Conflict,
            IamErrorCodes.Conflict,
            forbiddenSecrets);
    }

    private static async Task AssertNotFoundAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        await AssertApiErrorEnvelopeAsync(
            response,
            label,
            HttpStatusCode.NotFound,
            IamErrorCodes.NotFound,
            forbiddenSecrets);
    }

    private static async Task AssertApiErrorEnvelopeAsync(
        HttpResponseMessage response,
        string label,
        HttpStatusCode expectedStatus,
        int expectedCode,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expectedStatus,
            $"{label}: 预期 {(int)expectedStatus}，实际 {(int)response.StatusCode}，响应体: {body}");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 响应体必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.Number
                && codeElement.TryGetInt32(out var code)
                && code == expectedCode,
            $"{label}: code 预期 {expectedCode}，响应体: {body}");
        Assert.True(
            root.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(messageElement.GetString()),
            $"{label}: message 必须为非空字符串，响应体: {body}");
        if (root.TryGetProperty("data", out var dataElement))
        {
            Assert.True(
                dataElement.ValueKind == JsonValueKind.Null,
                $"{label}: 错误响应 data 必须为 null，实际: {dataElement.GetRawText()}");
        }

        if (root.TryGetProperty("errors", out var errorsElement))
        {
            Assert.True(
                errorsElement.ValueKind == JsonValueKind.Null,
                $"{label}: 错误响应不应包含字段级 errors，实际: {errorsElement.GetRawText()}");
        }

        AssertNoRoleProperties(root, label);
    }

    private static async Task AssertUnauthorizedEnvelopeAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            $"{label}: 预期 401，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 401 响应必须设置 Cache-Control: no-store");
        Assert.True(
            AuthFlowHelper.HasInvalidTokenWwwAuthenticate(response),
            $"{label}: 401 响应必须包含 WWW-Authenticate: Bearer error=\"invalid_token\"");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 响应体必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.Number
                && codeElement.TryGetInt32(out var code)
                && code == IamErrorCodes.Unauthorized,
            $"{label}: code 预期 {IamErrorCodes.Unauthorized}，响应体: {body}");
        Assert.True(
            root.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(messageElement.GetString()),
            $"{label}: message 必须为非空字符串，响应体: {body}");
        if (root.TryGetProperty("data", out var dataElement))
        {
            Assert.True(
                dataElement.ValueKind == JsonValueKind.Null,
                $"{label}: 401 响应 data 必须为 null，实际: {dataElement.GetRawText()}");
        }

        if (root.TryGetProperty("errors", out var errorsElement))
        {
            Assert.True(
                errorsElement.ValueKind == JsonValueKind.Null,
                $"{label}: 401 响应不得包含字段级 errors，实际: {errorsElement.GetRawText()}");
        }

        AssertNoRoleProperties(root, label);
    }

    private static async Task AssertInvalidTokenOAuthAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            $"{label}: 预期 401，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 401 响应必须设置 Cache-Control: no-store");
        Assert.True(
            AuthFlowHelper.HasInvalidTokenWwwAuthenticate(response),
            $"{label}: 401 响应必须包含 WWW-Authenticate: Bearer error=\"invalid_token\"");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: OAuth 401 响应必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String
                && string.Equals(
                    errorElement.GetString(),
                    "invalid_token",
                    StringComparison.Ordinal),
            $"{label}: error 预期 invalid_token，响应体: {body}");
        Assert.True(
            root.TryGetProperty("error_description", out var descriptionElement)
                && descriptionElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(descriptionElement.GetString()),
            $"{label}: error_description 必须为非空字符串，响应体: {body}");
        Assert.False(
            root.TryGetProperty("access_token", out _),
            $"{label}: 401 响应不得包含 access_token");
        Assert.False(
            root.TryGetProperty("id_token", out _),
            $"{label}: 401 响应不得包含 id_token");
        AssertNoRoleProperties(root, label);
    }

    private static async Task AssertLoginUnauthorizedAsync(
        HttpResponseMessage response,
        string label,
        params string?[] forbiddenSecrets)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            $"{label}: 预期 401，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 登录失败响应必须设置 Cache-Control: no-store");
        var cookies = AuthFlowHelper.ParseSetCookies(response);
        Assert.Null(
            AuthFlowHelper.FindCookie(cookies, AuthFlowHelper.DefaultCookieName));
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, forbiddenSecrets);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 登录失败响应必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.Number
                && codeElement.TryGetInt32(out var code)
                && code == IamErrorCodes.Unauthorized,
            $"{label}: code 预期 {IamErrorCodes.Unauthorized}，响应体: {body}");
        Assert.True(
            root.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(messageElement.GetString()),
            $"{label}: message 必须为非空字符串，响应体: {body}");
        if (root.TryGetProperty("data", out var dataElement))
        {
            Assert.True(
                dataElement.ValueKind == JsonValueKind.Null,
                $"{label}: 登录失败响应 data 必须为 null，实际: {dataElement.GetRawText()}");
        }

        if (root.TryGetProperty("errors", out var errorsElement))
        {
            Assert.True(
                errorsElement.ValueKind == JsonValueKind.Null,
                $"{label}: 登录失败响应不得包含字段级错误，实际: {errorsElement.GetRawText()}");
        }

        AssertNoRoleProperties(root, label);
    }

    private static async Task<string> LoginAndAssertSuccessAsync(
        HttpClient client,
        string username,
        string password,
        string label,
        params string?[] forbiddenSecrets)
    {
        var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
        using var response = await AuthFlowHelper.PostLoginAsync(
            client,
            username,
            password,
            returnTo);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 登录成功响应必须设置 Cache-Control: no-store");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(body, label, new[] { password }.Concat(forbiddenSecrets));

        using (var document = JsonDocument.Parse(body))
        {
            var root = document.RootElement;
            AssertSuccessEnvelope(root, label, body);
            var data = RequireDataObject(root, label, body);
            Assert.True(
                data.TryGetProperty("redirectUrl", out var redirectElement)
                    && redirectElement.ValueKind == JsonValueKind.String
                    && string.Equals(
                        redirectElement.GetString(),
                        returnTo,
                        StringComparison.Ordinal),
                $"{label}: redirectUrl 预期 {returnTo}，响应体: {body}");
        }

        var cookies = AuthFlowHelper.ParseSetCookies(response);
        var sessionCookie = AuthFlowHelper.FindCookie(
            cookies,
            AuthFlowHelper.DefaultCookieName);
        Assert.NotNull(sessionCookie);
        Assert.False(
            string.IsNullOrWhiteSpace(sessionCookie!.Value),
            $"{label}: 登录成功必须设置非空会话 Cookie");
        Assert.True(sessionCookie.HttpOnly, $"{label}: 会话 Cookie 必须为 HttpOnly");
        Assert.Equal("/", sessionCookie.Path);
        return sessionCookie.Value;
    }

    private static async Task AssertTokenExchangeInvalidGrantAsync(
        HttpClient client,
        AuthorizationCodeResult authorizationCode,
        string label)
    {
        using var response = await AuthFlowHelper.PostTokenAsync(
            client,
            AuthFlowHelper.CreateTokenForm(authorizationCode));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"{label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 令牌失败响应必须设置 Cache-Control: no-store");
        AssertJsonContentType(response, label, body);
        AssertNoSecretsInBody(
            body,
            label,
            new[] { authorizationCode.Code, authorizationCode.CodeVerifier });

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 令牌错误响应必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String
                && string.Equals(
                    errorElement.GetString(),
                    "invalid_grant",
                    StringComparison.Ordinal),
            $"{label}: error 预期 invalid_grant，响应体: {body}");
        Assert.True(
            root.TryGetProperty("error_description", out var descriptionElement)
                && descriptionElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(descriptionElement.GetString()),
            $"{label}: error_description 必须为非空字符串，响应体: {body}");
        Assert.False(
            root.TryGetProperty("access_token", out _),
            $"{label}: 令牌错误响应不得包含 access_token");
        Assert.False(
            root.TryGetProperty("id_token", out _),
            $"{label}: 令牌错误响应不得包含 id_token");
        AssertNoRoleProperties(root, label);
    }

    private static async Task AssertAuthorizeRedirectsToLoginAsync(
        HttpClient client,
        string sessionToken,
        string label)
    {
        var verifier = AuthFlowHelper.CreateCodeVerifier();
        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("response_type", "code"),
            new("client_id", AuthFlowHelper.DefaultClientId),
            new("redirect_uri", AuthFlowHelper.DefaultRedirectUri),
            new("state", "state-" + Guid.NewGuid().ToString("N")),
            new("code_challenge", AuthFlowHelper.ComputeCodeChallenge(verifier)),
            new("code_challenge_method", "S256"),
            new("scope", "openid profile")
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            AuthFlowHelper.BuildAuthorizeUrl(parameters));
        request.Headers.TryAddWithoutValidation(
            "Cookie",
            $"{AuthFlowHelper.DefaultCookieName}={sessionToken}");
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.Redirect,
            $"{label}: 预期 302 重定向登录页，实际 {(int)response.StatusCode}，响应体: {body}");
        var location = response.Headers.Location;
        Assert.NotNull(location);
        var locationUrl = location!.AbsoluteUri;
        Assert.True(
            locationUrl.StartsWith(AuthFlowHelper.DefaultSsoLoginUrl, StringComparison.Ordinal),
            $"{label}: 应重定向到 SSO 登录页 {AuthFlowHelper.DefaultSsoLoginUrl}，实际 {locationUrl}");
        var loginQuery = AuthFlowHelper.ParseQueryString(locationUrl);
        Assert.False(loginQuery.ContainsKey("code"), $"{label}: 登录跳转不得携带授权码");
    }

    private static Dictionary<string, object?> CreateUserPayload(
        string? username = null,
        string? displayName = null,
        string? password = null,
        bool? enabled = true)
    {
        var payload = new Dictionary<string, object?>();
        if (username is not null)
        {
            payload["username"] = username;
        }

        if (displayName is not null)
        {
            payload["displayName"] = displayName;
        }

        if (password is not null)
        {
            payload["password"] = password;
        }

        if (enabled.HasValue)
        {
            payload["enabled"] = enabled.Value;
        }

        return payload;
    }

    private static Dictionary<string, object?> CreateUpdatePayload(
        string? displayName,
        bool? enabled)
    {
        var payload = new Dictionary<string, object?>();
        if (displayName is not null)
        {
            payload["displayName"] = displayName;
        }

        if (enabled.HasValue)
        {
            payload["enabled"] = enabled.Value;
        }

        return payload;
    }

    private static Dictionary<string, object?> CreateResetPayload(string? newPassword)
    {
        var payload = new Dictionary<string, object?>();
        if (newPassword is not null)
        {
            payload["newPassword"] = newPassword;
        }

        return payload;
    }

    private static void AssertSuccessEnvelope(
        JsonElement root,
        string label,
        string body)
    {
        Assert.True(
            root.ValueKind == JsonValueKind.Object,
            $"{label}: 响应体必须为 JSON 对象，实际: {body}");
        Assert.True(
            root.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.Number
                && codeElement.TryGetInt32(out var code)
                && code == IamErrorCodes.Success,
            $"{label}: code 预期 {IamErrorCodes.Success}，响应体: {body}");
        Assert.True(
            root.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(messageElement.GetString()),
            $"{label}: message 必须为非空字符串，响应体: {body}");
        if (root.TryGetProperty("errors", out var errorsElement))
        {
            Assert.True(
                errorsElement.ValueKind == JsonValueKind.Null,
                $"{label}: 成功响应不得包含 errors，实际: {errorsElement.GetRawText()}");
        }

        AssertNoRoleProperties(root, label);
    }

    private static void AssertNoRoleProperties(JsonElement element, string label)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.False(
                    RolePropertyNames.Contains(
                        property.Name,
                        StringComparer.OrdinalIgnoreCase),
                    $"{label}: 响应不得包含角色/权限字段 '{property.Name}'");
                AssertNoRoleProperties(property.Value, label);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                AssertNoRoleProperties(item, label);
            }
        }
    }

    private static void AssertNoSecretsInBody(
        string body,
        string label,
        IEnumerable<string?> secrets)
    {
        foreach (var secret in secrets)
        {
            if (string.IsNullOrWhiteSpace(secret))
            {
                continue;
            }

            Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
        }
    }

    private static void AssertJsonContentType(
        HttpResponseMessage response,
        string label,
        string body)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        Assert.True(
            string.Equals(
                mediaType,
                "application/json",
                StringComparison.OrdinalIgnoreCase),
            $"{label}: Content-Type 必须为 application/json，实际 {mediaType ?? "<null>"}，响应体: {body}");
    }

    private static JsonElement RequireDataObject(
        JsonElement root,
        string label,
        string body)
    {
        Assert.True(
            root.TryGetProperty("data", out var data)
                && data.ValueKind == JsonValueKind.Object,
            $"{label}: data 必须为 JSON 对象，响应体: {body}");
        return data;
    }

    private static JsonElement RequireItemsArray(
        JsonElement data,
        string label,
        string body)
    {
        Assert.True(
            data.TryGetProperty("items", out var items)
                && items.ValueKind == JsonValueKind.Array,
            $"{label}: data.items 必须为数组，响应体: {body}");
        return items;
    }

    private static IReadOnlyList<string> ReadUsernames(JsonElement items, string label)
    {
        var usernames = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            AssertUserDto(item, label);
            usernames.Add(item.GetProperty("username").GetString()!);
        }

        return usernames;
    }

    private static void AssertUserDto(JsonElement user, string label)
    {
        Assert.True(
            user.ValueKind == JsonValueKind.Object,
            $"{label}: 用户对象必须为 JSON 对象");
        var names = user.EnumerateObject().Select(property => property.Name).ToArray();
        Assert.True(
            names.Length == UserDtoPropertyNames.Length
                && UserDtoPropertyNames.All(
                    expected => names.Contains(expected, StringComparer.Ordinal)),
            $"{label}: UserDto 字段必须精确为 [{string.Join(", ", UserDtoPropertyNames)}]，"
                + $"实际 [{string.Join(", ", names)}]");

        Assert.True(
            user.TryGetProperty("id", out var idElement)
                && idElement.ValueKind == JsonValueKind.String
                && Guid.TryParse(idElement.GetString(), out var id)
                && id != Guid.Empty,
            $"{label}: UserDto.id 必须为非空 UUID 字符串");

        Assert.True(
            user.TryGetProperty("username", out var usernameElement)
                && usernameElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(usernameElement.GetString()),
            $"{label}: UserDto.username 必须为非空字符串");
        Assert.True(
            user.TryGetProperty("displayName", out var displayNameElement)
                && displayNameElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(displayNameElement.GetString()),
            $"{label}: UserDto.displayName 必须为非空字符串");
        Assert.True(
            user.TryGetProperty("enabled", out var enabledElement)
                && (enabledElement.ValueKind == JsonValueKind.True
                    || enabledElement.ValueKind == JsonValueKind.False),
            $"{label}: UserDto.enabled 必须为布尔值");

        foreach (var timeField in new[] { "createdAt", "updatedAt" })
        {
            Assert.True(
                user.TryGetProperty(timeField, out var timeElement)
                    && timeElement.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(
                        timeElement.GetString(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out _),
                $"{label}: UserDto.{timeField} 必须为 ISO 8601 时间字符串");
        }
    }

    private static bool TryGetPropertyIgnoreCase(
        JsonElement element,
        string name,
        out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private sealed class ParsedUserResponse
    {
        public Guid Id { get; init; }

        public string Username { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public bool Enabled { get; init; }

        public string Body { get; init; } = string.Empty;
    }
}
