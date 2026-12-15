using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Validation;

public class InputValidatorTests
{
    [Fact]
    public void InputValidators_ValidateUserAppPasswordAndPagination()
    {
        // username: 3-32, ^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$
        Assert.True(InputValidators.ValidateUsername("abc").IsValid);
        Assert.True(InputValidators.ValidateUsername("A.b-c_1").IsValid);
        Assert.True(InputValidators.ValidateUsername(new string('a', 32)).IsValid);
        Assert.False(InputValidators.ValidateUsername(null).IsValid);
        Assert.False(InputValidators.ValidateUsername(string.Empty).IsValid);
        Assert.False(InputValidators.ValidateUsername("ab").IsValid);
        Assert.False(InputValidators.ValidateUsername(new string('a', 33)).IsValid);
        Assert.False(InputValidators.ValidateUsername("-abc").IsValid);
        Assert.False(InputValidators.ValidateUsername(".abc").IsValid);
        Assert.False(InputValidators.ValidateUsername("_abc").IsValid);
        Assert.False(InputValidators.ValidateUsername("abc def").IsValid);
        Assert.False(InputValidators.ValidateUsername("abc$").IsValid);
        Assert.False(InputValidators.ValidateUsername("用户abc").IsValid);

        // displayName: 1-64
        Assert.True(InputValidators.ValidateDisplayName("A").IsValid);
        Assert.True(InputValidators.ValidateDisplayName(new string('n', 64)).IsValid);
        Assert.False(InputValidators.ValidateDisplayName(null).IsValid);
        Assert.False(InputValidators.ValidateDisplayName(string.Empty).IsValid);
        Assert.False(InputValidators.ValidateDisplayName("   ").IsValid);
        Assert.False(InputValidators.ValidateDisplayName(new string('n', 65)).IsValid);

        // password: 8-128, at least one letter and one digit
        Assert.True(InputValidators.ValidatePassword("abcd1234").IsValid);
        Assert.True(InputValidators.ValidatePassword("a" + new string('1', 127)).IsValid);
        Assert.False(InputValidators.ValidatePassword("abc1234").IsValid);
        Assert.False(InputValidators.ValidatePassword("a" + new string('1', 128)).IsValid);
        Assert.False(InputValidators.ValidatePassword("abcdefgh").IsValid);
        Assert.False(InputValidators.ValidatePassword("12345678").IsValid);
        Assert.False(InputValidators.ValidatePassword(null).IsValid);
        Assert.False(InputValidators.ValidatePassword(string.Empty).IsValid);

        // user create defaults enabled to true
        var createInput = new UserCreateInput
        {
            Username = "alice",
            DisplayName = "Alice",
            Password = "abcd1234"
        };
        Assert.True(createInput.Enabled);
        Assert.True(InputValidators.ValidateUserCreate(createInput).IsValid);

        var invalidCreate = new UserCreateInput
        {
            Username = "ab",
            DisplayName = "Alice",
            Password = "abcd1234"
        };
        Assert.False(InputValidators.ValidateUserCreate(invalidCreate).IsValid);

        var weakPasswordCreate = new UserCreateInput
        {
            Username = "alice",
            DisplayName = "Alice",
            Password = "password"
        };
        Assert.False(InputValidators.ValidateUserCreate(weakPasswordCreate).IsValid);

        // app name: 1-64
        Assert.True(InputValidators.ValidateAppName("A").IsValid);
        Assert.True(InputValidators.ValidateAppName(new string('n', 64)).IsValid);
        Assert.False(InputValidators.ValidateAppName(null).IsValid);
        Assert.False(InputValidators.ValidateAppName(string.Empty).IsValid);
        Assert.False(InputValidators.ValidateAppName("   ").IsValid);
        Assert.False(InputValidators.ValidateAppName(new string('n', 65)).IsValid);

        // app code: 2-32, ^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$
        Assert.True(InputValidators.ValidateAppCode("ab").IsValid);
        Assert.True(InputValidators.ValidateAppCode("A.b-c_1").IsValid);
        Assert.True(InputValidators.ValidateAppCode(new string('c', 32)).IsValid);
        Assert.False(InputValidators.ValidateAppCode("a").IsValid);
        Assert.False(InputValidators.ValidateAppCode(new string('c', 33)).IsValid);
        Assert.False(InputValidators.ValidateAppCode("-ab").IsValid);
        Assert.False(InputValidators.ValidateAppCode(".ab").IsValid);
        Assert.False(InputValidators.ValidateAppCode("_ab").IsValid);
        Assert.False(InputValidators.ValidateAppCode("a b").IsValid);
        Assert.False(InputValidators.ValidateAppCode("a@b").IsValid);
        Assert.False(InputValidators.ValidateAppCode(null).IsValid);
        Assert.False(InputValidators.ValidateAppCode(string.Empty).IsValid);

        // app url: absolute http/https, <= 512 chars, no userinfo
        Assert.True(InputValidators.ValidateAppUrl("http://localhost:5666/").IsValid);
        Assert.True(InputValidators.ValidateAppUrl("https://example.com/path?x=1").IsValid);
        const string urlPrefix = "http://example.com/";
        var url512 = urlPrefix + new string('a', 512 - urlPrefix.Length);
        Assert.Equal(512, url512.Length);
        Assert.True(InputValidators.ValidateAppUrl(url512).IsValid);
        var url513 = url512 + "a";
        Assert.Equal(513, url513.Length);
        Assert.False(InputValidators.ValidateAppUrl(url513).IsValid);
        Assert.False(InputValidators.ValidateAppUrl("/relative").IsValid);
        Assert.False(InputValidators.ValidateAppUrl("ftp://example.com/file").IsValid);
        Assert.False(InputValidators.ValidateAppUrl("http://user:pass@localhost:5666/").IsValid);
        Assert.False(InputValidators.ValidateAppUrl("not a url").IsValid);
        Assert.False(InputValidators.ValidateAppUrl(null).IsValid);
        Assert.False(InputValidators.ValidateAppUrl(string.Empty).IsValid);

        // app description: nullable, <= 256
        Assert.True(InputValidators.ValidateAppDescription(null).IsValid);
        Assert.True(InputValidators.ValidateAppDescription(string.Empty).IsValid);
        Assert.True(InputValidators.ValidateAppDescription(new string('d', 256)).IsValid);
        Assert.False(InputValidators.ValidateAppDescription(new string('d', 257)).IsValid);

        var validApp = new AppInput
        {
            Name = "测试应用",
            Code = "test-app",
            Url = "http://localhost:5666/",
            Description = null
        };
        Assert.True(InputValidators.ValidateApp(validApp).IsValid);

        var invalidApp = new AppInput
        {
            Name = "测试应用",
            Code = "a",
            Url = "http://localhost:5666/"
        };
        Assert.False(InputValidators.ValidateApp(invalidApp).IsValid);

        // pagination and keyword
        Assert.True(InputValidators.ValidatePagination(null, null).IsValid);
        Assert.Equal((1, 20), InputValidators.NormalizePagination(null, null));
        Assert.True(InputValidators.ValidatePagination(1, 100).IsValid);
        Assert.Equal((3, 50), InputValidators.NormalizePagination(3, 50));
        Assert.False(InputValidators.ValidatePagination(0, 20).IsValid);
        Assert.False(InputValidators.ValidatePagination(-1, 20).IsValid);
        Assert.False(InputValidators.ValidatePagination(1, 0).IsValid);
        Assert.False(InputValidators.ValidatePagination(1, -5).IsValid);
        Assert.False(InputValidators.ValidatePagination(1, 101).IsValid);

        Assert.True(InputValidators.ValidateKeyword(null).IsValid);
        Assert.True(InputValidators.ValidateKeyword(string.Empty).IsValid);
        Assert.True(InputValidators.ValidateKeyword(new string('k', 64)).IsValid);
        Assert.False(InputValidators.ValidateKeyword(new string('k', 65)).IsValid);
    }
}
