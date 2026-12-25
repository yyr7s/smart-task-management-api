using FluentAssertions;
using SmartTaskManagement.Application.Features.WorkItems.Dtos;
using SmartTaskManagement.Application.Mappings;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using Xunit;

namespace SmartTaskManagement.Application.UnitTests.Mappings;

public class WorkItemMappingTests
{
    [Fact]
    public void ToDto_WorkItemToWorkItemDto_ShouldMapCorrectly()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var workItem = new WorkItem(tenantId, "Test Title", "Test Description",
            WorkItemPriority.High, DateTime.UtcNow.AddDays(1), "user");
        workItem.AddTag("urgent", "user");
        workItem.AddTag("test", "user");
        workItem.Start("user");
        workItem.Complete("user", 5);

        // Act
        var dto = workItem.ToDto();

        // Assert
        dto.Id.Should().Be(workItem.Id);
        dto.TenantId.Should().Be(tenantId);
        dto.Title.Should().Be(workItem.Title);
        dto.Description.Should().Be(workItem.Description);
        dto.Priority.Should().Be(workItem.Priority);
        dto.State.Should().Be(workItem.State);
        dto.DueDateUtc.Should().Be(workItem.DueDateUtc);
        dto.EstimatedHours.Should().Be(workItem.EstimatedHours);
        dto.ActualHours.Should().Be(workItem.ActualHours);
        dto.Tags.Should().BeEquivalentTo(workItem.Tags);
        dto.CreatedAtUtc.Should().Be(workItem.CreatedAtUtc);
        dto.CreatedBy.Should().Be(workItem.CreatedBy);
        dto.CompletedAtUtc.Should().Be(workItem.CompletedAtUtc);
    }

    [Fact]
    public void ToDto_AssignedWorkItem_ShouldMapAssignee()
    {
        // Arrange
        var assigneeId = Guid.NewGuid();
        var workItem = new WorkItem(Guid.NewGuid(), "Assigned", null,
            WorkItemPriority.Medium, null, "user");
        workItem.AssignTo(assigneeId, "user");

        // Act
        var dto = workItem.ToDto();

        // Assert
        dto.AssignedToUserId.Should().Be(assigneeId);
    }
}
