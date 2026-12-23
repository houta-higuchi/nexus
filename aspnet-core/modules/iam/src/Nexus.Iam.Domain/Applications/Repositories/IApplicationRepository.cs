namespace Nexus.Iam.Applications;

public interface IApplicationRepository
{
    Task<BusinessApplication?> FindAsync(string? code, CancellationToken ct);
    Task<List<BusinessApplication>> ListAsync(int page, CancellationToken ct);
    Task SaveAsync(BusinessApplication? current, BusinessApplication updated);
}
