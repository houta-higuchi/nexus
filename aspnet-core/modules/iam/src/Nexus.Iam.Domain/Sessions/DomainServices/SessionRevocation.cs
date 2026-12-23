namespace Nexus.Iam.Sessions;

public sealed class SessionRevocation : Volo.Abp.Domain.Services.DomainService
{
    private readonly ISessionRepository repository;
    private readonly TimeProvider time;
    private readonly OpenIddict.Abstractions.IOpenIddictAuthorizationManager grants;

    public SessionRevocation(
        ISessionRepository repository,
        TimeProvider time,
        OpenIddict.Abstractions.IOpenIddictAuthorizationManager grants)
    {
        this.repository = repository;
        this.time = time;
        this.grants = grants;
    }

    public Task<int> RevokeAfterPasswordResetAsync(Volo.Abp.Identity.IdentityUser user)
    {
        if (!user.ShouldChangePasswordOnNextLogin) throw new InvalidOperationException("Expected a temporary password.");
        return RevokeAsync(user.Id);
    }

    public async Task<int> RevokeAsync(Guid userId, Guid? onlySessionId = null, Guid? exceptSessionId = null,
        CancellationToken ct = default)
    {
        var count = await repository.EndAsync(userId, onlySessionId, exceptSessionId, time.GetUtcNow(), ct);
        if (onlySessionId == null && exceptSessionId == null)
            await grants.RevokeBySubjectAsync(userId.ToString(), ct);
        return count;
    }
}
