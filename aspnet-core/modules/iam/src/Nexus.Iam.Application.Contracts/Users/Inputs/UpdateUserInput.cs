using System.Text.Json.Serialization;

namespace Nexus.Iam.Users;

public sealed class UpdateUserInput
{
    private readonly Dictionary<string, string?> fields = new Dictionary<string, string?>();

    [JsonConstructor]
    public UpdateUserInput()
    {
    }

    public UpdateUserInput(string? userName, string? name, string? email, string? phoneNumber)
    {
        UserName = userName;
        Name = name;
        Email = email;
        PhoneNumber = phoneNumber;
    }

    public string? UserName
    {
        get { return fields.GetValueOrDefault("userName"); }
        init { fields["userName"] = value; }
    }

    public string? Name
    {
        get { return fields.GetValueOrDefault("name"); }
        init { fields["name"] = value; }
    }

    public string? Email
    {
        get { return fields.GetValueOrDefault("email"); }
        init { fields["email"] = value; }
    }

    [Volo.Abp.Auditing.DisableAuditing]
    public string? PhoneNumber
    {
        get { return fields.GetValueOrDefault("phoneNumber"); }
        init { fields["phoneNumber"] = value; }
    }

    public IReadOnlySet<string> SubmittedFields() => fields.Keys.ToHashSet(StringComparer.Ordinal);
}
