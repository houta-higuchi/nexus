namespace Nexus.Iam.OAuth;

/// <summary>
/// Atomically marks an unconsumed authorization code as consumed.
/// Returns <c>false</c> when the conditional update affected no rows.
/// </summary>
public interface IAuthorizationCodeConsumptionService
{
    Task<bool> TryConsumeAsync(
        Guid authorizationCodeId,
        DateTime consumedAt,
        CancellationToken cancellationToken = default);
}
