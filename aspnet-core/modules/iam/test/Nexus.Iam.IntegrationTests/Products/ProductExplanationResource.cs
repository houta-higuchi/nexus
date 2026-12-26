using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Nexus.Application.Contracts.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductExplanationResource : IExplanationResource
{
    private readonly ProductDatabase database;
    private readonly ProductOptions options;

    public ProductExplanationResource(ProductDatabase database, ProductOptions options)
    {
        this.database = database;
        this.options = options;
    }

    public string GetApplication() => "IAM";
    public string GetResource() => "Product";
    public MethodInfo GetVisibility() => typeof(IProductAppService).GetMethod(nameof(IProductAppService.CardsAsync))!;
    public IReadOnlyList<MethodInfo> GetOperations()
    {
        return [GetVisibility(), typeof(IProductAppService).GetMethod(nameof(IProductAppService.EditAsync))!,
            typeof(IProductAppService).GetMethod(nameof(IProductAppService.CardAsync))!,
            typeof(IProductAppService).GetMethod(nameof(IProductAppService.ListAsync))!];
    }

    public Task<ExplanationRow?> ResolveAsync(Guid? tenant, Guid manager, Guid subject, string record, CancellationToken ct)
    {
        var viewer = options.Memberships(database, tenant, manager);
        var member = options.Memberships(database, tenant, subject);
        if (viewer == null || member == null) throw new HttpRequestException("Membership unavailable");
        return database.Set<Product>().Where(p => p.TenantId == tenant && p.Name == record)
            .Select(p => new ExplanationRow(p.OrganizationId, p.OwnerId, p.Level, true, p.ProjectId,
                viewer.Contains(p.ProjectId), member.Contains(p.ProjectId))).SingleOrDefaultAsync(ct);
    }
}
