using Nexus.File.VersionGrants;
using Xunit;

namespace Nexus.File.Domain.Tests.VersionGrants;

public sealed class GrantTests
{
    public GrantTests()
    {
    }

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

    [Fact]
    public void Only_a_global_machine_assignment_can_use_an_active_index_grant()
    {
        var role = Guid.NewGuid();
        var file = Guid.NewGuid();
        var version = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var grant = new VersionGrant(Guid.NewGuid(), file, version, role, null, "index", actor, now);
        var assignment = new GrantAssignment(role, null, "machine", "source", "VersionIndex", "index", "all");
        Assert.True(grant.Allows(file, version, "index", [assignment]));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, null, "global", "source", "VersionIndex", "index", "all"));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, null, "machine", "source", "VersionQa", "qa", "all"));
        Assert.Throws<ArgumentException>(() => new GrantAssignment(role, null, "machine", "", "VersionIndex", "index", "all"));
        Assert.Throws<ArgumentException>(() => new VersionGrant(Guid.NewGuid(), file, version, role, Guid.NewGuid(), "index", actor, now));
        grant.Revoke(actor, now);
        Assert.False(grant.Allows(file, version, "index", [assignment]));
        Assert.Throws<InvalidOperationException>(() => grant.Revoke(actor, now));
    }

    [Fact]
    public void Whole_file_grant_tracks_one_file_until_revoked_without_crossing_principals()
    {
        var role = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var file = Guid.NewGuid();
        var user = new GrantAssignment(role, null, "global", "a", "VersionQa", "qa", "all");
        var grant = new VersionGrant(Guid.NewGuid(), file, null, role, null, "qa", actor, DateTime.UtcNow);
        Assert.Equal("wholeFile", grant.VersionScope);
        Assert.Equal("user", grant.Principal);
        Assert.True(grant.Allows(file, Guid.NewGuid(), "qa", [user]));
        Assert.True(grant.Allows(file, Guid.NewGuid(), "qa", [user]));
        Assert.False(grant.Allows(file, Guid.Empty, "qa", [user]));
        Assert.False(grant.Allows(Guid.NewGuid(), Guid.NewGuid(), "qa", [user]));
        var service = new VersionGrant(Guid.NewGuid(), file, null, role, null, "qa", actor, DateTime.UtcNow, "online");
        Assert.False(service.Allows(file, Guid.NewGuid(), "qa", [user]));
        grant.Revoke(actor, DateTime.UtcNow);
        Assert.False(grant.Allows(file, Guid.NewGuid(), "qa", [user]));
    }
}
