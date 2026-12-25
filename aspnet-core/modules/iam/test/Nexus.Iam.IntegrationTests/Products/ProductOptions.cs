using Nexus.Iam.Errors;
using Nexus.Application.Contracts.Authorization;
using Volo.Abp;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductOptions : IPermissionOptionProvider
{
    private readonly List<(string Field, Guid Organization, PermissionOptionDto Option)> entries =
        new List<(string, Guid, PermissionOptionDto)>();

    private volatile bool available = true;

    public void Stop() => available = false;

    internal IQueryable<Guid>? Memberships(ProductDatabase db, Guid? tenant, Guid? actor) =>
        !available || tenant != null || actor == null ? null :
            db.Set<ProjectMembership>().Where(m => m.UserId == actor).Select(m => m.ProjectId);

    public ProductOptions()
    {
    }

    public void Add(string field, Guid organization, Guid code, string name) =>
        entries.Add((field, organization, new PermissionOptionDto(code, name)));

    public void Retire(Guid project) => entries.RemoveAll(x => x.Option.Code == project);

    public bool Matches(string application, string module, string resource, string field, string provider) =>
        application == "IAM" && module == "Goods" && resource == "Product" &&
        (field == "projectId" && provider == "Projects" || field == "organizationId" && provider == "Factories");

    private IEnumerable<PermissionOptionDto> Visible(Guid? tenant, Guid manager, Guid[]? organizations, string field) =>
        entries.Where(x => available && tenant == null && manager != Guid.Empty && x.Field == field &&
            (organizations == null || organizations.Contains(x.Organization))).Select(x => x.Option);

    public Task<PermissionOptionsDto> SearchAsync(Guid? tenant, Guid manager, Guid[]? organizations,
        PermissionOptionInput input, CancellationToken ct)
    {
        var offset = 0;
        if (input.Cursor != null && (!int.TryParse(input.Cursor, out offset) || offset < 0))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var items = Visible(tenant, manager, organizations, input.Field)
            .Where(o => o.Name.Contains(input.Search ?? "", StringComparison.Ordinal))
            .Skip(offset).Take(input.Limit + 1).ToArray();
        return Task.FromResult(new PermissionOptionsDto(items.Take(input.Limit).ToArray(),
            items.Length > input.Limit ? (offset + input.Limit).ToString() : null));
    }

    public Task<bool> IsActiveAsync(Guid? tenant, string field, Guid code, CancellationToken ct) =>
        Task.FromResult(tenant == null && available && entries.Any(x => x.Field == field && x.Option.Code == code));

    public Task<bool> CanAssignAsync(Guid? tenant, Guid manager, Guid[]? organizations, string field, Guid code,
        CancellationToken ct) => Task.FromResult(Visible(tenant, manager, organizations, field).Any(o => o.Code == code));
}
