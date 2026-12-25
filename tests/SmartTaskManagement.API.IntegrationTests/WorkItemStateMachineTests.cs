using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

namespace SmartTaskManagement.API.IntegrationTests;

/// <summary>
/// State machine rules exercised end-to-end against PostgreSQL.
/// Allowed transitions (WorkItemDomainService): Draft → InProgress | OnHold | Cancelled | Archived;
/// InProgress → Completed | OnHold | Cancelled | Archived | Draft; Completed → Archived | Draft | InProgress;
/// OnHold → InProgress | Cancelled | Archived; Cancelled → Draft | Archived; Archived → (none).
/// </summary>
public class WorkItemStateMachineTests : ApiTestBase
{
    public WorkItemStateMachineTests(CustomWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Draft_CannotTransitionDirectlyToCompleted_AndStateRemainsDraft()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Draft item");

        var response = await ChangeStateAsync(client, itemId, "Completed", actualHours: 5);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR");
        problem.GetProperty("detail").GetString().Should().Be("Cannot transition from Draft to Completed");

        var item = await GetWorkItemAsync(client, itemId);
        item.GetProperty("state").GetString().Should().Be("Draft");
        ShouldBeAbsentOrNull(item, "completedAtUtc");
    }

    [Fact]
    public async Task Draft_ToInProgress_ToCompleted_RecordsCompletion()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Happy path", estimatedHours: 10);

        var start = await ChangeStateAsync(client, itemId, "InProgress");
        start.StatusCode.Should().Be(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());

        var inProgress = await GetWorkItemAsync(client, itemId);
        inProgress.GetProperty("state").GetString().Should().Be("InProgress");

        var complete = await ChangeStateAsync(client, itemId, "Completed", actualHours: 7);
        complete.StatusCode.Should().Be(HttpStatusCode.OK, await complete.Content.ReadAsStringAsync());

        var completed = await GetWorkItemAsync(client, itemId);
        completed.GetProperty("state").GetString().Should().Be("Completed");
        completed.GetProperty("actualHours").GetInt32().Should().Be(7);
        completed.GetProperty("completedAtUtc").ValueKind.Should().Be(JsonValueKind.String);
        completed.GetProperty("progressPercentage").GetInt32().Should().Be(100);
    }

    [Fact]
    public async Task Completed_CannotBeCancelledOrPutOnHold_ButCanBeReopenedAndRestarted()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Completed item");
        (await ChangeStateAsync(client, itemId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(client, itemId, "Completed", actualHours: 3)).StatusCode.Should().Be(HttpStatusCode.OK);

        var cancel = await ChangeStateAsync(client, itemId, "Cancelled");
        (await ReadProblemAsync(cancel, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot transition from Completed to Cancelled");

        var hold = await ChangeStateAsync(client, itemId, "OnHold");
        (await ReadProblemAsync(hold, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot transition from Completed to OnHold");

        // Reopen → Draft clears CompletedAtUtc.
        var reopen = await ChangeStateAsync(client, itemId, "Draft");
        reopen.StatusCode.Should().Be(HttpStatusCode.OK, await reopen.Content.ReadAsStringAsync());
        var reopened = await GetWorkItemAsync(client, itemId);
        reopened.GetProperty("state").GetString().Should().Be("Draft");
        ShouldBeAbsentOrNull(reopened, "completedAtUtc");

        // Completed → InProgress is explicitly allowed ("restart").
        (await ChangeStateAsync(client, itemId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(client, itemId, "Completed", actualHours: 4)).StatusCode.Should().Be(HttpStatusCode.OK);
        var restart = await ChangeStateAsync(client, itemId, "InProgress");
        restart.StatusCode.Should().Be(HttpStatusCode.OK, await restart.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("InProgress");
    }

    [Fact]
    public async Task OnHold_CanResumeOrCancel_ButCannotCompleteDirectly()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "On-hold item");

        var hold = await ChangeStateAsync(client, itemId, "OnHold");
        hold.StatusCode.Should().Be(HttpStatusCode.OK, await hold.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("OnHold");

        var complete = await ChangeStateAsync(client, itemId, "Completed");
        (await ReadProblemAsync(complete, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot transition from OnHold to Completed");

        var resume = await ChangeStateAsync(client, itemId, "InProgress");
        resume.StatusCode.Should().Be(HttpStatusCode.OK, await resume.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("InProgress");
    }

    [Fact]
    public async Task Cancelled_CanOnlyBeReopenedOrArchived()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Cancelled item");

        var cancel = await ChangeStateAsync(client, itemId, "Cancelled");
        cancel.StatusCode.Should().Be(HttpStatusCode.OK, await cancel.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("Cancelled");

        var hold = await ChangeStateAsync(client, itemId, "OnHold");
        (await ReadProblemAsync(hold, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot transition from Cancelled to OnHold");

        var start = await ChangeStateAsync(client, itemId, "InProgress");
        (await ReadProblemAsync(start, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot transition from Cancelled to InProgress");

        var reopen = await ChangeStateAsync(client, itemId, "Draft");
        reopen.StatusCode.Should().Be(HttpStatusCode.OK, await reopen.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task Archived_IsTerminal_NoOutgoingTransitionIsAllowed()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Archived item");

        var archive = await ChangeStateAsync(client, itemId, "Archived");
        archive.StatusCode.Should().Be(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("Archived");

        foreach (var target in new[] { "InProgress", "Completed", "Draft", "OnHold", "Cancelled" })
        {
            var response = await ChangeStateAsync(client, itemId, target);
            var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR");
            problem.GetProperty("detail").GetString().Should().Be($"Cannot transition from Archived to {target}");
        }

        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("Archived");
    }

    [Fact]
    public async Task InvalidStateValue_IsRejectedByModelValidationWithProblemDetails()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Validation item");

        var response = await client.PatchAsJsonAsync($"/api/v1/workitems/{itemId}/state", new { newState = "NotARealState" });

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        problem.GetProperty("title").GetString().Should().Be("Validation Error");
        problem.TryGetProperty("errors", out var errors).Should().BeTrue();
        errors.EnumerateObject().Should().NotBeEmpty();
    }

    [Fact]
    public async Task NegativeActualHours_IsRejectedByModelValidationWithProblemDetails()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        var itemId = await CreateWorkItemAsync(client, "Hours item");
        (await ChangeStateAsync(client, itemId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await ChangeStateAsync(client, itemId, "Completed", actualHours: -1);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        problem.GetProperty("errors").EnumerateObject().Should().NotBeEmpty();

        // The rejected request must not have changed anything.
        (await GetWorkItemAsync(client, itemId)).GetProperty("state").GetString().Should().Be("InProgress");
    }
}
