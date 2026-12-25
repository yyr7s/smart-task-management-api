using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

namespace SmartTaskManagement.API.IntegrationTests;

/// <summary>
/// Assignment rules: the assignee must be an active user of the caller's tenant;
/// completed / cancelled / archived items cannot be (re)assigned or unassigned.
/// </summary>
public class WorkItemAssignmentTests : ApiTestBase
{
    public WorkItemAssignmentTests(CustomWebApplicationFactory factory) : base(factory)
    {
    }

    private sealed record Team(
        HttpClient OwnerClient,
        RegisteredUser Owner,
        Guid ActiveTeammateId,
        Guid InactiveTeammateId,
        Guid OtherTenantUserId);

    private async Task<Team> CreateTeamAsync()
    {
        var ownerClient = CreateClient();
        var owner = await RegisterAsync(ownerClient, fullName: "Owner", workspaceName: "Owner Workspace");
        UseBearer(ownerClient, owner);

        var activeTeammateId = await SeedUserAsync(owner.TenantId, $"active-{Guid.NewGuid():N}@example.com", isActive: true);
        var inactiveTeammateId = await SeedUserAsync(owner.TenantId, $"inactive-{Guid.NewGuid():N}@example.com", isActive: false);

        // Self-registration always creates a new workspace, so this user belongs to another tenant.
        var outsiderClient = CreateClient();
        var outsider = await RegisterAsync(outsiderClient, fullName: "Outsider", workspaceName: "Other Workspace");
        UseBearer(outsiderClient, outsider);
        outsider.TenantId.Should().NotBe(owner.TenantId);

        return new Team(ownerClient, owner, activeTeammateId, inactiveTeammateId, outsider.UserId);
    }

    [Fact]
    public async Task Assign_ToActiveSameTenantUser_Succeeds_AndUnassignClearsTheAssignee()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Assignable item");

