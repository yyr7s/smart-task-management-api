using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;
using SmartTaskManagement.Infrastructure.Data;
using SmartTaskManagement.Infrastructure.Data.Entities;

namespace SmartTaskManagement.API.IntegrationTests;

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<CustomWebApplicationFactory>
{
    public const string Name = "API";
}

public sealed record RegisteredUser(string AccessToken, Guid UserId, Guid TenantId, string Email);

/// <summary>
/// Base class for the API integration tests: gives every test a clean database
/// and a few helpers that drive the API the way a real client would.
/// </summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase : IAsyncLifetime
{
    protected const string DefaultPassword = "Password123!";
    protected CustomWebApplicationFactory Factory { get; }

    protected ApiTestBase(CustomWebApplicationFactory factory)
    {
        Factory = factory;
    }

    public virtual Task InitializeAsync() => Factory.ResetDatabaseAsync();

    public virtual Task DisposeAsync() => Task.CompletedTask;

    protected HttpClient CreateClient() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Registers a new user through the real API and returns its JWT.</summary>
    protected async Task<RegisteredUser> RegisterAsync(
        HttpClient client,
        string? email = null,
        string fullName = "Integration Owner",
        string workspaceName = "Integration Workspace",
        string password = DefaultPassword)
    {
        email ??= $"owner-{Guid.NewGuid():N}@example.com";

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password,
            fullName,
            workspaceName
        });

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Created, body);

        using var document = JsonDocument.Parse(body);
        var data = document.RootElement.GetProperty("data");
        var user = data.GetProperty("user");

        return new RegisteredUser(
            data.GetProperty("accessToken").GetString()!,
            user.GetProperty("id").GetGuid(),
            user.GetProperty("tenantId").GetGuid(),
            email);
    }

    protected static void UseBearer(HttpClient client, RegisteredUser user) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);

    /// <summary>Inserts an extra user into a tenant directly through EF Core (there is no invite endpoint yet).</summary>
    protected async Task<Guid> SeedUserAsync(Guid tenantId, string email, bool isActive = true, string role = "User")
    {
        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = new ApplicationUser
        {
            Email = email,
            NormalizedEmail = email.ToLowerInvariant(),
            FullName = email,
            PasswordHash = "integration-test-not-a-real-hash",
            Role = role,
            TenantId = tenantId,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        };
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return user.Id;
    }

    protected static async Task<Guid> CreateWorkItemAsync(
        HttpClient client,
        string title,
        string[]? tags = null,
        Guid? assignedToUserId = null,
        string priority = "Medium",
        int estimatedHours = 0,
        DateTime? dueDateUtc = null,
        string? description = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/workitems", new
        {
            title,
            description,
            priority,
            dueDateUtc,
            estimatedHours,
            tags = tags ?? Array.Empty<string>(),
            assignedToUserId
        });

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Created, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("data").GetGuid();
    }

    /// <summary>Reads the "data" payload of an ApiResponse&lt;T&gt; as a detached JsonElement.</summary>
    protected static async Task<JsonElement> ReadDataAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("data").Clone();
    }

    protected static async Task<JsonElement> GetWorkItemAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/v1/workitems/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadDataAsync(response);
    }

    /// <summary>
    /// Nullable properties are omitted from responses (WhenWritingNull), so "no value" can be either a
    /// missing property or an explicit JSON null.
    /// </summary>
    protected static void ShouldBeAbsentOrNull(JsonElement item, string propertyName)
    {
        if (item.TryGetProperty(propertyName, out var value))
        {
            value.ValueKind.Should().Be(JsonValueKind.Null);
        }
    }

    protected static async Task<HttpResponseMessage> ChangeStateAsync(HttpClient client, Guid id, string newState, int? actualHours = null)
    {
        return await client.PatchAsJsonAsync($"/api/v1/workitems/{id}/state", new { newState, actualHours });
    }

    protected static async Task<HttpResponseMessage> AssignAsync(HttpClient client, Guid id, Guid? assigneeUserId)
    {
        return await client.PutAsJsonAsync($"/api/v1/workitems/{id}/assignee", new { assigneeUserId });
    }

    protected static async Task<JsonElement> ReadProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expectedStatus, body);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json", body);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement.Clone();

        problem.GetProperty("status").GetInt32().Should().Be((int)expectedStatus);
        problem.GetProperty("errorCode").GetString().Should().Be(expectedErrorCode, body);
        problem.GetProperty("type").GetString().Should().NotBeNullOrWhiteSpace(body);
        problem.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace(body);
        problem.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace(body);
        problem.GetProperty("instance").GetString().Should().Be(response.RequestMessage!.RequestUri!.AbsolutePath);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace(body);
        problem.TryGetProperty("timestamp", out var timestamp).Should().BeTrue(body);
        DateTime.TryParse(timestamp.GetString(), out _).Should().BeTrue(body);

        return problem;
    }
}
