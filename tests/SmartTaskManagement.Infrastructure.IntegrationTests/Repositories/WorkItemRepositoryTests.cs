using Xunit;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartTaskManagement.Application.Common.Models;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using SmartTaskManagement.Infrastructure.Data;
using SmartTaskManagement.Infrastructure.Repositories;

namespace SmartTaskManagement.Infrastructure.IntegrationTests.Repositories;

/// <summary>
/// Repository tests running against a real PostgreSQL container (Testcontainers).
/// Each test gets a clean database (Respawn) and seeds its own tenant.
/// </summary>
[Collection("Database")]
public class WorkItemRepositoryTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;
    private readonly ApplicationDbContext _context;
    private readonly WorkItemRepository _repository;
    private readonly string _userId = "test-user";
    private Guid _tenantId;

    public WorkItemRepositoryTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
        _context = fixture.CreateDbContext();
        _repository = new WorkItemRepository(_context);
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();

        var tenant = new Tenant("Test Tenant", "Description", _userId);
        _context.Tenants.Add(tenant);
        await _context.SaveChangesAsync();

        _tenantId = tenant.Id;
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
    }

    private WorkItem NewItem(string title, params string[] tags)
    {
        var item = new WorkItem(_tenantId, title, null, WorkItemPriority.Medium, null, _userId);
        foreach (var tag in tags)
        {
            item.AddTag(tag, _userId);
        }

        return item;
    }

    private static FilteringRequest Filter(string field, string value, FilteringRequest.FilterOperator op = FilteringRequest.FilterOperator.Equals)
        => FilteringRequest.Create(field, op, value);

    [Fact]
    public async Task AddAsync_ShouldPersistWorkItem()
    {
        // Arrange
        var workItem = new WorkItem(_tenantId, "Integration Test", "Description",
            WorkItemPriority.Critical, DateTime.UtcNow.AddDays(2), _userId);

        // Act
        await _repository.AddAsync(workItem);
        await _context.SaveChangesAsync();

        // Assert
        await using var verify = _fixture.CreateDbContext();
        var saved = await verify.WorkItems.FirstOrDefaultAsync(w => w.Id == workItem.Id);
        saved.Should().NotBeNull();
        saved!.Title.Should().Be("Integration Test");
        saved.TenantId.Should().Be(_tenantId);
    }

    [Fact]
    public async Task GetByTenantIdAsync_WithPagination_ShouldReturnRequestedPage()
    {
        // Arrange – zero-padded titles so "sort by title" is deterministic.
        for (var i = 1; i <= 15; i++)
        {
            await _repository.AddAsync(NewItem($"WorkItem {i:00}"));
        }

        await _context.SaveChangesAsync();

        var pagination = PaginationRequest.Create(2, 5); // page 2, page size 5
        var sorting = SortingRequest.Create("title", SortingRequest.SortDirection.Ascending);

        // Act
        var result = await _repository.GetByTenantIdAsync(_tenantId, pagination, sorting);

        // Assert
        result.TotalCount.Should().Be(15);
        result.PageNumber.Should().Be(2);
        result.PageSize.Should().Be(5);
        result.TotalPages.Should().Be(3);
        result.Items.Should().HaveCount(5);
        result.Items.Select(i => i.Title).Should().Equal(
            "WorkItem 06", "WorkItem 07", "WorkItem 08", "WorkItem 09", "WorkItem 10");
    }

    [Fact]
    public async Task GetByTenantIdAsync_ShouldOnlyReturnItemsOfTheRequestedTenant()
    {
        // Arrange
        var otherTenant = new Tenant("Other Tenant", "Other", _userId);
        _context.Tenants.Add(otherTenant);
        await _context.SaveChangesAsync();

        await _repository.AddAsync(NewItem("Mine"));
        var foreign = new WorkItem(otherTenant.Id, "Theirs", null, WorkItemPriority.Low, null, _userId);
        _context.WorkItems.Add(foreign);
        await _context.SaveChangesAsync();

        // Act
        var result = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default);

        // Assert
        result.TotalCount.Should().Be(1);
        result.Items.Single().Title.Should().Be("Mine");
    }

    [Fact]
    public async Task GetByStateAsync_ShouldReturnFilteredItems()
    {
        // Arrange
        var workItem1 = NewItem("Draft Item");
        var workItem2 = NewItem("InProgress Item");
        workItem2.Start(_userId);
        await _repository.AddAsync(workItem1);
        await _repository.AddAsync(workItem2);
        await _context.SaveChangesAsync();

        // Act
        var inProgressItems = await _repository.GetByStateAsync(_tenantId, WorkItemState.InProgress);

        // Assert
        inProgressItems.Should().ContainSingle();
        inProgressItems[0].Title.Should().Be("InProgress Item");
    }

    [Fact]
    public async Task IsTitleUniqueAsync_ShouldIgnoreCaseAndRespectExclusion()
    {
        // Arrange
        var workItem = NewItem("Unique Title");
        await _repository.AddAsync(workItem);
        await _context.SaveChangesAsync();

        // Act / Assert
        (await _repository.IsTitleUniqueAsync(_tenantId, "Unique Title", workItem.Id)).Should().BeTrue("the item itself is excluded");
        (await _repository.IsTitleUniqueAsync(_tenantId, "unique title")).Should().BeFalse("title comparison is case-insensitive");
        (await _repository.IsTitleUniqueAsync(_tenantId, "Another Title")).Should().BeTrue();
    }

    [Fact]
    public async Task GetByTenantIdAsync_TagFilter_ShouldMatchJsonbElementsExactly()
    {
        // Arrange – tags are stored as jsonb and matched with the containment operator (@>).
        await _repository.AddAsync(NewItem("Backend work", "urgent", "backend"));
        await _repository.AddAsync(NewItem("Similar tag", "urgent-2"));
        await _repository.AddAsync(NewItem("Different casing", "Urgent"));
        await _repository.AddAsync(NewItem("No tags"));
        await _context.SaveChangesAsync();

        // Act
        var urgent = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("tag", "urgent"));
        var urgent2 = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("tags", "urgent-2"));
        var backend = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("Tag", "backend"));
        var partial = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("tag", "urg"));
        var wrongCase = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("tag", "URGENT"));

        // Assert
        urgent.Items.Should().ContainSingle().Which.Title.Should().Be("Backend work");
        urgent2.Items.Should().ContainSingle().Which.Title.Should().Be("Similar tag");
        backend.Items.Should().ContainSingle().Which.Title.Should().Be("Backend work");
        partial.Items.Should().BeEmpty("a tag must match a whole jsonb element, not a substring");
        wrongCase.Items.Should().BeEmpty("jsonb containment is case-sensitive");
    }

    [Fact]
    public async Task GetByTenantIdAsync_AssigneeFilter_ShouldSupportUserUnassignedAndUnknownValues()
    {
        // Arrange
        var assignee = Guid.NewGuid();
        var assigned = NewItem("Assigned");
        assigned.AssignTo(assignee, _userId);
        var unassigned = NewItem("Unassigned");
        await _repository.AddAsync(assigned);
        await _repository.AddAsync(unassigned);
        await _context.SaveChangesAsync();

        // Act
        var byUser = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("assignedTo", assignee.ToString()));
        var byUnassigned = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("assignee", "unassigned"));
        var byNull = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("assignedToUserId", "null"));
        var byUnknownUser = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("assignedTo", Guid.NewGuid().ToString()));
        var byInvalidValue = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("assignedTo", "not-a-guid"));

        // Assert
        byUser.Items.Should().ContainSingle().Which.Title.Should().Be("Assigned");
        byUnassigned.Items.Should().ContainSingle().Which.Title.Should().Be("Unassigned");
        byNull.Items.Should().ContainSingle().Which.Title.Should().Be("Unassigned");
        byUnknownUser.Items.Should().BeEmpty();
        byInvalidValue.Items.Should().BeEmpty("an invalid id must never match rows");
    }

    [Fact]
    public async Task GetByTenantIdAsync_StateFilter_ShouldBeCaseInsensitiveAndIgnoreUnknownStates()
    {
        // Arrange
        var draft = NewItem("Draft");
        var started = NewItem("Started");
        started.Start(_userId);
        await _repository.AddAsync(draft);
        await _repository.AddAsync(started);
        await _context.SaveChangesAsync();

        // Act
        var inProgress = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("state", "inprogress"));
        var unknown = await _repository.GetByTenantIdAsync(_tenantId, PaginationRequest.Default, filtering: Filter("state", "NotAState"));

        // Assert
        inProgress.Items.Should().ContainSingle().Which.Title.Should().Be("Started");
        unknown.TotalCount.Should().Be(2, "an unparsable state is ignored instead of filtering everything out");
    }

    [Fact]
    public async Task Update_WhenAnotherContextAlreadyChangedTheRow_ShouldThrowDbUpdateConcurrencyException()
    {
        // Arrange – both contexts load the same row, so both hold the same xmin (RowVersion) value.
        var item = NewItem("Concurrent item");
        await _repository.AddAsync(item);
        await _context.SaveChangesAsync();

        await using var secondContext = _fixture.CreateDbContext();
        var secondRepository = new WorkItemRepository(secondContext);

        var firstCopy = await _repository.GetByIdAsync(item.Id);
        var secondCopy = await secondRepository.GetByIdAsync(item.Id);
        firstCopy.Should().NotBeNull();
        secondCopy.Should().NotBeNull();

        // Act – the first writer wins and PostgreSQL assigns a new xmin.
        firstCopy!.Start("first-writer");
        await _repository.UpdateAsync(firstCopy);
        await _context.SaveChangesAsync();

        // The second writer still filters on the old xmin, so the UPDATE affects zero rows.
        secondCopy!.Start("second-writer");
        await secondRepository.UpdateAsync(secondCopy);
        Func<Task> act = () => secondContext.SaveChangesAsync();

        // Assert
        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();

        await using var verify = _fixture.CreateDbContext();
        var persisted = await verify.WorkItems.SingleAsync(w => w.Id == item.Id);
        persisted.State.Should().Be(WorkItemState.InProgress);
    }
}
