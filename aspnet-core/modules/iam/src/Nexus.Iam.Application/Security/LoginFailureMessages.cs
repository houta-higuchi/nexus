using Nexus.Iam.Constants;

namespace Nexus.Iam.Security;

public enum LoginFailureReason
{
    UserNotFound,
    WrongPassword,
    UserDisabled,
    UserDeleted
}

public static class LoginFailureMessages
{
    public const string GenericMessage = IamDomainConstants.GenericLoginFailureMessage;

    public static string GetMessage(LoginFailureReason reason)
    {
        return GenericMessage;
    }

    public static string GetMessage()
    {
        return GenericMessage;
    }
}
