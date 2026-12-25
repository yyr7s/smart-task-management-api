using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Microsoft.Extensions.Options;
using SmartTaskManagement.Infrastructure.Authentication;
using SmartTaskManagement.Infrastructure.Data.Entities;
using Xunit;

namespace SmartTaskManagement.Infrastructure.IntegrationTests.Authentication;

public class JwtTokenServiceTests
{
    private static JwtSettings CreateSettings() => new()
    {
        Issuer = "SmartTaskManagement.Tests",
        Audience = "SmartTaskManagement.Tests.Clients",
        SigningKey = new string('k', 64),
        AccessTokenMinutes = 10
    };

    [Fact]
    public void CreateAccessToken_ShouldIncludeIdentityRoleAndTenantClaims()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "local@example.test",
            FullName = "Local User",
            Role = "Admin",
            TenantId = Guid.NewGuid()
        };
        var service = new JwtTokenService(Options.Create(CreateSettings()));

        var result = service.CreateAccessToken(user);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);

        token.Issuer.Should().Be("SmartTaskManagement.Tests");
        token.Audiences.Should().Contain("SmartTaskManagement.Tests.Clients");
        token.Claims.Should().Contain(c => c.Type == System.Security.Claims.ClaimTypes.NameIdentifier && c.Value == user.Id.ToString());
        token.Claims.Should().Contain(c => c.Type == System.Security.Claims.ClaimTypes.Role && c.Value == "Admin");
        token.Claims.Should().Contain(c => c.Type == "tenantId" && c.Value == user.TenantId.ToString());
        result.ExpiresAtUtc.Should().BeAfter(DateTime.UtcNow);
    }
}
