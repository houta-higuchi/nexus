using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Nexus.HttpApi.Authorization;
using Nexus.Application.Authorization;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Gateway;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Iam.IntegrationTests.Products;
using Nexus.Integration.TestBase.Fixtures;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class ProductFixture : IAsyncDisposable
{
    private readonly MemoryCache cardCache = new MemoryCache(new MemoryCacheOptions { TrackStatistics = true, SizeLimit = 128 });
    private Product? preloaded;
    private readonly SavePause pause = new SavePause();
    private readonly TestEnvironment database = new TestEnvironment();
    private readonly TestEnvironment hosts = new TestEnvironment();
    private readonly AdminFixture iam = new AdminFixture();
    private HttpClient admin = null!;
    private HttpClient gateway = null!;
    private string connection = "";
    private readonly ProductOptions options = new ProductOptions();
    private readonly Guid production = Guid.NewGuid();
    private readonly Guid supply = Guid.NewGuid();
    private Guid first;
    private Guid second;
    private Guid reader;
    private readonly Dictionary<string, Guid> roles = new Dictionary<string, Guid>();

    private readonly SyntheticIndex index;

    public ProductFixture()
    {
        index = new SyntheticIndex(cardCache);
    }

    public AdminFixture Authority { get { return iam; } }
    public SyntheticIndex Index { get { return index; } }

    public async Task<HttpClient> LoginAsync(string userName, string password) => (await iam.LoginAsync(userName, password)).Api;

    public HttpClient Admin { get { return admin; } }
    public string Features(string role) => $"/api/iam/roles/{roles[role]}/features/IAM";
    public HttpClient Gateway { get { return gateway; } }
    public void StopMembershipProvider() => options.Stop();

    public async Task ChangeProjectsAsync(string? name, int additional = 0)
    {
        await using var db = new ProductDatabase(new DbContextOptionsBuilder<ProductDatabase>().UseNpgsql(connection).Options);
        await db.Set<ProjectMembership>().Where(m => m.UserId == reader).ExecuteDeleteAsync();
        if (name != null) db.Add(new ProjectMembership(reader, name == "生产一" ? production : supply));
        for (var i = 0; i < additional; i++) db.Add(new ProjectMembership(reader, Guid.NewGuid()));
        await db.SaveChangesAsync();
    }

    public void DisableProject(Guid project) => options.Retire(project);
    public Guid First { get { return first; } }
    public Guid Second { get { return second; } }

    private void Configure(IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ProductController).Assembly);
        services.AddSingleton(cardCache);
        services.AddSingleton(index);
        services.AddScoped(_ =>
        {
            var db = new ProductDatabase(new DbContextOptionsBuilder<ProductDatabase>()
                .UseNpgsql(connection).AddInterceptors(pause).Options);
            if (preloaded != null) db.Attach(preloaded);
            return db;
        });
        services.AddSingleton(options);
        services.AddSingleton<Nexus.Application.Contracts.Authorization.IPermissionOptionProvider>(options);
        services.AddSingleton<ProductExports>();
        services.AddScoped<ProductRepository>();
        services.AddScoped<Nexus.Application.Contracts.Authorization.IExplanationResource, ProductExplanationResource>();
        services.AddScoped<ProductService>();
        services.AddSingleton(new MandatoryExecutor("IAM", "Goods", "Product", "Clearance",
            ["Read", "Create", "Edit", "Transfer", "Delete", "Export"], (_, level) => level >= 0));
    }

    private Product[] seeded = [];
    private JsonNode manifestSample = null!;
    public Product[] Seeded { get { return seeded; } }
    public JsonNode ManifestSample { get { return manifestSample.DeepClone(); } }

    public async Task StartAsync(string? gatewayCredential = null, bool readOnlyCards = false)
    {
        await database.StartPostgreSqlAsync();
        connection = database.Settings["ConnectionStrings:Default"]!;
        var cache = await database.StartRedisAsync();
        iam.Settings["ConnectionStrings:AuthorizationRedis"] = cache.GetConnectionString();
        (gateway, _) = await FeatureGrantTests.StartAsync(iam, hosts, Configure, gatewayCredential);
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        admin = (await iam.LoginAsync("admin", iam.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        reader = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();

        const string orgs = "/api/iam/organizations";
        foreach (var name in new[] { "一厂", "二厂" })
            (await admin.PostAsJsonAsync(orgs, new { name, kind = "工厂" })).EnsureSuccessStatusCode();
        var nodes = (await admin.GetFromJsonAsync<JsonElement>(orgs)).GetProperty("items").EnumerateArray().ToArray();
        Guid Org(string name) => nodes.Single(n => n.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        first = Org("一厂");
        second = Org("二厂");
        (await admin.PostAsJsonAsync(orgs, new { name = "一车间", kind = "车间", parentId = first }))
            .EnsureSuccessStatusCode();
        nodes = (await admin.GetFromJsonAsync<JsonElement>(orgs)).GetProperty("items").EnumerateArray().ToArray();
        var workshop = Org("一车间");
        var member = $"{orgs}/members/{reader}";
        (await admin.PutAsJsonAsync(member, new { primaryId = first, organizationIds = new[] { first, second }, version = 0 }))
            .EnsureSuccessStatusCode();
        const string path = "/api/iam/roles";
        foreach (var name in new[] { "主管", "员工" })
            (await admin.PostAsJsonAsync(path, new { name, permissions = Array.Empty<string>() })).EnsureSuccessStatusCode();
        foreach (var role in (await admin.GetFromJsonAsync<JsonElement[]>(path))!)
            roles.Add(role.GetProperty("name").GetString()!, role.GetProperty("id").GetGuid());
        foreach (var (organizationId, role) in new[] { (first, "主管"), (second, "员工") })
            (await admin.PostAsJsonAsync(member + "/roles",
                new { organizationId, roleId = roles[role], version = 1, reason = "工厂任职" })).EnsureSuccessStatusCode();

        await using var db = new ProductDatabase(new DbContextOptionsBuilder<ProductDatabase>().UseNpgsql(connection).Options);
        await db.Database.EnsureCreatedAsync();
        options.Add("organizationId", first, first, "一厂");
        options.Add("organizationId", second, second, "二厂");
        options.Add("projectId", first, production, "生产一");
        options.Add("projectId", second, supply, "生产二");
        var other = Guid.NewGuid();
        seeded = [new Product("A", first, other, 1, costAmount: 3000m, customerPhone: "13812345678", level: 2, projectId: production),
            new Product("B", second, other, 2, costAmount: 4200m, customerPhone: "13912346789", projectId: production),
            new Product("C", second, reader, 4), new Product("D", first, reader, 8),
            new Product("E", second, reader, 16, Guid.NewGuid()), new Product("F", workshop, other, 32, projectId: supply)];
        db.AddRange(seeded);
        db.AddRange(new ProductPart(1, "A", "螺母"), new ProductPart(2, "B", "螺栓"),
            new ProductPart(3, "missing", "孤立"), new ProductPart(4, "E", "外租户主项"),
            new ProductPart(5, "A", "外租户子项", Guid.NewGuid()));
        db.AddRange(new OrderingCustomer(1, "C1", "客户甲", "一厂路", first, other, null),
            new OrderingCustomer(2, "C2", "客户乙", "二厂路", second, other, null),
            new OrderingCustomer(3, "C3", "外租户客户", "三厂路", first, other, Guid.NewGuid()));
        db.Add(new ProductOrder("HiddenOrder", 1, second, other, null));
        await db.SaveChangesAsync();
        var manifest = PermissionManifest.Discover(iam.Routes(), "/api/iam/products", "1.0.0", "0",
            new Dictionary<string, string> { ["Browse"] = "查看商品", ["Export"] = "导出商品", ["Inspect"] = "核对商品", ["Gate"] = "准入",
                ["Create"] = "新增商品", ["Update"] = "修改商品", ["Delete"] = "删除商品", ["Transfer"] = "转移商品" },
            db.Model.GetEntityTypes().Select(e => (e.ClrType, e.GetProperties().Select(p => p.Name))));
        var published = JsonNode.Parse(manifest.GetRawText())!;
        published["providers"] = new JsonArray("Projects", "Factories");
        var product = published["resources"]!.AsArray().Single(r => r!["code"]!.ToString() == "Product")!;
        published["variables"] = new JsonArray("currentUser", "assignment");
        product["organizationField"] = "organizationId";
        product["relations"] = new JsonArray("projectMember");
        var fields = product["fields"]!.AsArray();
        fields.Single(f => f!["code"]!.ToString() == "projectId")!["provider"] = "Projects";
        fields.Single(f => f!["code"]!.ToString() == "organizationId")!["provider"] = "Factories";
        published["executors"] = new JsonArray("Clearance");
        if (readOnlyCards)
        {
            // The 1.0 portable reader accepts only an explicitly read-only field ceiling.
            var cards = published["apis"]!.AsArray().Single(api => api!["code"]!.ToString() == "IAM.Product.Cards")!;
            cards["uses"]![0]!["fieldCeiling"]!["costAmount"]!["permissions"] = new JsonArray();
        }
        manifestSample = published;
        using var publisher = ManifestTests.Publisher(iam, "release", "Goods", "IAM");
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Goods/manifest", published))
            .EnsureSuccessStatusCode();
    }

    public long CardCacheHits { get { return cardCache.GetCurrentStatistics()!.TotalHits; } }

    public async Task PreloadAsync(string name)
    {
        await using var db = new ProductDatabase(new DbContextOptionsBuilder<ProductDatabase>().UseNpgsql(connection).Options);
        preloaded = await db.Set<Product>().SingleAsync(p => p.Name == name);
    }

    public async Task<string> AnalystTicketAsync()
    {
        const string userName = "analyst";
        const string role = "分析员";
        var password = "New!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = role, password })).EnsureSuccessStatusCode();
        var id = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name = role, permissions = new[] { "IAM.Access" } }))
            .EnsureSuccessStatusCode();
        roles.Add(role, (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == role).GetProperty("id").GetGuid());
        (await admin.PutAsJsonAsync($"/api/iam/users/{id}/roles", new { roles = new[] { role } })).EnsureSuccessStatusCode();
        using var auth = iam.Auth();
        await iam.LoginSessionAsync(auth, userName, password);
        return await GatewayLogin.SignInAsync(gateway, auth, "iam-web");
    }

    public async Task<HttpClient> PolicyOperatorAsync()
    {
        await iam.GrantAsync("IAM.Roles", "IAM.Applications", "IAM.Users");
        const string userName = "policy-operator";
        const string role = "强制策略管理";
        var password = "New!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = "强制策略管理员", password }))
            .EnsureSuccessStatusCode();
        var id = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync("/api/iam/roles",
            new { name = role, permissions = new[] { "IAM.Access", "IAM.MandatoryPolicies" } })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/iam/users/{id}/roles", new { roles = new[] { role } })).EnsureSuccessStatusCode();
        return (await iam.LoginAsync(userName, password)).Api;
    }

    public void BeforeNextSave(Func<Task> action) => pause.Next = action;

    private sealed class SavePause : SaveChangesInterceptor
    {
        public Func<Task>? Next;

        public SavePause()
        {
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref Next, null) is { } action) await action();
            return result;
        }
    }

    public async Task RemoveMembershipsAsync()
    {
        (await admin.PutAsJsonAsync($"/api/iam/organizations/members/{reader}",
            new { version = 1, organizationIds = Array.Empty<Guid>(), primaryId = (Guid?)null }))
            .EnsureSuccessStatusCode();
    }

    public async Task GrantAsync(string role, Dictionary<string, string> scopes, params string[] features)
    {
        var path = Features(role);
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        var revision = state.GetProperty("revision").GetString();
        (await admin.PutAsJsonAsync(path, new { revision, features, scopes })).EnsureSuccessStatusCode();
    }

    public async Task<HttpClient> ReplicaAsync()
    {
        using var employee = (await iam.LoginAsync()).Api;
        return await iam.ReplicaAsync(employee, Configure);
    }

    public async Task UseAnyFeatureAsync()
    {
        const string change = "/api/iam/applications/IAM/modules/Goods/manifest/overrides/IAM.Product.Combined";
        var linkedFeatures = new { @operator = "or", children = new[] { "Browse", "Inspect", "Gate" } };
        (await admin.PutAsJsonAsync(change, new { revision = "r1", disabled = false, linkedFeatures }))
            .EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        gateway?.Dispose();
        admin?.Dispose();
        await hosts.DisposeAsync();
        await iam.DisposeAsync();
        await database.DisposeAsync();
        cardCache.Dispose();
    }
}
