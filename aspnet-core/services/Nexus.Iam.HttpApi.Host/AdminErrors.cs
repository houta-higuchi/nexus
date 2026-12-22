using System.Resources;
using Volo.Abp;

namespace Nexus.Iam.HttpApi.Host;

internal static class AdminErrors
{
    public const string DuplicateRole = "Nexus.Iam:DuplicateRole";
    public const string ProtectedRole = "Nexus.Iam:ProtectedRole";
    public const string InvalidRole = "Nexus.Iam:InvalidRole";
    public const string LastAdministrator = "Nexus.Iam:LastAdministrator";
    public const string DuplicateUser = "Nexus.Iam:DuplicateUser";
    public const string InvalidUser = "Nexus.Iam:InvalidUser";
    public const string DuplicateIdentifier = "Nexus.Iam:DuplicateIdentifier";
    public const string InvalidRegistration = "Nexus.Iam:InvalidRegistration";
    public const string DuplicateRecord = "Nexus.Iam:DuplicateRecord";
    public const string ConcurrencyConflict = "Nexus.Iam:ConcurrencyConflict";

    private static readonly ResourceManager Messages = new("Nexus.Iam.HttpApi.Host.AdminMessages", typeof(AdminErrors).Assembly);

    public static IResult Conflict(string code) => throw new BusinessException(code);

    public static IResult BadRequest(string code) => Results.BadRequest(new { code, message = Messages.GetString(code) });

    public static IResult ConflictResponse(string code) => Results.Conflict(new { code, message = Messages.GetString(code) });
}
