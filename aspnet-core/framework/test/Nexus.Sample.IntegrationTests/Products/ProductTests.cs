using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Contracts.Pagination;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Sample.IntegrationTests.Fixtures;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Validation;
using Xunit;

namespace Nexus.Sample.IntegrationTests.Products;

[Collection("Catalog")]
public sealed class ProductTests
{
    private const string Products = "/api/app/product";

    public ProductTests()
    {
    }

    [Fact]
    public async Task Editor_can_create_rename_and_soft_delete_with_actor_auditAsync()
    {
        await using var environment = new TestEnvironment();
        var host = await CatalogFixture.StartAsync(environment);
        using var client = CatalogFixture.Client(host, "editor");
        var product = await CreateAsync(client, " Ink ");
        Assert.Equal("Ink", product.Name);
        Assert.NotEqual(Guid.Empty, product.Id);
        var detail = $"{Products}/{product.Id}";
        using var update = await client.PutAsJsonAsync(detail, new { name = " Pen " });
        update.EnsureSuccessStatusCode();
        Assert.Equal("Pen", (await client.GetFromJsonAsync<ProductDto>(detail))!.Name);

        // 软删除也可能刷新修改审计，在删除前单独验证更新的操作者与时间。
        DateTime modified;
        await using (var updateScope = host.Services.CreateAsyncScope())
        {
            var updated = await updateScope.ServiceProvider.GetRequiredService<IRepository<Product, Guid>>()
                .GetAsync(product.Id);
            Assert.Equal(CatalogAuthentication.EditorId, updated.CreatorId);
            Assert.Equal(CatalogAuthentication.EditorId, updated.LastModifierId);
            Assert.NotNull(updated.LastModificationTime);
            modified = updated.LastModificationTime.Value;
            Assert.InRange(updated.CreationTime, DateTime.UnixEpoch, modified);
        }
        using var delete = await client.DeleteAsync(detail);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        using var missing = await client.GetAsync(detail);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var page = await client.GetFromJsonAsync<PageResultDto<ProductDto>>(Products);
        Assert.Equal(0, page!.Total);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false);
        var repository = services.GetRequiredService<IRepository<Product, Guid>>();
        // HTTP 不暴露已删除行。仅在检查持久化审计的作用域内关闭软删除过滤器。
        using (services.GetRequiredService<IDataFilter<ISoftDelete>>().Disable())
        {
            var archived = await repository.GetAsync(product.Id);
            Assert.True(archived.IsDeleted);
            Assert.Equal(CatalogAuthentication.EditorId, archived.DeleterId);
            Assert.NotNull(archived.DeletionTime);
            Assert.True(archived.DeletionTime >= modified);
        }
        await unit.CompleteAsync();
    }

    [Fact]
    public async Task Products_are_filtered_before_count_and_ties_are_stable_across_pagesAsync()
    {
        await using var environment = new TestEnvironment();
        var host = await CatalogFixture.StartAsync(environment);
        using var client = CatalogFixture.Client(host, "editor");
        var first = await CreateAsync(client, "Ink");
        var second = await CreateAsync(client, "Ink");
        var kit = await CreateAsync(client, "Ink Kit");
        await CreateAsync(client, "Pen");
        const string query = Products + "?prefix=Ink&sorting=Name%20desc&pageSize=1&page=";
        var page1 = await client.GetFromJsonAsync<PageResultDto<ProductDto>>(query + "1");
        var page2 = await client.GetFromJsonAsync<PageResultDto<ProductDto>>(query + "2");
        var page3 = await client.GetFromJsonAsync<PageResultDto<ProductDto>>(query + "3");
        Assert.Equal(3, page1!.Total);
        Assert.Equal(kit.Id, Assert.Single(page1.Items).Id);
        var ids = new[] { first.Id, second.Id };
        Assert.Equal(ids.Min(), Assert.Single(page2!.Items).Id);
        Assert.Equal(ids.Max(), Assert.Single(page3!.Items).Id);
        using var invalid = await client.GetAsync(Products + "?sorting=CreatorId");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var zero = await client.GetAsync(Products + "?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
    }

    [Fact]
    public async Task Readers_cannot_write_and_direct_calls_also_check_permissions_and_inputAsync()
    {
        await using var environment = new TestEnvironment();
        var host = await CatalogFixture.StartAsync(environment);
        using var guest = host.GetTestClient();
        using var unauthenticated = await guest.GetAsync(Products);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        using var editor = CatalogFixture.Client(host, "editor");
        var existing = await CreateAsync(editor, "Paper");
        using var invalid = await editor.PostAsJsonAsync(Products, new { name = " " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var reader = CatalogFixture.Client(host, "reader");
        var detail = $"{Products}/{existing.Id}";
        using var create = await reader.PostAsJsonAsync(Products, new { name = "Ink" });
        using var update = await reader.PutAsJsonAsync(detail, new { name = "Pen" });
        using var delete = await reader.DeleteAsync(detail);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal("Paper", (await reader.GetFromJsonAsync<ProductDto>(detail))!.Name);

        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAppService>();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.CreateAsync(new CreateProductInput("Ink")));
        await Assert.ThrowsAsync<AbpValidationException>(() => service.CreateAsync(new CreateProductInput(" ")));
        var page = await reader.GetFromJsonAsync<PageResultDto<ProductDto>>(Products);
        Assert.Equal(1, page!.Total);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Application_tracing_preserves_rollback_after_a_flushed_writeAsync(bool enabled)
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            receiver.Configure(environment.Settings, "nexus-catalog");
            environment.Settings["Nexus:Observability:Tracing:ApplicationServices"] = enabled.ToString();
            var host = await CatalogFixture.StartAsync(environment);
            Guid id;
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                var identity = new ClaimsIdentity(
                    [new Claim(AbpClaimTypes.UserId, CatalogAuthentication.EditorId.ToString()),
                        new Claim(AbpClaimTypes.Role, "editor")], "Test");
                using var actor = services.GetRequiredService<ICurrentPrincipalAccessor>()
                    .Change(new ClaimsPrincipal(identity));
                using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
                var products = services.GetRequiredService<IProductAppService>();
                id = (await products.CreateAsync(new CreateProductInput("Paper"))).Id;
                await unit.SaveChangesAsync();
                Assert.Equal("Paper", (await products.GetAsync(id)).Name);
                await unit.RollbackAsync();
            }

            using var client = CatalogFixture.Client(host, "reader");
            using var missing = await client.GetAsync($"{Products}/{id}");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        var writes = receiver.Spans.Where(s => s.Name == "ProductAppService.CreateAsync");
        Assert.Equal(enabled ? 1 : 0, writes.Count());
    }

    private static async Task<ProductDto> CreateAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(Products, new { name });
        response.EnsureSuccessStatusCode();
        Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
        return (await response.Content.ReadFromJsonAsync<ProductDto>())!;
    }
}
