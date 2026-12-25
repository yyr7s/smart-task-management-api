using FluentAssertions;
using SmartTaskManagement.Infrastructure.Authentication;
using Xunit;

namespace SmartTaskManagement.Infrastructure.IntegrationTests.Authentication;

public class PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void HashPassword_ShouldUseRandomSaltAndVerifyOriginalPassword()
    {
        var hash1 = _hasher.HashPassword("StrongPass1!");
        var hash2 = _hasher.HashPassword("StrongPass1!");

        hash1.Should().StartWith("PBKDF2-SHA256$");
        hash1.Should().NotBe(hash2);
        _hasher.VerifyPassword("StrongPass1!", hash1).Should().BeTrue();
        _hasher.VerifyPassword("StrongPass1!", hash2).Should().BeTrue();
        _hasher.VerifyPassword("WrongPass1!", hash1).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("PBKDF2-SHA256$1$AAAA$AAAA")]
    public void VerifyPassword_ShouldRejectMalformedOrWeakHashes(string malformedHash)
    {
        _hasher.VerifyPassword("StrongPass1!", malformedHash).Should().BeFalse();
    }
}
