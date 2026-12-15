namespace Nexus.Iam.Seed;

/// <summary>
/// Idempotent IAM seed initialization (initial user and default applications).
/// </summary>
public interface IIamDataSeeder
{
    Task SeedAsync(CancellationToken cancellationToken = default);
}
