namespace Nexus.File.Files;

public interface IFileSearchRepository
{
    Task<IQueryable<Guid>> FromSourceAsync(string source);
}
