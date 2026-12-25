using System.Net;
using System.Text.Json;
using FluentAssertions;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

namespace SmartTaskManagement.API.IntegrationTests;

/// <summary>
/// The API reference surface: Swashbuckle still produces the OpenAPI document and Scalar renders it
/// from the same URL. Both must be reachable without authentication in Development.
/// </summary>
public class ScalarAndOpenApiTests : ApiTestBase
{
    public ScalarAndOpenApiTests(CustomWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task OpenApiDocument_IsPublic_AndDescribesTheRealEndpoints()
    {
        var client = CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        root.GetProperty("openapi").GetString().Should().StartWith("3.");
        root.GetProperty("info").GetProperty("title").GetString().Should().Be("Smart Task Management API");

        var paths = root.GetProperty("paths");
        var workItems = paths.GetProperty("/api/v1/WorkItems");
        workItems.TryGetProperty("get", out _).Should().BeTrue();
        workItems.TryGetProperty("post", out _).Should().BeTrue();
        paths.GetProperty("/api/v1/WorkItems/{id}/state").TryGetProperty("patch", out _).Should().BeTrue();
        paths.GetProperty("/api/v1/WorkItems/{id}/assignee").TryGetProperty("put", out _).Should().BeTrue();

        var register = paths.GetProperty("/api/v1/auth/register").GetProperty("post");
        var registerResponses = register.GetProperty("responses");
        registerResponses.TryGetProperty("201", out _).Should().BeTrue();
        registerResponses.TryGetProperty("400", out _).Should().BeTrue();
        registerResponses.TryGetProperty("409", out _).Should().BeTrue();

        var components = root.GetProperty("components");
        var securitySchemes = components.GetProperty("securitySchemes");
        securitySchemes.TryGetProperty("Bearer", out var bearer).Should().BeTrue();
        bearer.GetProperty("scheme").GetString().Should().Be("bearer");

        var schemas = components.GetProperty("schemas");
        schemas.TryGetProperty("SmartTaskManagement.Application.Features.Auth.Dtos.RegisterRequest", out _).Should().BeTrue();
        schemas.TryGetProperty("SmartTaskManagement.Application.Features.WorkItems.Dtos.WorkItemDto", out _).Should().BeTrue();
        schemas.TryGetProperty("SmartTaskManagement.Domain.Enums.WorkItemState", out _).Should().BeTrue();
    }

    [Fact]
    public async Task ScalarUi_IsPublic_RedirectsToItsBasePath_AndReferencesTheOpenApiDocument()
    {
        var client = CreateClient();

        var redirect = await client.GetAsync("/scalar");
        ((int)redirect.StatusCode).Should().BeOneOf(301, 302, 307, 308);
        redirect.Headers.Location.Should().NotBeNull();
        // Scalar answers with a relative redirect ("scalar/"), which the browser resolves against the request URI.
        new Uri(new Uri("http://localhost/scalar"), redirect.Headers.Location!).AbsolutePath.TrimEnd('/')
            .Should().Be("/scalar");

        var ui = await client.GetAsync("/scalar/");
        ui.StatusCode.Should().Be(HttpStatusCode.OK, await ui.Content.ReadAsStringAsync());
        ui.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        var html = await ui.Content.ReadAsStringAsync();
        html.Should().Contain("Smart Task Management API");
        // Scalar embeds its configuration (title + OpenAPI source URL) into the generated HTML page.
        html.Should().Contain("swagger/v1/swagger.json");
        html.Should().ContainEquivalentOf("scalar");
    }
}
