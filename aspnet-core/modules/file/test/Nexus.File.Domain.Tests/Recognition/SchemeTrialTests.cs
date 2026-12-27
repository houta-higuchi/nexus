using Nexus.File.Recognition;
using Xunit;

namespace Nexus.File.Domain.Tests.Recognition;

public sealed class SchemeTrialTests
{
    public SchemeTrialTests()
    {
    }

    [Fact]
    public void Snapshot_requires_exactly_the_original_targets_and_definition_revisions()
    {
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        var definition = new TagRecognitionDefinition("成品", [], [], [], [], null, "Single", false, "Review", null, true);
        var scheme = new FilenameScheme("样本", [new FilenameRule(id, "SN[0-9]")], new FilenameConditions([], [], []));
        var snapshot = new SchemeSnapshot(1, scheme, [new SchemeTarget(id, 2, definition)]);

        Assert.True(snapshot.MatchesTargetRevisions(new Dictionary<Guid, long> { [id] = 2 }));
        Assert.False(snapshot.MatchesTargetRevisions(new Dictionary<Guid, long> { [id] = 1 }));
        Assert.False(snapshot.MatchesTargetRevisions(new Dictionary<Guid, long> { [other] = 2 }));
        Assert.False(snapshot.MatchesTargetRevisions(new Dictionary<Guid, long> { [id] = 2, [other] = 2 }));
    }

    [Theory]
    [InlineData("SN1_SN2_BAD", "InvalidFormat", 8)]
    [InlineData("SN3_SN1_SN2", "ExcludedValue", 0)]
    [InlineData("SN1_SN4_SN2", "ExcludedValue", 4)]
    public void Ambiguity_preserves_other_rejections_and_their_offsets(string filename, string reason, int offset)
    {
        var id = Guid.NewGuid();
        var definition = new TagRecognitionDefinition("成品", [], ["sn3"], [], ["SN4"], "SN[0-9]",
            "Single", false, "Review", null, true);
        var scheme = new FilenameScheme("样本", [new FilenameRule(id, "[A-Z0-9]+")],
            new FilenameConditions([], [], []));
        var snapshot = new SchemeSnapshot(1, scheme, [new SchemeTarget(id, 1, definition)]);
        var trial = new SchemeTrial(Guid.NewGuid(), Guid.NewGuid(), snapshot, filename, 1, DateTime.UtcNow.AddDays(1));

        Assert.Equal(0, trial.CandidateCount);
        Assert.Equal(2, trial.RejectedCount);
        Assert.Single(trial.Fields, field => field.Reason == "Ambiguous");
        Assert.Equal(offset, Assert.Single(trial.Fields, field => field.Reason == reason).Offset);
        Assert.All(trial.Fields, field => Assert.Null(field.Value));
    }
}
