using Microsoft.Extensions.DependencyInjection;
using Nexus.Domain.Shared.Localization;
using Nexus.Iam.Errors;
using Nexus.TestBase.Fixtures;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Errors;

public sealed class AdminMessagesTests
{
    public AdminMessagesTests()
    {
    }

    [Fact]
    public Task Published_management_errors_have_default_Chinese_messages() =>
        ModuleFixture.RunAsync<NexusIamDomainTestsModule>(services =>
        {
            var messages = services.GetRequiredService<ErrorMessages<NexusIamDomainSharedModule>>();
            var published = new Dictionary<string, (string Code, string Text)>
            {
                [IamErrorCodes.DuplicateRecord] = ("Nexus.Iam:DuplicateRecord", "记录已存在，请检查后重试"),
                [IamErrorCodes.ConcurrencyConflict] = ("Nexus.Iam:ConcurrencyConflict", "记录已变更，请刷新后重试"),
                [UserErrorCodes.DuplicateUser] = ("Nexus.Iam:DuplicateUser", "用户名、邮箱或手机号已存在"),
                [UserErrorCodes.InvalidUser] = ("Nexus.Iam:InvalidUser", "请检查用户名、姓名、联系方式及密码格式"),
                [UserErrorCodes.LastAdministrator] = ("Nexus.Iam:LastAdministrator", "必须保留至少一名有效系统管理员"),
                [RoleErrorCodes.DuplicateRole] = ("Nexus.Iam:DuplicateRole", "角色名称已存在"),
                [RoleErrorCodes.InvalidRole] = ("Nexus.Iam:InvalidRole", "请检查角色名称和权限码"),
                [RoleErrorCodes.ProtectedRole] = ("Nexus.Iam:ProtectedRole", "系统管理员授权受保护"),
                [RegistrationErrorCodes.InvalidRegistration] = ("Nexus.Iam:InvalidRegistration", "请检查标识、名称、应用归属及地址格式"),
                [RegistrationErrorCodes.DuplicateIdentifier] = ("Nexus.Iam:DuplicateIdentifier", "标识已存在")
            };
            Assert.Equal("Nexus.Iam:Missing", IamErrorCodes.Missing);
            Assert.Equal("Nexus.Iam:InvalidRequest", IamErrorCodes.InvalidRequest);
            foreach (var (code, expected) in published)
            {
                Assert.Equal(expected.Code, code);
                Assert.Equal(expected.Text, messages.Get(code));
            }
            return Task.CompletedTask;
        });
}
