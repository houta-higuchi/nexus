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

namespace Nexus.Iam.IntegrationTests.Apps;

public class AppsApiTests
{
    private const string AppsPath = "/api/apps";

    private static readonly string[] AppDtoPropertyNames =
    {
        "id",
        "name",
        "code",
        "url",
        "description",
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
    public async Task Apps_CrudListGetPaginationKeywordSort()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        var baseTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000101");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000102");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000103");

        await host.ExecuteAsync(async db =>
        {
            var apps = await db.Apps.ToListAsync();
            Assert.Equal(2, apps.Count);

            var iamAdmin = apps.Single(item => item.Code == "iam-admin");
            iamAdmin.CreatedAt = baseTime.AddMinutes(20);
            iamAdmin.UpdatedAt = iamAdmin.CreatedAt;

            var fileAdmin = apps.Single(item => item.Code == "file-admin");
            fileAdmin.CreatedAt = baseTime.AddMinutes(10);
            fileAdmin.UpdatedAt = fileAdmin.CreatedAt;
            fileAdmin.Description = "alpha 仅在描述中";

            db.Apps.AddRange(
                CreateSeedApp(id1, "Nova Console", "alpha-portal", "http://localhost:6001/", "Alpha 应用", baseTime.AddMinutes(5)),
                CreateSeedApp(id2, "Beta Suite", "beta-suite", "https://example.com/beta", null, baseTime.AddMinutes(5)),
                CreateSeedApp(id3, "Gamma Tool", "gamma-alpha", "http://localhost:6003/", "描述", baseTime.AddMinutes(1)));
            await db.SaveChangesAsync();
        });

        // 默认分页：page=1、pageSize=20，稳定排序 createdAt desc、id asc。
        using (var response = await SendJsonAsync(client, HttpMethod.Get, AppsPath, adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "默认应用列表", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "默认应用列表", body);
            Assert.Equal(5, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());

            var items = RequireItemsArray(data, "默认应用列表", body);
            Assert.Equal(5, items.GetArrayLength());
            Assert.Equal(
                new[] { "iam-admin", "file-admin", "alpha-portal", "beta-suite", "gamma-alpha" },
                ReadAppCodes(items, "默认应用列表"));
        }

