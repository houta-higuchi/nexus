using Nexus.Iam.Constants;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class LoginFailureMessageTests
{
    [Fact]
    public void LoginFailureMessage_IsGenericAndNonSensitive()
    {
        var reasons = new[]
        {
            LoginFailureReason.UserNotFound,
            LoginFailureReason.WrongPassword,
            LoginFailureReason.UserDisabled,
            LoginFailureReason.UserDeleted
        };

        var messages = reasons
            .Select(LoginFailureMessages.GetMessage)
            .ToArray();

        Assert.All(messages, message =>
        {
            Assert.False(string.IsNullOrWhiteSpace(message));
            Assert.Equal(messages[0], message);
            Assert.Equal("用户名或密码错误", message);
            Assert.Equal(IamDomainConstants.GenericLoginFailureMessage, message);
            Assert.Equal(LoginFailureMessages.GenericMessage, message);
        });

        var forbiddenFragments = new[]
        {
            "不存在", "禁用", "删除", "未找到", "不存在用户",
            "disabled", "deleted", "not found", "does not exist",
            "pbkdf2-sha256", "Admin@123456", "SecretPass123"
        };

        foreach (var message in messages)
        {
            foreach (var fragment in forbiddenFragments)
            {
                Assert.DoesNotContain(fragment, message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
