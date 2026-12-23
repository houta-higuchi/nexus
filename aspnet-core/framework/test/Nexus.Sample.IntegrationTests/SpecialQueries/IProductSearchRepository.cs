namespace Nexus.Sample.IntegrationTests.SpecialQueries;

public interface IProductSearchRepository
{
    Task<Guid?> FindFirstIdAsync(string pattern, CancellationToken cancellationToken = default);
}
