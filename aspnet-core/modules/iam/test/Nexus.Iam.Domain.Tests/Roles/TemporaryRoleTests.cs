using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Volo.Abp;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Roles;

public sealed class TemporaryRoleTests
{
    private readonly DateTimeOffset start = new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);
    private readonly Guid organizationId = Guid.NewGuid();
    private readonly UserMembership member = new UserMembership(Guid.NewGuid());

    public TemporaryRoleTests()
    {
        var tree = new OrganizationTree([]);
        tree.Add(organizationId, "一厂", "工厂", null);
        member.Assign(tree, [organizationId], organizationId);
    }

    private ScopedRoleAssignment Grant(DateTimeOffset? from = null, DateTimeOffset? until = null) =>
        ScopedRoleAssignment.Grant(Guid.NewGuid(), member, member.Version, organizationId,
            Guid.NewGuid(), "主管", Guid.NewGuid(), "代理", start.AddDays(-1), from, until);

    [Fact]
    public void Temporary_role_includes_start_excludes_end_and_honors_immediate_revocation()
    {
        var end = start.AddHours(1);
        var temporary = Grant(start, end);
        var permanent = Grant();
        var grants = new[] { temporary, permanent }.AsQueryable();
        ScopedRoleAssignment[] At(DateTimeOffset now) =>
            grants.Where(ScopedRoleAssignment.EffectiveAt(now)).ToArray();

        Assert.Equal([permanent], At(start.AddTicks(-1)));
        Assert.Equal([temporary, permanent], At(start));
        Assert.Equal([temporary, permanent], At(end.AddTicks(-1)));
        Assert.Equal([permanent], At(end));
        Assert.Equal([permanent], At(end.AddYears(10)));

        temporary.Revoke(Guid.NewGuid(), start.AddMinutes(1));
        Assert.Equal([permanent], At(start.AddMinutes(1)));
    }

    [Fact]
    public void A_partial_or_empty_window_cannot_become_a_permanent_assignment()
    {
        Assert.Throws<BusinessException>(() => Grant(start, start));
        Assert.Throws<BusinessException>(() => Grant(start, start.AddMinutes(-1)));
        Assert.Throws<BusinessException>(() => Grant(start, null));
        Assert.Throws<BusinessException>(() => Grant(null, start));
        Assert.Throws<BusinessException>(() => Grant(start, start.AddTicks(1)));
    }
}
