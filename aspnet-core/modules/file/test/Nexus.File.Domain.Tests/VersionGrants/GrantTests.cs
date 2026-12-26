using Nexus.File.VersionGrants;
using Xunit;

namespace Nexus.File.Domain.Tests.VersionGrants;

public sealed class GrantTests
{
    [Fact]
    public void Only_a_complete_assignment_can_authorize_the_requested_version()
    {
        var factory = Guid.NewGuid();
        var role = Guid.NewGuid();
        var file = Guid.NewGuid();
        var version = Guid.NewGuid();
        var grant = new VersionGrant(Guid.NewGuid(), file, version, role, factory, "qa", Guid.NewGuid(), DateTime.UtcNow);
        var match = new GrantAssignment(role, factory, "assignment", "s1", "VersionQa", "qa", "all");
        var otherRole = new GrantAssignment(Guid.NewGuid(), factory, "position", "s2", "VersionQa", "qa", "all");
        var otherFactory = new GrantAssignment(role, Guid.NewGuid(), "assignment", "s3", "VersionQa", "qa", "all");
        var global = new GrantAssignment(role, null, "global", "s4", "VersionQa", "qa", "all");
        Assert.True(grant.Allows(file, version, "qa", [match]));
        Assert.False(grant.Allows(file, version, "qa", [otherRole, otherFactory, global]));
        Assert.False(grant.Allows(file, Guid.NewGuid(), "qa", [match]));
        Assert.False(grant.Allows(Guid.NewGuid(), version, "qa", [match]));
        Assert.False(grant.Allows(file, version, "download", [match]));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, factory, "", "s", "VersionQa", "qa", "all"));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, factory, "position", "s", "VersionQa", "qa", "unknown"));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, factory, "position", "s", "VersionIndex", "qa", "all"));
    }
}
