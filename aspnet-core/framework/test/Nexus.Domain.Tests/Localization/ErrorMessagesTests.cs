using System.Globalization;
using Nexus.Domain.Shared.Localization;
using Xunit;

namespace Nexus.Domain.Tests.Localization;

public sealed class ErrorMessagesTests
{
    private readonly ErrorMessages<ErrorMessagesTests> messages;

    public ErrorMessagesTests()
    {
        messages = new ErrorMessages<ErrorMessagesTests>("Localization.Messages");
    }

    [Fact]
    public void A_missing_key_falls_back_to_the_code_without_disclosing_arguments()
    {
        Assert.Equal("Nexus:Unknown", messages.Get("Nexus:Unknown", "private"));
    }

    [Fact]
    public void Neutral_resource_is_formatted_when_no_translation_exists()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
            Assert.Equal("清单 最多允许 12 项", messages.Get("Nexus:Limit", "清单", 12));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void An_incomplete_argument_list_falls_back_to_the_code()
    {
        Assert.Equal("Nexus:Limit", messages.Get("Nexus:Limit", "private"));
    }
}
