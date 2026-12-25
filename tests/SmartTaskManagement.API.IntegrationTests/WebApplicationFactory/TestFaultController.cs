using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

/// <summary>
/// Test-only endpoints that raise exceptions from inside the real request pipeline.
/// They let the integration suite assert how the global exception handler turns
/// unhandled exceptions into ProblemDetails responses.
/// </summary>
[ApiController]
public class TestFaultController : ControllerBase
{
    [HttpGet("api/v1/__test/fault/unhandled")]
    public IActionResult ThrowUnhandled() => throw new InvalidOperationException("Simulated unexpected failure.");

    [HttpGet("api/v1/__test/fault/concurrency")]
    public IActionResult ThrowConcurrency() => throw new DbUpdateConcurrencyException("Simulated concurrency conflict.");
}
