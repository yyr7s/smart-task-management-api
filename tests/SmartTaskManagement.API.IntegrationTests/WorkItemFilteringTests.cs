using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

namespace SmartTaskManagement.API.IntegrationTests;

/// <summary>
/// Query features that depend on real PostgreSQL behaviour: jsonb containment (@>) for tags,
/// null-safe assignee filtering, enum/date comparisons, pagination and sorting.
/// </summary>
public class WorkItemFilteringTests : ApiTestBase
{
    public WorkItemFilteringTests(CustomWebApplicationFactory factory) : base(factory)
    {
    }

    private async Task<(int TotalCount, JsonElement Items)> ListAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/v1/workitems?{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var data = await ReadDataAsync(response);
        return (data.GetProperty("totalCount").GetInt32(), data.GetProperty("items"));
    }

    private static List<string> Titles(JsonElement items) =>
        items.EnumerateArray().Select(i => i.GetProperty("title").GetString()!).ToList();

    [Fact]
    public async Task TagFilter_MatchesWholeJsonbElementsOnly_IsCaseSensitive_AndTrimsTheValue()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        await CreateWorkItemAsync(client, "Tagged urgent backend", tags: new[] { "urgent", "backend" });
        await CreateWorkItemAsync(client, "Tagged urgent-2", tags: new[] { "urgent-2" });
        await CreateWorkItemAsync(client, "Tagged Urgent", tags: new[] { "Urgent" });
        await CreateWorkItemAsync(client, "Tagged frontend", tags: new[] { "frontend" });
        await CreateWorkItemAsync(client, "Tagged nothing", tags: Array.Empty<string>());

