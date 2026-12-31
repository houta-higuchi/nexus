using System.ComponentModel.DataAnnotations;
using Volo.Abp;
using Nexus.File.VersionGrants;
using Xunit;

namespace Nexus.File.Application.Tests.VersionGrants;

public sealed class FileSelectionInputTests
{
    public FileSelectionInputTests()
    {
    }

    [Fact]
    public void Launch_keeps_one_to_ten_distinct_file_version_pairs_in_first_seen_order()
    {
        var manual = Guid.NewGuid();
        static FileChoiceInput Fixed(Guid file, Guid version) =>
            new FileChoiceInput { FileId = file, VersionId = version, Selection = "fixed" };
        static FileSelectionInput Select(params FileChoiceInput[] items) =>
            new FileSelectionInput { RequestId = Guid.NewGuid(), Items = items };

        var v2 = Fixed(manual, Guid.NewGuid());
        var v3 = Fixed(manual, Guid.NewGuid());
        var other = Fixed(Guid.NewGuid(), v2.VersionId);
        Assert.Equal([v2], Select(v2, Fixed(manual, v2.VersionId)).Versions());
        FileChoiceInput[] ten = [v3, other, v2, .. Enumerable.Range(1, 7).Select(_ => Fixed(Guid.NewGuid(), Guid.NewGuid()))];
        Assert.Equal(ten, Select([v3, other, v3, .. ten.Skip(2), v2]).Versions());
        Assert.Equal("Nexus.File:InvalidGrantInput", Assert.Throws<VersionGrantFailure>(() => Select().Versions()).Code);
        Assert.Equal("Nexus.File:InvalidGrantInput", Assert.Throws<VersionGrantFailure>(() => Select(v2, Fixed(manual, Guid.Empty)).Versions()).Code);
        Assert.Equal("Nexus.File:InvalidGrantInput", Assert.Throws<VersionGrantFailure>(() => Select([.. ten, Fixed(manual, Guid.NewGuid())]).Versions()).Code);
    }

    [Fact]
    public void Grant_contracts_validate_scope_principal_and_purpose_without_http_binding()
    {
        static bool Valid(object input) => Validator.TryValidateObject(input, new ValidationContext(input), [], true);
        var role = Guid.NewGuid();
        WholeGrantInput Whole(string scope) => new WholeGrantInput
        {
            RoleId = role, Scope = "global", OrganizationId = null, Purpose = "qa", VersionScope = scope
        };
        Assert.True(Valid(Whole("wholeFile")));
        Assert.False(Valid(Whole("fixed")));
        Assert.False(Valid(new VersionGrantInput { RoleId = role, Scope = "organization", OrganizationId = null, Purpose = "qa" }));
        Assert.False(Valid(new VersionGrantInput { RoleId = role, Scope = "global", OrganizationId = role, Purpose = "qa" }));
        Assert.False(Valid(new VersionGrantInput { RoleId = role, Scope = "organization", OrganizationId = role, Purpose = "index" }));
        Assert.False(Valid(new ServiceGrantInput { RoleId = role, Principal = "worker", Purpose = "preview", VersionScope = "wholeFile" }));
        Assert.False(Valid(new ServiceGrantInput { RoleId = role, Principal = "online", Purpose = "qa", VersionScope = "fixed" }));
        Assert.False(Valid(new InspectGrantInput { UserId = Guid.Empty, Purpose = "qa" }));
        Assert.False(Valid(new InspectGrantInput { UserId = role, Purpose = "index" }));
    }

    [Fact]
    public void Invalid_selection_has_a_stable_business_error()
    {
        var error = Assert.ThrowsAny<BusinessException>(() =>
            new FileSelectionInput { RequestId = Guid.NewGuid(), Items = [] }.Versions());
        Assert.Equal("Nexus.File:InvalidGrantInput", error.Code);
    }
}
