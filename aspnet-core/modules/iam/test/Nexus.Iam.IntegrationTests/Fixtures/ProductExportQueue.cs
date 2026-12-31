using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Manifests;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Authorization;
using Nexus.Iam.Authorization;
using Nexus.Iam.IntegrationTests.Products;
using Nexus.Iam.IntegrationTests.Tasks;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class ProductExportQueue : IDisposable
{
    private const string Operation = "IAM.Product.Generate";
    private readonly AdminFixture iam;
    private readonly HttpClient authority;
    private readonly TaskAuthorization submit;
    private readonly TaskAuthorization worker;
    private readonly Dictionary<Guid, (string Proof, string[] Fields, Guid? Organization)> jobs = new Dictionary<Guid, (string, string[], Guid?)>();

    private ProductExportQueue(AdminFixture iam, string source, string executor)
    {
        this.iam = iam;
        authority = iam.Api();
        authority.BaseAddress = new Uri("https://iam.example.org/");
        submit = new TaskAuthorization(authority, source, "IAM", Operation, Operation, "r2");
        worker = new TaskAuthorization(authority, executor, "IAM", Operation, Operation, "r2");
    }

    public static async Task<ProductExportQueue> StartAsync(ProductFixture shop)
    {
        var source = TaskIdentityTests.Executor(shop.Authority, "submit", "service", Operation);
        var executor = TaskIdentityTests.Executor(shop.Authority, "worker", "task", Operation);
        await shop.StartAsync();
        using var publisher = ManifestTests.Publisher(shop.Authority, "jobs", "Jobs", "IAM");
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"r1",
             "features":[{"code":"Jobs.Export","name":"生成报告"}],"resources":[],
             "apis":[{"code":"IAM.Product.Generate","name":"后台导出商品","operation":"IAM.Product.Generate",
                "entryKind":"task","mode":"feature","subjects":["user"],"enabled":true,"uses":[],
                "linkedFeatures":"Jobs.Export","routes":[]}]}
            """);
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Jobs/manifest", manifest))
            .EnsureSuccessStatusCode();
        await shop.GrantAsync("Reader", new(), "Jobs.Export");
        return new ProductExportQueue(shop.Authority, source, executor);
    }

    public async Task<Guid> SubmitAsync(string[] fields, Guid? organization = null, CancellationToken ct = default)
    {
        using var reader = (await iam.LoginAsync()).Api;
        var id = Guid.NewGuid();
        var proof = await submit.SubmitAsync(id, reader.DefaultRequestHeaders.Authorization!.Parameter!, ct);
        jobs.Add(id, (proof, [.. fields], organization));
        return id;
    }

    public Task RunAsync(Guid id, Func<Task>? afterAuthorization = null, CancellationToken ct = default)
    {
        var job = jobs[id];
        return worker.RunUserAsync(id, job.Proof, async () =>
        {
            await using var scope = iam.Routes().ServiceProvider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, worker.Current!.Actor.ToString("D"))], "task"));
            using var user = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false);
            var access = services.GetRequiredService<IAdminOperationAccess>();
            var repository = services.GetRequiredService<ProductRepository>();
            var action = typeof(ProductController).GetMethod(nameof(ProductController.ExportAsync))!;
            var (file, coverage) = await access.ExecuteEndpointAsync(action, null, ct, async () =>
            {
                if (afterAuthorization != null) await afterAuthorization();
                return await repository.ExportAsync(job.Fields, false, ct, capture: true);
            }, job.Organization);
            await unit.CompleteAsync(ct);
            services.GetRequiredService<ProductExports>().Save(id, worker.Current.Actor, file, coverage!);
        }, ct);
    }

    public void Dispose() => authority.Dispose();
}
