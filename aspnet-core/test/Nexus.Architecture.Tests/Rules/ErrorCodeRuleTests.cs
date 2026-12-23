using Xunit;

namespace Nexus.Architecture.Tests.Rules;

public sealed class ErrorCodeRuleTests
{
    public ErrorCodeRuleTests()
    {
    }

    [Fact]
    public void Repeated_codes_conflict_even_when_declared_in_different_groups()
    {
        Assert.Equal(["Nexus.One:Taken"], ErrorCodeRules.InvalidOrDuplicate(
            ["Nexus.One:Taken", "Nexus:Taken", "Nexus.Two:Taken", "Nexus.One:Taken"]));
    }

    [Theory]
    [InlineData("Nexus.:MissingModule")]
    [InlineData("Nexus.Other:")]
    [InlineData("Other:Unknown")]
    [InlineData("Nexus.Other:Invalid:Code")]
    public void Codes_require_a_namespace_and_a_name(string code)
    {
        Assert.Equal([code], ErrorCodeRules.InvalidOrDuplicate([code]));
    }
}
