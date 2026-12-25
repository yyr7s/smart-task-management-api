using FluentAssertions;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using SmartTaskManagement.Domain.Events;

namespace SmartTaskManagement.Domain.UnitTests.Entities;

/// <summary>
/// Covers assignment rules and the Hold/Cancel state transitions of the WorkItem aggregate.
/// </summary>
public class WorkItemAssignmentAndStateTests
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private const string CreatedBy = "creator@test.com";
    private const string UpdatedBy = "updater@test.com";

    private WorkItem CreateDraft()
        => new(_tenantId, "Test WorkItem", null, WorkItemPriority.Medium, null, CreatedBy);

    private WorkItem CreateCompleted()
    {
        var item = CreateDraft();
        item.Start(UpdatedBy);
        item.Complete(UpdatedBy);
        return item;
    }

    private WorkItem CreateCancelled()
    {
        var item = CreateDraft();
        item.Cancel(UpdatedBy);
        return item;
    }

    private WorkItem CreateArchived()
    {
        var item = CreateDraft();
        item.Archive(UpdatedBy);
        return item;
    }

    // ---------------------------------------------------------------------
    // Assignment
    // ---------------------------------------------------------------------

    [Fact]
    public void AssignTo_Draft_ShouldSetAssigneeAndAudit()
    {
        var item = CreateDraft();
        var assignee = Guid.NewGuid();

        item.AssignTo(assignee, UpdatedBy);

        item.AssignedToUserId.Should().Be(assignee);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.UpdatedAtUtc.Should().NotBeNull();
    }

    [Fact]
    public void AssignTo_EmptyUserId_ShouldThrowArgumentException()
    {
        var item = CreateDraft();

        var act = () => item.AssignTo(Guid.Empty, UpdatedBy);

        act.Should().Throw<ArgumentException>().WithParameterName("userId");
        item.AssignedToUserId.Should().BeNull();
    }

    [Fact]
    public void AssignTo_SameAssignee_ShouldBeIdempotent()
    {
        var item = CreateDraft();
        var assignee = Guid.NewGuid();
        item.AssignTo(assignee, UpdatedBy);
        var updatedAt = item.UpdatedAtUtc;

        item.AssignTo(assignee, "another@test.com");

        item.AssignedToUserId.Should().Be(assignee);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.UpdatedAtUtc.Should().Be(updatedAt);
    }

    [Fact]
    public void AssignTo_AnotherAssignee_ShouldReplacePreviousAssignee()
    {
        var item = CreateDraft();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        item.AssignTo(first, UpdatedBy);

        item.AssignTo(second, UpdatedBy);

        item.AssignedToUserId.Should().Be(second);
    }

    [Theory]
    [InlineData(WorkItemState.Draft)]
    [InlineData(WorkItemState.InProgress)]
    [InlineData(WorkItemState.OnHold)]
    public void AssignTo_ActiveWorkItem_ShouldSucceed(WorkItemState state)
    {
        var item = CreateDraft();
        if (state == WorkItemState.InProgress) item.Start(UpdatedBy);
        if (state == WorkItemState.OnHold) item.Hold(UpdatedBy);
        var assignee = Guid.NewGuid();

        item.AssignTo(assignee, UpdatedBy);

        item.AssignedToUserId.Should().Be(assignee);
    }

    [Fact]
    public void AssignTo_Completed_ShouldThrow()
    {
        var item = CreateCompleted();

        var act = () => item.AssignTo(Guid.NewGuid(), UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Completed*");
        item.AssignedToUserId.Should().BeNull();
    }

    [Fact]
    public void AssignTo_Cancelled_ShouldThrow()
    {
        var item = CreateCancelled();

        var act = () => item.AssignTo(Guid.NewGuid(), UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Cancelled*");
        item.AssignedToUserId.Should().BeNull();
    }

    [Fact]
    public void AssignTo_Archived_ShouldThrow()
    {
        var item = CreateArchived();

        var act = () => item.AssignTo(Guid.NewGuid(), UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*archived*");
        item.AssignedToUserId.Should().BeNull();
    }

    [Fact]
    public void Unassign_AssignedItem_ShouldClearAssigneeAndAudit()
    {
        var item = CreateDraft();
        item.AssignTo(Guid.NewGuid(), UpdatedBy);

        item.Unassign("other@test.com");

        item.AssignedToUserId.Should().BeNull();
        item.UpdatedBy.Should().Be("other@test.com");
    }

    [Fact]
    public void Unassign_AlreadyUnassigned_ShouldBeNoOp()
    {
        var item = CreateDraft();
        var updatedAt = item.UpdatedAtUtc;

        item.Unassign("other@test.com");

        item.AssignedToUserId.Should().BeNull();
        item.UpdatedBy.Should().BeNull();
        item.UpdatedAtUtc.Should().Be(updatedAt);
    }

    [Fact]
    public void Unassign_Archived_ShouldThrow()
    {
        var item = CreateArchived();

        var act = () => item.Unassign(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*archived*");
    }

    [Fact]
    public void Unassign_Completed_ShouldThrow()
    {
        var item = CreateDraft();
        item.AssignTo(Guid.NewGuid(), UpdatedBy);
        item.Start(UpdatedBy);
        item.Complete(UpdatedBy);

        var act = () => item.Unassign(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("Cannot unassign a work item in Completed state");
        item.AssignedToUserId.Should().NotBeNull();
    }

    [Fact]
    public void Unassign_Cancelled_ShouldThrow()
    {
        var item = CreateCancelled();

        var act = () => item.Unassign(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("Cannot unassign a work item in Cancelled state");
    }

    // ---------------------------------------------------------------------
    // Hold
    // ---------------------------------------------------------------------

    [Theory]
    [InlineData(WorkItemState.Draft)]
    [InlineData(WorkItemState.InProgress)]
    public void Hold_ActiveWorkItem_ShouldMoveToOnHoldAndRaiseStateChangedEvent(WorkItemState fromState)
    {
        var item = CreateDraft();
        if (fromState == WorkItemState.InProgress) item.Start(UpdatedBy);
        item.ClearDomainEvents();

        item.Hold(UpdatedBy);

        item.State.Should().Be(WorkItemState.OnHold);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<WorkItemStateChangedDomainEvent>()
            .Which.Should().Match<WorkItemStateChangedDomainEvent>(e =>
                e.PreviousState == fromState && e.NewState == WorkItemState.OnHold);
    }

    [Fact]
    public void Hold_WhenAlreadyOnHold_ShouldBeIdempotent()
    {
        var item = CreateDraft();
        item.Hold(UpdatedBy);
        item.ClearDomainEvents();

        item.Hold("other@test.com");

        item.State.Should().Be(WorkItemState.OnHold);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Hold_Completed_ShouldThrow()
    {
        var item = CreateCompleted();

        var act = () => item.Hold(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Completed*");
        item.State.Should().Be(WorkItemState.Completed);
    }

    [Fact]
    public void Hold_Cancelled_ShouldThrow()
    {
        var item = CreateCancelled();

        var act = () => item.Hold(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Cancelled*");
    }

    [Fact]
    public void Hold_Archived_ShouldThrow()
    {
        var item = CreateArchived();

        var act = () => item.Hold(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Archived*");
    }

    // ---------------------------------------------------------------------
    // Cancel
    // ---------------------------------------------------------------------

    [Theory]
    [InlineData(WorkItemState.Draft)]
    [InlineData(WorkItemState.InProgress)]
    [InlineData(WorkItemState.OnHold)]
    public void Cancel_ActiveWorkItem_ShouldMoveToCancelledAndRaiseStateChangedEvent(WorkItemState fromState)
    {
        var item = CreateDraft();
        if (fromState == WorkItemState.InProgress) item.Start(UpdatedBy);
        if (fromState == WorkItemState.OnHold) item.Hold(UpdatedBy);
        item.ClearDomainEvents();

        item.Cancel(UpdatedBy);

        item.State.Should().Be(WorkItemState.Cancelled);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<WorkItemStateChangedDomainEvent>()
            .Which.Should().Match<WorkItemStateChangedDomainEvent>(e =>
                e.PreviousState == fromState && e.NewState == WorkItemState.Cancelled);
    }

    [Fact]
    public void Cancel_ShouldCancelPendingReminders()
    {
        var item = CreateDraft();
        var reminder = new Reminder(item.Id, DateTime.UtcNow.AddHours(1), "Check progress", CreatedBy);
        item.AddReminder(reminder, CreatedBy);

        item.Cancel(UpdatedBy);

        item.State.Should().Be(WorkItemState.Cancelled);
        item.Reminders.Should().ContainSingle()
            .Which.Status.Should().Be(ReminderStatus.Cancelled);
    }

    [Fact]
    public void Cancel_WhenAlreadyCancelled_ShouldBeIdempotent()
    {
        var item = CreateCancelled();
        item.ClearDomainEvents();

        item.Cancel("other@test.com");

        item.State.Should().Be(WorkItemState.Cancelled);
        item.UpdatedBy.Should().Be(UpdatedBy);
        item.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Cancel_Completed_ShouldThrow()
    {
        var item = CreateCompleted();

        var act = () => item.Cancel(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Completed*");
        item.State.Should().Be(WorkItemState.Completed);
    }

    [Fact]
    public void Cancel_Archived_ShouldThrow()
    {
        var item = CreateArchived();

        var act = () => item.Cancel(UpdatedBy);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Archived*");
    }
}
