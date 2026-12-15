using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class PasswordHasherTests
{
    [Fact]
    public void PasswordHasher_RoundTripsPbkdf2Format_AndRejectsWrongPassword()
    {
        const string password = "Str0ngPassw0rd!";
        var hasher = new PasswordHasher();

        var first = hasher.Hash(password);
        var second = hasher.Hash(password);

        Assert.NotEqual(password, first);
        Assert.DoesNotContain(password, first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);

        var firstParts = first.Split('$');
        var secondParts = second.Split('$');
        Assert.Equal(4, firstParts.Length);
        Assert.Equal(4, secondParts.Length);
        Assert.Equal("pbkdf2-sha256", firstParts[0]);
        Assert.Equal("100000", firstParts[1]);
        Assert.Equal("100000", secondParts[1]);

        var salt = Convert.FromBase64String(firstParts[2]);
        var hash = Convert.FromBase64String(firstParts[3]);
        var secondSalt = Convert.FromBase64String(secondParts[2]);
        var secondHash = Convert.FromBase64String(secondParts[3]);

        Assert.Equal(16, salt.Length);
        Assert.Equal(32, hash.Length);
        Assert.Equal(16, secondSalt.Length);
        Assert.Equal(32, secondHash.Length);
        Assert.False(salt.SequenceEqual(secondSalt));
        Assert.False(hash.SequenceEqual(secondHash));

        Assert.True(hasher.Verify(password, first));
        Assert.True(hasher.Verify(password, second));
        Assert.False(hasher.Verify("Wr0ngPassw0rd!", first));
        Assert.False(hasher.Verify(password + "x", first));
        Assert.False(hasher.Verify(string.Empty, first));
    }
}
