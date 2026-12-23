namespace Nexus.Iam.Users;

public static class UserEmail
{
    public static string? EmailOrNull(Guid id, string email) =>
        email == EmptyEmail(id) ? null : email;

    public static string EmptyEmail(Guid id) => $"{id:N}@nexus.invalid";
}
