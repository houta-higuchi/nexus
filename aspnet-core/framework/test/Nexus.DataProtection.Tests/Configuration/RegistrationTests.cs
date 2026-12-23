using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Nexus.DataProtection.Configuration;
using Xunit;

namespace Nexus.DataProtection.Tests.Configuration;

public class RegistrationTests
{
    public RegistrationTests()
    {
    }

    [Theory]
    [InlineData("KeyDirectory")]
    [InlineData("KeyCertificate")]
    [InlineData("KeyCertificatePassword")]
    public void Missing_settings_stop_registration_without_exposing_other_values(string missing)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["KeyDirectory"] = "hidden-directory";
        builder.Configuration["KeyCertificate"] = "hidden-path";
        builder.Configuration["KeyCertificatePassword"] = "hidden-password";
        builder.Configuration[missing] = " ";
        var error = Assert.Throws<OptionsValidationException>(() => builder.AddNexusDataProtection("test"));
        Assert.Contains(missing, error.Message);
        Assert.DoesNotContain("hidden", error.ToString());
    }

    [Fact]
    public async Task Unreadable_certificate_reports_the_setting_without_the_file_contents_path_or_passwordAsync()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(directory.FullName, "hidden-path.pfx");
            await File.WriteAllTextAsync(file, "hidden-contents");
            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
            builder.Configuration["KeyDirectory"] = directory.FullName;
            builder.Configuration["Nexus:DataProtection:KeyCertificate"] = file;
            var error = Assert.Throws<OptionsValidationException>(() =>
                builder.AddNexusDataProtection("test", options => options.KeyCertificatePassword = "hidden-password"));
            Assert.Contains("Invalid KeyCertificate", error.Message);
            Assert.DoesNotContain("hidden", error.ToString());
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
