using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

namespace SmartTaskManagement.API.IntegrationTests;

/// <summary>
/// Task 1 – every error path must return the same ProblemDetails envelope
/// (type / title / status / detail / instance + traceId / timestamp / errorCode extensions).
/// </summary>
public class ErrorHandlingTests : ApiTestBase
{
    public ErrorHandlingTests(CustomWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task ModelValidationFailure_ReturnsValidationProblemDetails()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = "not-an-email",
            password = "short",
            fullName = ""
        });

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        problem.GetProperty("title").GetString().Should().Be("Validation Error");
        problem.GetProperty("detail").GetString().Should().Be("One or more validation errors occurred.");
        problem.TryGetProperty("errors", out var errors).Should().BeTrue();

        var errorFields = errors.EnumerateObject().Select(p => p.Name).ToList();
        errorFields.Should().Contain(name => name.Equals("Email", StringComparison.OrdinalIgnoreCase));
        errorFields.Should().Contain(name => name.Equals("Password", StringComparison.OrdinalIgnoreCase));
        errorFields.Should().Contain(name => name.Equals("FullName", StringComparison.OrdinalIgnoreCase));

        errors.GetProperty("Email").EnumerateArray().Select(e => e.GetString()).Should().NotBeEmpty();
    }

    [Fact]
    public async Task DuplicateRegistration_ReturnsConflictProblemDetails()
    {
        var firstClient = CreateClient();
        var owner = await RegisterAsync(firstClient);

        var secondClient = CreateClient();
        var response = await secondClient.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = owner.Email.ToUpperInvariant(), // e-mail comparison must be case-insensitive
            password = DefaultPassword,
            fullName = "Duplicate Owner",
            workspaceName = "Another Workspace"
        });

        var problem = await ReadProblemAsync(response, HttpStatusCode.Conflict, "CONFLICT");
        problem.GetProperty("title").GetString().Should().Be("Conflict");
        problem.GetProperty("detail").GetString().Should().ContainEquivalentOf("already exists");
    }

    [Fact]
    public async Task LoginWithWrongPassword_ReturnsUnauthorizedProblemDetails()
    {
        var client = CreateClient();
        var owner = await RegisterAsync(client);

        var anonymousClient = CreateClient();
        var response = await anonymousClient.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = owner.Email,
            password = "WrongPassword999!"
        });

        var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        problem.GetProperty("title").GetString().Should().Be("Unauthorized");
        problem.GetProperty("detail").GetString().Should().Be("Invalid email or password.");
    }

    [Fact]
    public async Task ProtectedEndpointWithoutToken_ReturnsUnauthorizedProblemDetails()
    {
        var client = CreateClient();

        var response = await client.GetAsync("/api/v1/workitems");

        var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        problem.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ForbiddenRole_ReturnsForbiddenProblemDetails()
    {
        var ownerClient = CreateClient();
        UseBearer(ownerClient, await RegisterAsync(ownerClient));

        // The second self-registered user gets the "User" role and cannot delete work items.
        var regularUserClient = CreateClient();
        UseBearer(regularUserClient, await RegisterAsync(regularUserClient, fullName: "Regular User", workspaceName: "Regular Workspace"));

        var itemId = await CreateWorkItemAsync(ownerClient, "Protected item");
        var response = await regularUserClient.DeleteAsync($"/api/v1/workitems/{itemId}");

        var problem = await ReadProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        problem.GetProperty("title").GetString().Should().Be("Forbidden");
    }

    [Fact]
    public async Task UnknownRoute_ReturnsNotFoundProblemDetails()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));

        var response = await client.GetAsync("/api/v1/this-route-does-not-exist");

        var problem = await ReadProblemAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
        problem.GetProperty("title").GetString().Should().Be("Not Found");
    }

    [Fact]
    public async Task WrongHttpMethod_ReturnsMethodNotAllowedProblemDetails()
    {
        var client = CreateClient();

        var response = await client.PutAsJsonAsync("/api/v1/auth/register", new { email = "a@example.com" });

        var problem = await ReadProblemAsync(response, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED");
        problem.GetProperty("title").GetString().Should().Be("Method Not Allowed");
    }

    [Fact]
    public async Task UnsupportedMediaType_ReturnsProblemDetails()
    {
        var client = CreateClient();
        using var content = new StringContent("email=a@example.com", Encoding.UTF8, "text/plain");

        var response = await client.PostAsync("/api/v1/auth/login", content);

        var problem = await ReadProblemAsync(response, HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE");
        problem.GetProperty("title").GetString().Should().Be("Unsupported Media Type");
    }

    [Fact]
    public async Task BusinessRuleFailure_ReturnsProblemDetailsWithGenericErrorCode()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Draft item");

        var response = await ChangeStateAsync(client, itemId, "Completed");

        // Business-rule failures keep HTTP 400 but now use the same ProblemDetails contract.
        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR");
        problem.GetProperty("title").GetString().Should().Be("Bad Request");
        problem.GetProperty("detail").GetString().Should().Be("Cannot transition from Draft to Completed");
    }

    [Fact]
    public async Task UnhandledException_ReturnsInternalServerErrorProblemDetailsWithoutLeakingInternals()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));

        var response = await client.GetAsync("/api/v1/__test/fault/unhandled");

        var problem = await ReadProblemAsync(response, HttpStatusCode.InternalServerError, "INTERNAL_SERVER_ERROR");
        problem.GetProperty("title").GetString().Should().Be("Internal Server Error");
        problem.GetProperty("detail").GetString()
            .Should().Be("An unexpected error occurred. Please contact support with the traceId.");
        problem.GetProperty("detail").GetString().Should().NotContain("Simulated unexpected failure");
    }

    [Fact]
    public async Task DbUpdateConcurrencyException_ReturnsConflictProblemDetails()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));

        var response = await client.GetAsync("/api/v1/__test/fault/concurrency");

        var problem = await ReadProblemAsync(response, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        problem.GetProperty("title").GetString().Should().Be("Conflict");
        problem.GetProperty("detail").GetString().Should().Contain("modified by another request");
    }
}