        var assign = await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId);
        assign.StatusCode.Should().Be(HttpStatusCode.OK, await assign.Content.ReadAsStringAsync());

        var assigned = await GetWorkItemAsync(team.OwnerClient, itemId);
        assigned.GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);

        var unassign = await AssignAsync(team.OwnerClient, itemId, null);
        unassign.StatusCode.Should().Be(HttpStatusCode.OK, await unassign.Content.ReadAsStringAsync());

        var unassigned = await GetWorkItemAsync(team.OwnerClient, itemId);
        ShouldBeAbsentOrNull(unassigned, "assignedToUserId");

        // Unassigning an already unassigned item is an idempotent no-op.
        var again = await AssignAsync(team.OwnerClient, itemId, null);
        again.StatusCode.Should().Be(HttpStatusCode.OK, await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Assign_ToInactiveUser_IsRejected_AndExistingAssigneeIsKept()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Item with inactive assignee attempt");
        (await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId)).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await AssignAsync(team.OwnerClient, itemId, team.InactiveTeammateId);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR");
        problem.GetProperty("detail").GetString().Should().Be("Assignee must be an active user in the same tenant");
        (await GetWorkItemAsync(team.OwnerClient, itemId)).GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);
    }

    [Fact]
    public async Task Assign_ToUserOfAnotherTenant_IsRejected()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Item with cross-tenant assignee attempt");

        var response = await AssignAsync(team.OwnerClient, itemId, team.OtherTenantUserId);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR");
        problem.GetProperty("detail").GetString().Should().Be("Assignee must be an active user in the same tenant");
        ShouldBeAbsentOrNull(await GetWorkItemAsync(team.OwnerClient, itemId), "assignedToUserId");
    }

    [Fact]
    public async Task Assign_ToUnknownOrEmptyUser_IsRejected()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Item with unknown assignee attempt");

        var unknown = await AssignAsync(team.OwnerClient, itemId, Guid.NewGuid());
        (await ReadProblemAsync(unknown, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Assignee must be an active user in the same tenant");

        var empty = await AssignAsync(team.OwnerClient, itemId, Guid.Empty);
        var validation = await ReadProblemAsync(empty, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        validation.GetProperty("errors").EnumerateObject().Should().NotBeEmpty();

        ShouldBeAbsentOrNull(await GetWorkItemAsync(team.OwnerClient, itemId), "assignedToUserId");
    }

    [Fact]
    public async Task Assign_OnCompletedOrCancelledItem_IsRejected()
    {
        var team = await CreateTeamAsync();

        var completedId = await CreateWorkItemAsync(team.OwnerClient, "Completed item");
        (await ChangeStateAsync(team.OwnerClient, completedId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(team.OwnerClient, completedId, "Completed")).StatusCode.Should().Be(HttpStatusCode.OK);

        var completedResponse = await AssignAsync(team.OwnerClient, completedId, team.ActiveTeammateId);
        (await ReadProblemAsync(completedResponse, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot assign a work item in Completed state");
        ShouldBeAbsentOrNull(await GetWorkItemAsync(team.OwnerClient, completedId), "assignedToUserId");

        var cancelledId = await CreateWorkItemAsync(team.OwnerClient, "Cancelled item");
        (await ChangeStateAsync(team.OwnerClient, cancelledId, "Cancelled")).StatusCode.Should().Be(HttpStatusCode.OK);

        var cancelledResponse = await AssignAsync(team.OwnerClient, cancelledId, team.ActiveTeammateId);
        (await ReadProblemAsync(cancelledResponse, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot assign a work item in Cancelled state");
    }

    [Fact]
    public async Task Unassign_OnCompletedItem_IsRejected_AndAssigneeIsKept()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Completed item with assignee");
        (await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(team.OwnerClient, itemId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(team.OwnerClient, itemId, "Completed")).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await AssignAsync(team.OwnerClient, itemId, null);

        (await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot unassign a work item in Completed state");
        (await GetWorkItemAsync(team.OwnerClient, itemId)).GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);
    }

    [Fact]
    public async Task AssignAndUnassign_OnArchivedItem_AreRejected()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Archived item with assignee");
        (await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ChangeStateAsync(team.OwnerClient, itemId, "Archived")).StatusCode.Should().Be(HttpStatusCode.OK);

        var assign = await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId);
        (await ReadProblemAsync(assign, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot assign an archived work item");

        var unassign = await AssignAsync(team.OwnerClient, itemId, null);
        (await ReadProblemAsync(unassign, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Cannot unassign an archived work item");

        (await GetWorkItemAsync(team.OwnerClient, itemId)).GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);
    }

    [Fact]
    public async Task Assign_OnOnHoldItem_IsAllowed()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "On-hold item");
        (await ChangeStateAsync(team.OwnerClient, itemId, "OnHold")).StatusCode.Should().Be(HttpStatusCode.OK);

        var assign = await AssignAsync(team.OwnerClient, itemId, team.ActiveTeammateId);

        assign.StatusCode.Should().Be(HttpStatusCode.OK, await assign.Content.ReadAsStringAsync());
        (await GetWorkItemAsync(team.OwnerClient, itemId)).GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);
    }

    [Fact]
    public async Task CreateWorkItem_WithAssignee_AppliesTheSameValidation()
    {
        var team = await CreateTeamAsync();

        var createdId = await CreateWorkItemAsync(team.OwnerClient, "Created with assignee", assignedToUserId: team.ActiveTeammateId);
        (await GetWorkItemAsync(team.OwnerClient, createdId)).GetProperty("assignedToUserId").GetGuid().Should().Be(team.ActiveTeammateId);

        var response = await team.OwnerClient.PostAsJsonAsync("/api/v1/workitems", new
        {
            title = "Created with inactive assignee",
            priority = "Medium",
            tags = Array.Empty<string>(),
            assignedToUserId = team.InactiveTeammateId
        });

        (await ReadProblemAsync(response, HttpStatusCode.BadRequest, "GENERIC_ERROR"))
            .GetProperty("detail").GetString().Should().Be("Assignee must be an active user in the same tenant");
    }

    [Fact]
    public async Task UserOfAnotherTenant_CannotReadOrModifyTheWorkItem()
    {
        var team = await CreateTeamAsync();
        var itemId = await CreateWorkItemAsync(team.OwnerClient, "Tenant A item");

        var outsiderClient = CreateClient();
        var outsider = await RegisterAsync(outsiderClient, fullName: "Outsider", workspaceName: "Yet Another Workspace");
        UseBearer(outsiderClient, outsider);

        var read = await outsiderClient.GetAsync($"/api/v1/workitems/{itemId}");
        (await ReadProblemAsync(read, HttpStatusCode.BadRequest, "UNAUTHORIZED"))
            .GetProperty("detail").GetString().Should().Be("Access denied");

        var assign = await AssignAsync(outsiderClient, itemId, outsider.UserId);
        (await ReadProblemAsync(assign, HttpStatusCode.BadRequest, "UNAUTHORIZED"))
            .GetProperty("detail").GetString().Should().Be("Access denied");

        var list = await outsiderClient.GetAsync("/api/v1/workitems?pagination.PageNumber=1&pagination.PageSize=50");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await ReadDataAsync(list);
        page.GetProperty("totalCount").GetInt32().Should().Be(0);

        ShouldBeAbsentOrNull(await GetWorkItemAsync(team.OwnerClient, itemId), "assignedToUserId");
    }
}