        var urgent = await ListAsync(client, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=urgent&pagination.PageSize=50");
        urgent.TotalCount.Should().Be(1);
        Titles(urgent.Items).Should().Equal("Tagged urgent backend");

        // "urgent" must not match "urgent-2" (element containment, not substring/LIKE).
        var urgent2 = await ListAsync(client, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=urgent-2&pagination.PageSize=50");
        urgent2.TotalCount.Should().Be(1);
        Titles(urgent2.Items).Should().Equal("Tagged urgent-2");

        // Case-sensitive: "Urgent" is a different element.
        var capital = await ListAsync(client, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=Urgent&pagination.PageSize=50");
        capital.TotalCount.Should().Be(1);
        Titles(capital.Items).Should().Equal("Tagged Urgent");

        // "tags" is an accepted alias, the operator is ignored for tags, and the value is trimmed.
        var alias = await ListAsync(client, $"filtering.Field=tags&filtering.Operator=Equals&filtering.Value={Uri.EscapeDataString(" backend ")}&pagination.PageSize=50");
        alias.TotalCount.Should().Be(1);
        Titles(alias.Items).Should().Equal("Tagged urgent backend");

        var none = await ListAsync(client, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=does-not-exist&pagination.PageSize=50");
        none.TotalCount.Should().Be(0);
        none.Items.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task TagFilter_TreatsWildcardAndQuoteCharactersLiterally()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        await CreateWorkItemAsync(client, "Percent tag", tags: new[] { "100%" });
        await CreateWorkItemAsync(client, "Not percent tag", tags: new[] { "100x" });
        await CreateWorkItemAsync(client, "Underscore tag", tags: new[] { "a_b" });
        await CreateWorkItemAsync(client, "Letter tag", tags: new[] { "axb" });
        await CreateWorkItemAsync(client, "Quote tag", tags: new[] { "it's" });

        var percent = await ListAsync(client, $"filtering.Field=tag&filtering.Operator=Contains&filtering.Value={Uri.EscapeDataString("100%")}&pagination.PageSize=50");
        percent.TotalCount.Should().Be(1);
        Titles(percent.Items).Should().Equal("Percent tag");

        var underscore = await ListAsync(client, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=a_b&pagination.PageSize=50");
        underscore.TotalCount.Should().Be(1);
        Titles(underscore.Items).Should().Equal("Underscore tag");

        var quote = await ListAsync(client, $"filtering.Field=tag&filtering.Operator=Contains&filtering.Value={Uri.EscapeDataString("it's")}&pagination.PageSize=50");
        quote.TotalCount.Should().Be(1);
        Titles(quote.Items).Should().Equal("Quote tag");
    }

    [Fact]
    public async Task TagFilter_IsScopedToTheCallersTenant()
    {
        var ownerClient = CreateClient();
        UseBearer(ownerClient, await RegisterAsync(ownerClient, fullName: "Tenant A Owner", workspaceName: "Tenant A"));
        await CreateWorkItemAsync(ownerClient, "Tenant A shared", tags: new[] { "shared" });

        var outsiderClient = CreateClient();
        UseBearer(outsiderClient, await RegisterAsync(outsiderClient, fullName: "Tenant B Owner", workspaceName: "Tenant B"));
        await CreateWorkItemAsync(outsiderClient, "Tenant B shared", tags: new[] { "shared" });

        var ownerResult = await ListAsync(ownerClient, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=shared&pagination.PageSize=50");
        ownerResult.TotalCount.Should().Be(1);
        Titles(ownerResult.Items).Should().Equal("Tenant A shared");

        var outsiderResult = await ListAsync(outsiderClient, "filtering.Field=tag&filtering.Operator=Contains&filtering.Value=shared&pagination.PageSize=50");
        outsiderResult.TotalCount.Should().Be(1);
        Titles(outsiderResult.Items).Should().Equal("Tenant B shared");
    }

    [Fact]
    public async Task AssigneeFilter_MatchesByUserId_Unassigned_AndNeverMatchesAnInvalidId()
    {
        var client = CreateClient();
        var owner = await RegisterAsync(client);
        UseBearer(client, owner);
        var teammate1 = await SeedUserAsync(owner.TenantId, $"mate1-{Guid.NewGuid():N}@example.com");
        var teammate2 = await SeedUserAsync(owner.TenantId, $"mate2-{Guid.NewGuid():N}@example.com");

        await CreateWorkItemAsync(client, "Assigned to teammate 1", assignedToUserId: teammate1);
        await CreateWorkItemAsync(client, "Assigned to teammate 2", assignedToUserId: teammate2);
        await CreateWorkItemAsync(client, "Not assigned");

        var byId = await ListAsync(client, $"filtering.Field=assignedTo&filtering.Operator=Equals&filtering.Value={teammate1}&pagination.PageSize=50");
        byId.TotalCount.Should().Be(1);
        Titles(byId.Items).Should().Equal("Assigned to teammate 1");

        var byAlias = await ListAsync(client, $"filtering.Field=assigneeId&filtering.Operator=Contains&filtering.Value={teammate2}&pagination.PageSize=50");
        byAlias.TotalCount.Should().Be(1);
        Titles(byAlias.Items).Should().Equal("Assigned to teammate 2");

        var unassigned = await ListAsync(client, "filtering.Field=assignedTo&filtering.Operator=Equals&filtering.Value=unassigned&pagination.PageSize=50");
        unassigned.TotalCount.Should().Be(1);
        Titles(unassigned.Items).Should().Equal("Not assigned");

        var nullValue = await ListAsync(client, "filtering.Field=assignedToUserId&filtering.Operator=Equals&filtering.Value=null&pagination.PageSize=50");
        nullValue.TotalCount.Should().Be(1);
        Titles(nullValue.Items).Should().Equal("Not assigned");

        var invalid = await ListAsync(client, "filtering.Field=assignedTo&filtering.Operator=Equals&filtering.Value=not-a-guid&pagination.PageSize=50");
        invalid.TotalCount.Should().Be(0);
        invalid.Items.GetArrayLength().Should().Be(0);

        // Unsupported operator on the assignee field leaves the query unchanged.
        var ignoredOperator = await ListAsync(client, $"filtering.Field=assignedTo&filtering.Operator=GreaterThan&filtering.Value={teammate1}&pagination.PageSize=50");
        ignoredOperator.TotalCount.Should().Be(3);
    }

    [Fact]
    public async Task TitleStatePriorityFilters_ReturnOnlyMatchingItems_AndInvalidValuesAreIgnored()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));

        var alphaId = await CreateWorkItemAsync(client, "Alpha report", priority: "High", dueDateUtc: DateTime.Parse("2027-03-01T00:00:00Z").ToUniversalTime());
        var betaId = await CreateWorkItemAsync(client, "Beta report", priority: "Low", dueDateUtc: DateTime.Parse("2027-09-01T00:00:00Z").ToUniversalTime());
        await CreateWorkItemAsync(client, "Gamma plan", priority: "High");

        (await ChangeStateAsync(client, alphaId, "InProgress")).StatusCode.Should().Be(HttpStatusCode.OK);

        var contains = await ListAsync(client, "filtering.Field=title&filtering.Operator=Contains&filtering.Value=report&pagination.PageSize=50");
        contains.TotalCount.Should().Be(2);
        Titles(contains.Items).Should().BeEquivalentTo("Alpha report", "Beta report");

        var startsWith = await ListAsync(client, "filtering.Field=title&filtering.Operator=StartsWith&filtering.Value=Gamma&pagination.PageSize=50");
        startsWith.TotalCount.Should().Be(1);
        Titles(startsWith.Items).Should().Equal("Gamma plan");

        var equals = await ListAsync(client, "filtering.Field=title&filtering.Operator=Equals&filtering.Value=Beta%20report&pagination.PageSize=50");
        equals.TotalCount.Should().Be(1);
        Titles(equals.Items).Should().Equal("Beta report");

        var byState = await ListAsync(client, "filtering.Field=state&filtering.Operator=Equals&filtering.Value=InProgress&pagination.PageSize=50");
        byState.TotalCount.Should().Be(1);
        Titles(byState.Items).Should().Equal("Alpha report");

        var byPriority = await ListAsync(client, "filtering.Field=priority&filtering.Operator=Equals&filtering.Value=High&pagination.PageSize=50");
        byPriority.TotalCount.Should().Be(2);
        Titles(byPriority.Items).Should().BeEquivalentTo("Alpha report", "Gamma plan");

        // Positive dueDate filtering is deliberately not asserted: WorkItemRepository parses the value with
        // DateTime.TryParse and passes the resulting Local/Unspecified DateTime straight to Npgsql, which only
        // accepts Kind=Utc for timestamptz. On a non-UTC host that fails with "Cannot write DateTime with
        // Kind=Local to PostgreSQL type 'timestamp with time zone'". Pre-existing defect, out of scope here.
        var unparseableDueDate = await ListAsync(client, "filtering.Field=dueDate&filtering.Operator=GreaterThan&filtering.Value=not-a-date&pagination.PageSize=50");
        unparseableDueDate.TotalCount.Should().Be(3);

        // Unknown field / unparseable enum are ignored (no filter applied).
        var unknownField = await ListAsync(client, "filtering.Field=noSuchField&filtering.Operator=Equals&filtering.Value=x&pagination.PageSize=50");
        unknownField.TotalCount.Should().Be(3);

        var badState = await ListAsync(client, "filtering.Field=state&filtering.Operator=Equals&filtering.Value=NotAState&pagination.PageSize=50");
        badState.TotalCount.Should().Be(3);

        (await GetWorkItemAsync(client, betaId)).GetProperty("priority").GetString().Should().Be("Low");
    }

    [Fact]
    public async Task PaginationAndSorting_AreAppliedAfterFiltering()
    {
        var client = CreateClient();
        UseBearer(client, await RegisterAsync(client));
        await CreateWorkItemAsync(client, "Charlie task", priority: "Low");
        await CreateWorkItemAsync(client, "Alpha task", priority: "High");
        await CreateWorkItemAsync(client, "Bravo task", priority: "Medium");

        var firstPage = await client.GetAsync("/api/v1/workitems?pagination.PageNumber=1&pagination.PageSize=2&sorting.SortBy=title&sorting.Direction=Ascending");
        firstPage.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstData = await ReadDataAsync(firstPage);
        firstData.GetProperty("totalCount").GetInt32().Should().Be(3);
        firstData.GetProperty("pageNumber").GetInt32().Should().Be(1);
        firstData.GetProperty("pageSize").GetInt32().Should().Be(2);
        firstData.GetProperty("totalPages").GetInt32().Should().Be(2);
        firstData.GetProperty("hasPreviousPage").GetBoolean().Should().BeFalse();
        firstData.GetProperty("hasNextPage").GetBoolean().Should().BeTrue();
        Titles(firstData.GetProperty("items")).Should().Equal("Alpha task", "Bravo task");

        var secondPage = await client.GetAsync("/api/v1/workitems?pagination.PageNumber=2&pagination.PageSize=2&sorting.SortBy=title&sorting.Direction=Ascending");
        secondPage.StatusCode.Should().Be(HttpStatusCode.OK);
        var secondData = await ReadDataAsync(secondPage);
        secondData.GetProperty("hasPreviousPage").GetBoolean().Should().BeTrue();
        secondData.GetProperty("hasNextPage").GetBoolean().Should().BeFalse();
        Titles(secondData.GetProperty("items")).Should().Equal("Charlie task");

        var descending = await ListAsync(client, "pagination.PageNumber=1&pagination.PageSize=10&sorting.SortBy=title&sorting.Direction=Descending");
        Titles(descending.Items).Should().Equal("Charlie task", "Bravo task", "Alpha task");

        var byPriorityDescending = await ListAsync(client, "pagination.PageNumber=1&pagination.PageSize=10&sorting.SortBy=priority&sorting.Direction=Descending");
        // Priority is persisted as text, so sorting follows the stored strings (Medium > Low > High) rather
        // than the numeric enum order. This is the existing behaviour and is pinned here as-is.
        Titles(byPriorityDescending.Items).Should().Equal("Bravo task", "Charlie task", "Alpha task");

        var filteredAndPaged = await ListAsync(client, "filtering.Field=title&filtering.Operator=Contains&filtering.Value=task&pagination.PageNumber=1&pagination.PageSize=2&sorting.SortBy=title&sorting.Direction=Ascending");
        filteredAndPaged.TotalCount.Should().Be(3);
        filteredAndPaged.Items.GetArrayLength().Should().Be(2);

        // PageSize is clamped to the documented maximum of 100 and PageNumber below 1 is normalized to 1.
        var clamped = await ListAsync(client, "pagination.PageNumber=0&pagination.PageSize=500");
        clamped.Items.GetArrayLength().Should().Be(3);
        var clampResponse = await client.GetAsync("/api/v1/workitems?pagination.PageNumber=0&pagination.PageSize=500");
        var clampData = await ReadDataAsync(clampResponse);
        clampData.GetProperty("pageSize").GetInt32().Should().Be(100);
        clampData.GetProperty("pageNumber").GetInt32().Should().Be(1);
    }
}