        // 自定义分页：page=2、pageSize=2。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?page=2&pageSize=2",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "自定义分页", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "自定义分页", body);
            Assert.Equal(5, data.GetProperty("total").GetInt32());
            Assert.Equal(2, data.GetProperty("page").GetInt32());
            Assert.Equal(2, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "自定义分页", body);
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(
                new[] { "alpha-portal", "beta-suite" },
                ReadAppCodes(items, "自定义分页"));
        }

        // pageSize 边界：1。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?page=1&pageSize=1",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "pageSize=1", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "pageSize=1", body);
            Assert.Equal(5, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(1, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "pageSize=1", body);
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(new[] { "iam-admin" }, ReadAppCodes(items, "pageSize=1"));
        }

        // pageSize 边界：100。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?page=1&pageSize=100",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "pageSize=100", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "pageSize=100", body);
            Assert.Equal(5, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(100, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "pageSize=100", body);
            Assert.Equal(5, items.GetArrayLength());
        }

        // keyword：按编码包含匹配，大小写不敏感；不匹配 description。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?keyword=ALPHA",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "keyword=ALPHA", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "keyword=ALPHA", body);
            Assert.Equal(2, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());
            var items = RequireItemsArray(data, "keyword=ALPHA", body);
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(
                new[] { "alpha-portal", "gamma-alpha" },
                ReadAppCodes(items, "keyword=ALPHA"));
        }

        // keyword：按名称包含匹配，大小写不敏感。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?keyword=NOVA",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "keyword=NOVA", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "keyword=NOVA", body);
            Assert.Equal(1, data.GetProperty("total").GetInt32());
            var items = RequireItemsArray(data, "keyword=NOVA", body);
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(new[] { "alpha-portal" }, ReadAppCodes(items, "keyword=NOVA"));
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?keyword=no-such-app-xyz",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "keyword 无匹配", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "keyword 无匹配", body);
            Assert.Equal(0, data.GetProperty("total").GetInt32());
            Assert.Equal(0, RequireItemsArray(data, "keyword 无匹配", body).GetArrayLength());
        }

        // POST 创建应用。
        var createdId = Guid.Empty;
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   AppsPath,
                   adminAccessToken,
                   new
                   {
                       name = "Created Console",
                       code = "created-app",
                       url = "https://example.com/app",
                       description = "新建应用"
                   }))
        {
            var created = await AssertAppResponseAsync(response, "创建应用", adminAccessToken);
            Assert.NotEqual(Guid.Empty, created.Id);
            Assert.Equal("Created Console", created.Name);
            Assert.Equal("created-app", created.Code);
            Assert.Equal("https://example.com/app", created.Url);
            Assert.Equal("新建应用", created.Description);
            createdId = created.Id;
        }

        var createdEntity = await RequireAppAsync(host, createdId);
        Assert.Equal("Created Console", createdEntity.Name);
        Assert.Equal("created-app", createdEntity.Code);
        Assert.Equal("https://example.com/app", createdEntity.Url);
        Assert.Equal("新建应用", createdEntity.Description);

        // GET /api/apps/{id}。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "/" + createdId,
                   adminAccessToken))
        {
            var fetched = await AssertAppResponseAsync(response, "应用详情", adminAccessToken);
            Assert.Equal(createdId, fetched.Id);
            Assert.Equal("Created Console", fetched.Name);
            Assert.Equal("created-app", fetched.Code);
            Assert.Equal("https://example.com/app", fetched.Url);
            Assert.Equal("新建应用", fetched.Description);
        }

        // PUT 更新 name/url/description（code 保持不可变口径：提交同一编码）。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   AppsPath + "/" + createdId,
                   adminAccessToken,
                   new
                   {
                       name = "Updated Console",
                       code = "created-app",
                       url = "https://example.com/updated",
                       description = "更新后的应用"
                   }))
        {
            var updated = await AssertAppResponseAsync(response, "更新应用", adminAccessToken);
            Assert.Equal(createdId, updated.Id);
            Assert.Equal("Updated Console", updated.Name);
            Assert.Equal("created-app", updated.Code);
            Assert.Equal("https://example.com/updated", updated.Url);
            Assert.Equal("更新后的应用", updated.Description);
            Assert.True(
                ParseIsoTimestamp(updated.UpdatedAt, "更新应用 updatedAt")
                    >= ParseIsoTimestamp(updated.CreatedAt, "更新应用 createdAt"),
                "更新应用后 updatedAt 不得早于 createdAt");
        }

        var updatedEntity = await RequireAppAsync(host, createdId);
        Assert.Equal("Updated Console", updatedEntity.Name);
        Assert.Equal("created-app", updatedEntity.Code);
        Assert.Equal("https://example.com/updated", updatedEntity.Url);
        Assert.Equal("更新后的应用", updatedEntity.Description);
        Assert.Equal(createdEntity.CreatedAt, updatedEntity.CreatedAt);

        // PUT 清空 description（可空字段）。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   AppsPath + "/" + createdId,
                   adminAccessToken,
                   new
                   {
                       name = "Updated Console",
                       code = "created-app",
                       url = "https://example.com/updated",
                       description = (string?)null
                   }))
        {
            var cleared = await AssertAppResponseAsync(response, "清空应用描述", adminAccessToken);
            Assert.Equal(createdId, cleared.Id);
            Assert.Null(cleared.Description);
        }

        var clearedEntity = await RequireAppAsync(host, createdId);
        Assert.Null(clearedEntity.Description);

        // DELETE 删除应用；删除后 GET 返回 404。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   AppsPath + "/" + createdId,
                   adminAccessToken))
        {
            await AssertEmptySuccessResponseAsync(response, "删除应用", adminAccessToken);
        }

        Assert.Null(await FindAppAsync(host, createdId));
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "/" + createdId,
                   adminAccessToken))
        {
            await AssertNotFoundAsync(response, "删除后查看应用", adminAccessToken);
        }
    }

    [Fact]
    public async Task Apps_InvalidInputDuplicateOrMissing_ReturnsFieldErrorsConflictOrNotFoundWithoutPartialWrites()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        var initialApps = await host.QueryAsync(db => db.Apps.AsNoTracking().ToListAsync());
        Assert.Equal(2, initialApps.Count);
        var baselineCount = initialApps.Count;

        const string baselineName = "Dup App";
        const string baselineCode = "dup-app";
        const string baselineUrl = "https://example.com/dup";
        const string baselineDescription = "基准应用";
        var validUrl = "https://example.com/app";
        var longName = new string('n', 65);
        var longCode = new string('c', 33);
        var longUrl = "https://example.com/" + new string('u', 500);
        var longDescription = new string('d', 257);

        var invalidCreates = new (string Label, Dictionary<string, object?> Payload, string[] ExpectedFields)[]
        {
            ("名称为空", CreateAppPayload(name: string.Empty, code: "invalid-name-empty", url: validUrl), new[] { "name" }),
            ("名称全空白", CreateAppPayload(name: "   ", code: "invalid-name-space", url: validUrl), new[] { "name" }),
            ("名称过长", CreateAppPayload(name: longName, code: "invalid-name-long", url: validUrl), new[] { "name" }),
            ("缺少名称", CreateAppPayload(name: null, code: "missing-name", url: validUrl), new[] { "name" }),
            ("编码过短", CreateAppPayload(name: "Invalid Code Short", code: "a", url: validUrl), new[] { "code" }),
            ("编码过长", CreateAppPayload(name: "Invalid Code Long", code: longCode, url: validUrl), new[] { "code" }),
            ("编码以连字符开头", CreateAppPayload(name: "Invalid Code Hyphen", code: "-abc", url: validUrl), new[] { "code" }),
            ("编码以点开头", CreateAppPayload(name: "Invalid Code Dot", code: ".abc", url: validUrl), new[] { "code" }),
            ("编码包含空格", CreateAppPayload(name: "Invalid Code Space", code: "bad code", url: validUrl), new[] { "code" }),
            ("编码包含非法字符", CreateAppPayload(name: "Invalid Code Char", code: "bad@code", url: validUrl), new[] { "code" }),
            ("编码为空", CreateAppPayload(name: "Invalid Code Empty", code: string.Empty, url: validUrl), new[] { "code" }),
            ("缺少编码", CreateAppPayload(name: "Missing Code", code: null, url: validUrl), new[] { "code" }),
            ("地址为相对路径", CreateAppPayload(name: "Invalid Url Relative", code: "invalid-url-relative", url: "/relative/path"), new[] { "url" }),
            ("地址非 http/https", CreateAppPayload(name: "Invalid Url Scheme", code: "invalid-url-scheme", url: "ftp://example.com/app"), new[] { "url" }),
            ("地址过长", CreateAppPayload(name: "Invalid Url Long", code: "invalid-url-long", url: longUrl), new[] { "url" }),
            ("地址含 userinfo", CreateAppPayload(name: "Invalid Url UserInfo", code: "invalid-url-userinfo", url: "http://user:pass@example.com/app"), new[] { "url" }),
            ("地址为空", CreateAppPayload(name: "Invalid Url Empty", code: "invalid-url-empty", url: string.Empty), new[] { "url" }),
            ("缺少地址", CreateAppPayload(name: "Missing Url", code: "missing-url", url: null), new[] { "url" }),
            ("描述过长", CreateAppPayload(name: "Invalid Description Long", code: "invalid-desc-long", url: validUrl, description: longDescription), new[] { "description" }),
            ("缺少全部必填字段", CreateAppPayload(name: null, code: null, url: null), new[] { "name", "code", "url" })
        };

        foreach (var invalid in invalidCreates)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Post,
                AppsPath,
                adminAccessToken,
                invalid.Payload);
            await AssertValidationErrorAsync(
                response,
                invalid.Label,
                invalid.ExpectedFields,
                adminAccessToken);
        }

        // 失败创建不产生部分写入。
        var appsAfterInvalidCreates = await host.QueryAsync(db => db.Apps.AsNoTracking().ToListAsync());
        Assert.Equal(baselineCount, appsAfterInvalidCreates.Count);
        AssertAppsUnchanged(initialApps, appsAfterInvalidCreates, "非法创建后");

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
                AppsPath + invalidQuery.Query,
                adminAccessToken);
            await AssertValidationErrorAsync(
                response,
                invalidQuery.Label,
                invalidQuery.ExpectedFields,
                adminAccessToken);
        }

        // 创建有效基准应用，用于重复编码与非法更新断言。
        var dupId = Guid.Empty;
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   AppsPath,
                   adminAccessToken,
                   new
                   {
                       name = baselineName,
                       code = baselineCode,
                       url = baselineUrl,
                       description = baselineDescription
                   }))
        {
            var created = await AssertAppResponseAsync(response, "创建重复测试基准应用", adminAccessToken);
            Assert.Equal(baselineName, created.Name);
            Assert.Equal(baselineCode, created.Code);
            Assert.Equal(baselineUrl, created.Url);
            Assert.Equal(baselineDescription, created.Description);
            dupId = created.Id;
        }

        var baselineApp = await RequireAppAsync(host, dupId);
        var countBeforeDuplicate = await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync());
        Assert.Equal(baselineCount + 1, countBeforeDuplicate);

        // 重复编码 -> 409，无新增应用。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   AppsPath,
                   adminAccessToken,
                   new
                   {
                       name = "Another Dup App",
                       code = baselineCode,
                       url = "https://example.com/another-dup",
                       description = "另一个同名编码应用"
                   }))
        {
            await AssertConflictAsync(response, "重复应用编码", adminAccessToken);
        }

        Assert.Equal(
            countBeforeDuplicate,
            await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));

        // 非法更新 -> 400，数据不变。
        var invalidUpdates = new (string Label, Dictionary<string, object?> Payload, string[] ExpectedFields)[]
        {
            ("更新名称为空", CreateAppPayload(name: string.Empty, code: baselineCode, url: baselineUrl, description: "合法描述"), new[] { "name" }),
            ("更新名称全空白", CreateAppPayload(name: "   ", code: baselineCode, url: baselineUrl, description: "合法描述"), new[] { "name" }),
            ("更新名称过长", CreateAppPayload(name: longName, code: baselineCode, url: baselineUrl, description: "合法描述"), new[] { "name" }),
            ("更新缺少名称", CreateAppPayload(name: null, code: baselineCode, url: baselineUrl, description: "合法描述"), new[] { "name" }),
            ("更新编码过短", CreateAppPayload(name: baselineName, code: "a", url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新编码过长", CreateAppPayload(name: baselineName, code: longCode, url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新编码以连字符开头", CreateAppPayload(name: baselineName, code: "-abc", url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新编码包含空格", CreateAppPayload(name: baselineName, code: "bad code", url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新编码包含非法字符", CreateAppPayload(name: baselineName, code: "bad@code", url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新编码为空", CreateAppPayload(name: baselineName, code: string.Empty, url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新缺少编码", CreateAppPayload(name: baselineName, code: null, url: baselineUrl, description: "合法描述"), new[] { "code" }),
            ("更新地址为相对路径", CreateAppPayload(name: baselineName, code: baselineCode, url: "/relative/path", description: "合法描述"), new[] { "url" }),
            ("更新地址非 http/https", CreateAppPayload(name: baselineName, code: baselineCode, url: "ftp://example.com/dup", description: "合法描述"), new[] { "url" }),
            ("更新地址过长", CreateAppPayload(name: baselineName, code: baselineCode, url: longUrl, description: "合法描述"), new[] { "url" }),
            ("更新地址含 userinfo", CreateAppPayload(name: baselineName, code: baselineCode, url: "http://user:pass@example.com/dup", description: "合法描述"), new[] { "url" }),
            ("更新地址为空", CreateAppPayload(name: baselineName, code: baselineCode, url: string.Empty, description: "合法描述"), new[] { "url" }),
            ("更新缺少地址", CreateAppPayload(name: baselineName, code: baselineCode, url: null, description: "合法描述"), new[] { "url" }),
            ("更新描述过长", CreateAppPayload(name: baselineName, code: baselineCode, url: baselineUrl, description: longDescription), new[] { "description" })
        };

        foreach (var invalidUpdate in invalidUpdates)
        {
            using var response = await SendJsonAsync(
                client,
                HttpMethod.Put,
                AppsPath + "/" + dupId,
                adminAccessToken,
                invalidUpdate.Payload);
            await AssertValidationErrorAsync(
                response,
                invalidUpdate.Label,
                invalidUpdate.ExpectedFields,
                adminAccessToken);
        }

        var unchangedApp = await RequireAppAsync(host, dupId);
        Assert.Equal(baselineApp.Name, unchangedApp.Name);
        Assert.Equal(baselineApp.Code, unchangedApp.Code);
        Assert.Equal(baselineApp.Url, unchangedApp.Url);
        Assert.Equal(baselineApp.Description, unchangedApp.Description);
        Assert.Equal(baselineApp.CreatedAt, unchangedApp.CreatedAt);
        Assert.Equal(baselineApp.UpdatedAt, unchangedApp.UpdatedAt);
        Assert.Equal(
            countBeforeDuplicate,
            await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));

        // GET/PUT/DELETE 不存在的 id -> 404，无写入。
        var missingId = Guid.NewGuid();
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "/" + missingId,
                   adminAccessToken))
        {
            await AssertNotFoundAsync(response, "不存在应用的详情", adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   AppsPath + "/" + missingId,
                   adminAccessToken,
                   new
                   {
                       name = "Missing App",
                       code = "missing-app",
                       url = "https://example.com/missing",
                       description = "不存在的应用"
                   }))
        {
            await AssertNotFoundAsync(response, "更新不存在的应用", adminAccessToken);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   AppsPath + "/" + missingId,
                   adminAccessToken))
        {
            await AssertNotFoundAsync(response, "删除不存在的应用", adminAccessToken);
        }

        Assert.Equal(
            countBeforeDuplicate,
            await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));
        Assert.Null(await FindAppAsync(host, missingId));
        var finalBaseline = await RequireAppAsync(host, dupId);
        Assert.Equal(baselineApp.Name, finalBaseline.Name);
        Assert.Equal(baselineApp.Code, finalBaseline.Code);
        Assert.Equal(baselineApp.Url, finalBaseline.Url);
        Assert.Equal(baselineApp.Description, finalBaseline.Description);
        Assert.Equal(baselineApp.UpdatedAt, finalBaseline.UpdatedAt);
    }

    [Fact]
    public async Task Apps_RequireBearer_AllowAnyAuthenticatedUser_WithoutRoles()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var adminAccessToken = await GetAdminAccessTokenAsync(client);

        const string operatorUsername = "normal-operator";
        const string operatorPassword = "Operator123";
        var operatorId = Guid.Parse("00000000-0000-0000-0000-000000000201");
        var hasher = new PasswordHasher();
        var operatorUser = TestDataFactory.CreateUser(
            id: operatorId,
            username: operatorUsername,
            displayName: "普通操作员",
            passwordHash: hasher.Hash(operatorPassword),
            enabled: true,
            tokenVersion: 0);
        await host.ExecuteAsync(async db =>
        {
            db.Users.Add(operatorUser);
            await db.SaveChangesAsync();
        });

        // 普通用户登录并获取访问令牌；令牌中不得包含角色/管理员/权限声明。
        var operatorSession = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            operatorUsername,
            operatorPassword);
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
        var missingId = Guid.NewGuid();
        const string shouldNotCreateCode = "unauthorized-create";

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
            ("应用列表", HttpMethod.Get, AppsPath, null),
            (
                "创建应用",
                HttpMethod.Post,
                AppsPath,
                new
                {
                    name = "Unauthorized App",
                    code = shouldNotCreateCode,
                    url = "https://example.com/unauthorized",
                    description = "不应创建"
                }),
            ("应用详情", HttpMethod.Get, AppsPath + "/" + missingId, null),
            (
                "更新应用",
                HttpMethod.Put,
                AppsPath + "/" + missingId,
                new
                {
                    name = "Unauthorized Update",
                    code = "unauthorized-update",
                    url = "https://example.com/unauthorized",
                    description = "不应更新"
                }),
            ("删除应用", HttpMethod.Delete, AppsPath + "/" + missingId, null)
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
                    operatorToken,
                    adminAccessToken,
                    operatorPassword);
            }
        }

        // 未认证/非法令牌请求不得产生任何写入。
        Assert.Equal(
            2,
            await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.Apps
                .AsNoTracking()
                .CountAsync(item => item.Code == shouldNotCreateCode)));

        // 删除全部应用（iam_apps）后仍允许普通认证用户访问，证明无应用级门控。
        await host.ExecuteAsync(async db =>
        {
            var apps = await db.Apps.ToListAsync();
            db.Apps.RemoveRange(apps);
            await db.SaveChangesAsync();
        });
        Assert.Equal(0, await host.QueryAsync(db => db.Apps.AsNoTracking().CountAsync()));

        // 普通已认证用户可执行应用列表/详情与完整 CRUD。
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath,
                   operatorToken))
        {
            var body = await RequireOkBodyAsync(
                response,
                "普通用户获取应用列表",
                operatorToken,
                adminAccessToken,
                operatorPassword);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "普通用户获取应用列表", body);
            Assert.Equal(0, data.GetProperty("total").GetInt32());
            Assert.Equal(1, data.GetProperty("page").GetInt32());
            Assert.Equal(20, data.GetProperty("pageSize").GetInt32());
            Assert.Equal(
                0,
                RequireItemsArray(data, "普通用户获取应用列表", body).GetArrayLength());
        }

        const string managedName = "Operator App";
        const string managedCode = "operator-app";
        const string managedUrl = "https://example.com/operator";
        const string managedDescription = "普通用户创建";
        var managedId = Guid.Empty;

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   AppsPath,
                   operatorToken,
                   new
                   {
                       name = managedName,
                       code = managedCode,
                       url = managedUrl,
                       description = managedDescription
                   }))
        {
            var created = await AssertAppResponseAsync(
                response,
                "普通用户创建应用",
                operatorToken,
                adminAccessToken,
                operatorPassword);
            Assert.NotEqual(Guid.Empty, created.Id);
            Assert.Equal(managedName, created.Name);
            Assert.Equal(managedCode, created.Code);
            Assert.Equal(managedUrl, created.Url);
            Assert.Equal(managedDescription, created.Description);
            managedId = created.Id;
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "/" + managedId,
                   operatorToken))
        {
            var fetched = await AssertAppResponseAsync(
                response,
                "普通用户查看应用详情",
                operatorToken,
                adminAccessToken,
                operatorPassword);
            Assert.Equal(managedId, fetched.Id);
            Assert.Equal(managedName, fetched.Name);
            Assert.Equal(managedCode, fetched.Code);
            Assert.Equal(managedUrl, fetched.Url);
            Assert.Equal(managedDescription, fetched.Description);
        }

        const string updatedName = "Operator App Updated";
        const string updatedUrl = "https://example.com/operator-updated";
        const string updatedDescription = "普通用户更新";
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   AppsPath + "/" + managedId,
                   operatorToken,
                   new
                   {
                       name = updatedName,
                       code = managedCode,
                       url = updatedUrl,
                       description = updatedDescription
                   }))
        {
            var updated = await AssertAppResponseAsync(
                response,
                "普通用户更新应用",
                operatorToken,
                adminAccessToken,
                operatorPassword);
            Assert.Equal(managedId, updated.Id);
            Assert.Equal(updatedName, updated.Name);
            Assert.Equal(managedCode, updated.Code);
            Assert.Equal(updatedUrl, updated.Url);
            Assert.Equal(updatedDescription, updated.Description);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   AppsPath + "/" + managedId,
                   operatorToken))
        {
            await AssertEmptySuccessResponseAsync(
                response,
                "普通用户删除应用",
                operatorToken,
                adminAccessToken,
                operatorPassword);
        }

        Assert.Null(await FindAppAsync(host, managedId));

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "/" + managedId,
                   operatorToken))
        {
            await AssertNotFoundAsync(
                response,
                "普通用户查看已删除应用",
                operatorToken,
                adminAccessToken,
                operatorPassword);
        }
    }

    [Fact]
    public async Task Apps_Crud_DoesNotChangeOAuthClientsWhitelistOrAuthorizationFlow()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var admin = await host.QueryAsync(db => db.Users
            .AsNoTracking()
            .SingleAsync(item => item.Username == AuthFlowHelper.DefaultUsername));
        var adminSession = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);

        const string newAppUrl = "http://localhost:5998/";
        const string changedAppUrl = "http://localhost:5999/";
        const string evilRedirectUri = "http://evil.example.com/callback";

        // 变更前：OAuth 授权码 + 令牌 + userinfo 流程按配置工作。
        var baselineFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            AuthFlowHelper.DefaultRedirectUri);
        var baselineAccessToken = baselineFlow.Tokens.AccessToken;
        var baselineParsed = AuthFlowHelper.ParseJwt(baselineAccessToken);
        Assert.Equal("HS256", baselineParsed.GetHeaderString("alg"));
        Assert.Equal("at+jwt", baselineParsed.GetHeaderString("typ"));
        Assert.Contains(AuthFlowHelper.DefaultClientId, baselineParsed.GetAudiences());
        Assert.Equal(admin.Id.ToString(), baselineParsed.GetRequiredString("sub"));
        Assert.True(baselineParsed.VerifyHs256(AuthFlowHelper.TestSigningKey));
        await AssertUserInfoOkAsync(
            client,
            baselineAccessToken,
            admin.Id,
            admin.Username,
            admin.DisplayName,
            "应用变更前 userinfo");

        var codesBeforeRejects = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().CountAsync());
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            evilRedirectUri,
            "应用变更前非白名单 redirect_uri");
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            changedAppUrl,
            "应用变更前未配置 redirect_uri");
        Assert.Equal(
            codesBeforeRejects,
            await host.QueryAsync(db => db.AuthorizationCodes.AsNoTracking().CountAsync()));

        // 通过应用管理 API 修改/删除/重新创建名为 iam-admin 的应用记录并修改 URL。
        var adminAccessToken = baselineAccessToken;
        var appId = Guid.Empty;
        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Get,
                   AppsPath + "?keyword=iam-admin",
                   adminAccessToken))
        {
            var body = await RequireOkBodyAsync(response, "按编码查询 iam-admin 应用", adminAccessToken);
            using var document = JsonDocument.Parse(body);
            var data = RequireDataObject(document.RootElement, "按编码查询 iam-admin 应用", body);
            Assert.Equal(1, data.GetProperty("total").GetInt32());
            var items = RequireItemsArray(data, "按编码查询 iam-admin 应用", body);
            Assert.Equal(1, items.GetArrayLength());
            var item = items[0];
            AssertAppDto(item, "应用清单中的 iam-admin");
            Assert.Equal("iam-admin", item.GetProperty("code").GetString());
            Assert.Equal(AuthFlowHelper.DefaultRedirectUri, item.GetProperty("url").GetString());
            appId = Guid.Parse(item.GetProperty("id").GetString()!);
        }

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Put,
                   AppsPath + "/" + appId,
                   adminAccessToken,
                   new
                   {
                       name = "被应用管理修改的 iam-admin",
                       code = "iam-admin",
                       url = changedAppUrl,
                       description = "通过应用管理修改"
                   }))
        {
            var updated = await AssertAppResponseAsync(response, "修改 iam-admin 应用记录", adminAccessToken);
            Assert.Equal(appId, updated.Id);
            Assert.Equal("iam-admin", updated.Code);
            Assert.Equal(changedAppUrl, updated.Url);
        }

        var modifiedEntity = await RequireAppAsync(host, appId);
        Assert.Equal(changedAppUrl, modifiedEntity.Url);

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Delete,
                   AppsPath + "/" + appId,
                   adminAccessToken))
        {
            await AssertEmptySuccessResponseAsync(response, "删除 iam-admin 应用记录", adminAccessToken);
        }

        Assert.Null(await FindAppAsync(host, appId));
        Assert.Equal(
            0,
            await host.QueryAsync(db => db.Apps
                .AsNoTracking()
                .CountAsync(item => item.Code == "iam-admin")));

        using (var response = await SendJsonAsync(
                   client,
                   HttpMethod.Post,
                   AppsPath,
                   adminAccessToken,
                   new
                   {
                       name = "重新创建的 iam-admin",
                       code = "iam-admin",
                       url = newAppUrl,
                       description = "重新创建"
                   }))
        {
            var recreated = await AssertAppResponseAsync(response, "重新创建 iam-admin 应用记录", adminAccessToken);
            Assert.NotEqual(appId, recreated.Id);
            Assert.Equal("iam-admin", recreated.Code);
            Assert.Equal(newAppUrl, recreated.Url);
        }

        // 变更后：OAuth 授权码 + 令牌 + userinfo 流程仍按配置工作。
        var afterFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            AuthFlowHelper.DefaultRedirectUri);
        var afterAccessToken = afterFlow.Tokens.AccessToken;
        var afterParsed = AuthFlowHelper.ParseJwt(afterAccessToken);
        Assert.Equal("HS256", afterParsed.GetHeaderString("alg"));
        Assert.Equal("at+jwt", afterParsed.GetHeaderString("typ"));
        Assert.Contains(AuthFlowHelper.DefaultClientId, afterParsed.GetAudiences());
        Assert.Equal(admin.Id.ToString(), afterParsed.GetRequiredString("sub"));
        Assert.True(afterParsed.VerifyHs256(AuthFlowHelper.TestSigningKey));
        await AssertUserInfoOkAsync(
            client,
            afterAccessToken,
            admin.Id,
            admin.Username,
            admin.DisplayName,
            "应用变更后 userinfo");

        // 另一个已注册客户端仍按其配置工作。
        var fileFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            adminSession,
            AuthFlowHelper.FileAdminClientId,
            AuthFlowHelper.FileAdminRedirectUri);
        var fileParsed = AuthFlowHelper.ParseJwt(fileFlow.Tokens.AccessToken);
        Assert.Contains(AuthFlowHelper.FileAdminClientId, fileParsed.GetAudiences());
        Assert.Equal(admin.Id.ToString(), fileParsed.GetRequiredString("sub"));

        // redirect_uri 白名单仍严格按配置：应用记录 URL 不进入白名单。
        var codesBeforeAfterRejects = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().CountAsync());
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            newAppUrl,
            "应用变更后重新创建的 URL 不应进入白名单");
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            changedAppUrl,
            "应用变更后修改的 URL 不应进入白名单");
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.DefaultClientId,
            evilRedirectUri,
            "应用变更后非白名单 redirect_uri");
        await AssertAuthorizeRejectedAsync(
            client,
            adminSession,
            AuthFlowHelper.FileAdminClientId,
            AuthFlowHelper.DefaultRedirectUri,
            "应用变更后其他客户端 redirect_uri 仍非本客户端白名单");
        Assert.Equal(
            codesBeforeAfterRejects,
            await host.QueryAsync(db => db.AuthorizationCodes.AsNoTracking().CountAsync()));

        // 无 OAuth 客户端/白名单管理 API：相关不存在路由返回 404。
        var forbiddenRoutes = new (string Label, HttpMethod Method, string Path, object? Body)[]
        {
            ("查询 OAuth 客户端列表", HttpMethod.Get, "/api/oauth/clients", null),
            (
                "创建 OAuth 客户端",
                HttpMethod.Post,
                "/api/oauth/clients",
                new { clientId = "rogue", redirectUri = evilRedirectUri }),
            (
                "修改 OAuth 客户端",
                HttpMethod.Put,
                "/api/oauth/clients/iam-admin",
                new { redirectUri = evilRedirectUri }),
            ("删除 OAuth 客户端", HttpMethod.Delete, "/api/oauth/clients/iam-admin", null),
            ("查询回跳白名单", HttpMethod.Get, "/api/oauth/whitelist", null),
            (
                "修改回跳白名单",
                HttpMethod.Put,
                "/api/oauth/whitelist",
                new { clientId = "iam-admin", redirectUri = evilRedirectUri }),
            ("应用下的 OAuth 客户端管理", HttpMethod.Get, "/api/apps/oauth-clients", null)
        };

        foreach (var route in forbiddenRoutes)
        {
            using var response = await SendJsonAsync(
                client,
                route.Method,
                route.Path,
                adminAccessToken,
                route.Body);
            Assert.True(
                response.StatusCode == HttpStatusCode.NotFound,
                $"{route.Label}（{route.Method} {route.Path}）应返回 404，实际 {(int)response.StatusCode}");
        }
    }

    private static async Task<IamApp?> FindAppAsync(IamTestHost host, Guid appId)
    {
        return await host.QueryAsync(db => db.Apps
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == appId));
    }

    private static async Task<IamApp> RequireAppAsync(IamTestHost host, Guid appId)
    {
        return await host.QueryAsync(db => db.Apps
            .AsNoTracking()
            .SingleAsync(item => item.Id == appId));
    }

    private static IamApp CreateSeedApp(
        Guid id,
        string name,
        string code,
        string url,
        string? description,
        DateTime createdAt)
    {
        var app = TestDataFactory.CreateApp(
            id: id,
            name: name,
            code: code,
            url: url,
            description: description);
        app.CreatedAt = createdAt;
        app.UpdatedAt = createdAt;
        return app;
    }

    private static void AssertAppsUnchanged(
        IReadOnlyCollection<IamApp> before,
        IReadOnlyCollection<IamApp> after,
        string label)
    {
        Assert.Equal(before.Count, after.Count);
        foreach (var expected in before)
        {
            var actual = after.Single(item => item.Id == expected.Id);
            Assert.True(
                string.Equals(expected.Name, actual.Name, StringComparison.Ordinal),
                $"{label}: 应用 {expected.Id} 的 Name 不得改变");
            Assert.True(
                string.Equals(expected.Code, actual.Code, StringComparison.Ordinal),
                $"{label}: 应用 {expected.Id} 的 Code 不得改变");
            Assert.True(
                string.Equals(expected.Url, actual.Url, StringComparison.Ordinal),
                $"{label}: 应用 {expected.Id} 的 Url 不得改变");
            Assert.True(
                string.Equals(expected.Description, actual.Description, StringComparison.Ordinal),
                $"{label}: 应用 {expected.Id} 的 Description 不得改变");
            Assert.Equal(expected.CreatedAt, actual.CreatedAt);
            Assert.Equal(expected.UpdatedAt, actual.UpdatedAt);
        }
    }

    private static async Task<string> GetAdminAccessTokenAsync(HttpClient client)
    {
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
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

    private static async Task<ParsedAppResponse> AssertAppResponseAsync(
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
        var data = RequireDataObject(root, label, body);
        AssertAppDto(data, label);

        return new ParsedAppResponse
        {
            Id = Guid.Parse(data.GetProperty("id").GetString()!),
            Name = data.GetProperty("name").GetString()!,
            Code = data.GetProperty("code").GetString()!,
            Url = data.GetProperty("url").GetString()!,
            Description = data.GetProperty("description").ValueKind == JsonValueKind.Null
                ? null
                : data.GetProperty("description").GetString(),
            CreatedAt = data.GetProperty("createdAt").GetString()!,
            UpdatedAt = data.GetProperty("updatedAt").GetString()!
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

    private static async Task AssertAuthorizeRejectedAsync(
        HttpClient client,
        string sessionToken,
        string clientId,
        string redirectUri,
        string label)
    {
        var verifier = AuthFlowHelper.CreateCodeVerifier();
        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("response_type", "code"),
            new("client_id", clientId),
            new("redirect_uri", redirectUri),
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
            response.StatusCode == HttpStatusCode.BadRequest,
            $"{label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 授权错误响应必须设置 Cache-Control: no-store");
        Assert.Null(response.Headers.Location);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.True(
            root.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String
                && string.Equals(
                    errorElement.GetString(),
                    "invalid_request",
                    StringComparison.Ordinal),
            $"{label}: error 预期 invalid_request，响应体: {body}");
        Assert.True(
            root.TryGetProperty("error_description", out var descriptionElement)
                && descriptionElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(descriptionElement.GetString()),
            $"{label}: error_description 必须为非空字符串，响应体: {body}");
        Assert.False(root.TryGetProperty("code", out _), $"{label}: 拒绝响应不得包含授权码");
    }

    private static async Task AssertUserInfoOkAsync(
        HttpClient client,
        string accessToken,
        Guid expectedUserId,
        string expectedUsername,
        string expectedDisplayName,
        string label)
    {
        using var response = await AuthFlowHelper.GetUserInfoAsync(
            client,
            "Bearer " + accessToken);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: userinfo 响应必须设置 Cache-Control: no-store");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertNoSecretsInBody(
            body,
            label,
            new[] { accessToken, AuthFlowHelper.TestSigningKey });

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.Equal(expectedUserId.ToString(), root.GetProperty("sub").GetString());
        Assert.Equal(expectedUsername, root.GetProperty("username").GetString());
        Assert.Equal(expectedDisplayName, root.GetProperty("displayName").GetString());
        Assert.True(root.GetProperty("enabled").GetBoolean());
    }

    private static DateTimeOffset ParseIsoTimestamp(string value, string label)
    {
        Assert.True(
            DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed),
            $"{label}: 必须为 ISO 8601 时间字符串，实际: {value}");
        return parsed;
    }

    private static Dictionary<string, object?> CreateAppPayload(
        string? name = "Valid App",
        string? code = "valid-app",
        string? url = "https://example.com/app",
        string? description = null,
        bool includeDescription = false)
    {
        var payload = new Dictionary<string, object?>();
        if (name is not null)
        {
            payload["name"] = name;
        }

        if (code is not null)
        {
            payload["code"] = code;
        }

        if (url is not null)
        {
            payload["url"] = url;
        }

        if (includeDescription || description is not null)
        {
            payload["description"] = description;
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

    private static IReadOnlyList<string> ReadAppCodes(JsonElement items, string label)
    {
        var codes = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            AssertAppDto(item, label);
            codes.Add(item.GetProperty("code").GetString()!);
        }

        return codes;
    }

    private static void AssertAppDto(JsonElement app, string label)
    {
        Assert.True(
            app.ValueKind == JsonValueKind.Object,
            $"{label}: 应用对象必须为 JSON 对象");
        var names = app.EnumerateObject().Select(property => property.Name).ToArray();
        Assert.True(
            names.Length == AppDtoPropertyNames.Length
                && AppDtoPropertyNames.All(
                    expected => names.Contains(expected, StringComparer.Ordinal)),
            $"{label}: AppDto 字段必须精确为 [{string.Join(", ", AppDtoPropertyNames)}]，"
                + $"实际 [{string.Join(", ", names)}]");

        Assert.True(
            app.TryGetProperty("id", out var idElement)
                && idElement.ValueKind == JsonValueKind.String
                && Guid.TryParse(idElement.GetString(), out var id)
                && id != Guid.Empty,
            $"{label}: AppDto.id 必须为非空 UUID 字符串");

        Assert.True(
            app.TryGetProperty("name", out var nameElement)
                && nameElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(nameElement.GetString()),
            $"{label}: AppDto.name 必须为非空字符串");
        Assert.True(
            app.TryGetProperty("code", out var codeElement)
                && codeElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(codeElement.GetString()),
            $"{label}: AppDto.code 必须为非空字符串");
        Assert.True(
            app.TryGetProperty("url", out var urlElement)
                && urlElement.ValueKind == JsonValueKind.String
                && Uri.TryCreate(urlElement.GetString(), UriKind.Absolute, out var uri)
                && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)),
            $"{label}: AppDto.url 必须为合法绝对 http/https URL");
        Assert.True(
            app.TryGetProperty("description", out var descriptionElement)
                && (descriptionElement.ValueKind == JsonValueKind.Null
                    || descriptionElement.ValueKind == JsonValueKind.String),
            $"{label}: AppDto.description 必须为可空字符串");

        foreach (var timeField in new[] { "createdAt", "updatedAt" })
        {
            Assert.True(
                app.TryGetProperty(timeField, out var timeElement)
                    && timeElement.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(
                        timeElement.GetString(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out _),
                $"{label}: AppDto.{timeField} 必须为 ISO 8601 时间字符串");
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

    private sealed class ParsedAppResponse
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string Code { get; init; } = string.Empty;

        public string Url { get; init; } = string.Empty;

        public string? Description { get; init; }

        public string CreatedAt { get; init; } = string.Empty;

        public string UpdatedAt { get; init; } = string.Empty;
    }
}
