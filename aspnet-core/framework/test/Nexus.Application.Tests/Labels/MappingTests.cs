using Xunit;

namespace Nexus.Application.Tests.Labels;

public class MappingTests
{
    public MappingTests()
    {
    }

    [Fact]
    public void Output_mapping_creates_a_new_summary_and_rejects_in_place_changes()
    {
        var mapper = new LabelMapper();
        var label = new Label(Guid.NewGuid(), "Ink");
        var summary = mapper.Map(label);
        Assert.Equal(label.Id, summary.Id);
        Assert.Equal("Ink", summary.Name);

        label.Rename("Pen");
        Assert.Throws<NotSupportedException>(() => mapper.Map(label, summary));
        Assert.Equal("Ink", summary.Name);
    }
}
