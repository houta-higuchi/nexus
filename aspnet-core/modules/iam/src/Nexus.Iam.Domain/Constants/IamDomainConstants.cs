namespace Nexus.Iam.Constants;

public static class IamDomainConstants
{
    public const string AccessTokenUse = "access";
    public const string IdTokenUse = "id";
    public const string AccessTokenType = "at+jwt";
    public const string IdTokenType = "JWT";
    public const string CodeChallengeMethodS256 = "S256";
    public const string ScopeOpenId = "openid";
    public const string ScopeProfile = "profile";
    public const string DefaultCookieName = "nexus_iam_session";
    public const string GenericLoginFailureMessage = "用户名或密码错误";
    public const string SessionInvalidMessage = "登录状态无效或已过期";
    public const string AuthorizationCodeInvalidMessage = "授权码无效或已过期";
}
