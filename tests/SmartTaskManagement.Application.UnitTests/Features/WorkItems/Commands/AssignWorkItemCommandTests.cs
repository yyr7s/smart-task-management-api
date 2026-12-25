using FluentAssertions;
using FluentValidation.TestHelper;
using Moq;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Features.WorkItems.Commands.AssignWorkItem;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using Xunit;

namespace SmartTaskManagement.Application.UnitTests.Features.WorkItems.Commands;

public class AssignWorkItemCommandTests
{
    private const string UserId = "user-id";

    private readonly Mock<IWorkItemRepository> _workItemRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly AssignWorkItemCommandHandler _handler;
    private readonly AssignWorkItemCommandValidator _validator = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public AssignWorkItemCommandTests()
    {
        _handler = new AssignWorkItemCommandHandler(
            _workItemRepositoryMock.Object,
            _userRepositoryMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object);

        _currentUserServiceMock.Setup(x => x.UserId).Returns(UserId);
        _currentUserServiceMock.Setup(x => x.TenantId).Returns(_tenantId);
    }

    private WorkItem SetupWorkItem(Guid? tenantId = null)
    {
        var item = new WorkItem(tenantId ?? _tenantId, "Test WorkItem", null,
            WorkItemPriority.Medium, null, UserId);

        _workItemRepositoryMock.Setup(x => x.GetByIdAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        return item;
    }

    [Fact]
    public async Task Handle_ValidAssigneeInSameTenant_ShouldAssignAndPersist()
    {
        // Arrange
        var item = SetupWorkItem();
        var assigneeId = Guid.NewGuid();
        _userRepositoryMock
            .Setup(x => x.IsActiveUserInTenantAsync(assigneeId, _tenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = item.Id, AssigneeUserId = assigneeId },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        item.AssignedToUserId.Should().Be(assigneeId);
        item.UpdatedBy.Should().Be(UserId);

        _workItemRepositoryMock.Verify(x => x.UpdateAsync(item, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(x => x.DispatchDomainEventsAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_NoAssignee_ShouldUnassign()
    {
        // Arrange
        var item = SetupWorkItem();
        item.AssignTo(Guid.NewGuid(), UserId);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = item.Id, AssigneeUserId = null },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        item.AssignedToUserId.Should().BeNull();

        _userRepositoryMock.Verify(
            x => x.IsActiveUserInTenantAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_AssigneeNotInTenantOrInactive_ShouldFailAndNotPersist()
    {
        // Arrange
        var item = SetupWorkItem();
        var assigneeId = Guid.NewGuid();
        _userRepositoryMock
            .Setup(x => x.IsActiveUserInTenantAsync(assigneeId, _tenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = item.Id, AssigneeUserId = assigneeId },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("active user in the same tenant");
        item.AssignedToUserId.Should().BeNull();

        _workItemRepositoryMock.Verify(
            x => x.UpdateAsync(It.IsAny<WorkItem>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WorkItemNotFound_ShouldReturnFailure()
    {
        // Arrange
        _workItemRepositoryMock
            .Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WorkItem)null!);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = Guid.NewGuid(), AssigneeUserId = Guid.NewGuid() },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("not found");
    }

    [Fact]
    public async Task Handle_WorkItemInAnotherTenant_ShouldReturnAccessDenied()
    {
        // Arrange
        var item = SetupWorkItem(tenantId: Guid.NewGuid());
        var assigneeId = Guid.NewGuid();

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = item.Id, AssigneeUserId = assigneeId },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Access denied");
        item.AssignedToUserId.Should().BeNull();

        _userRepositoryMock.Verify(
            x => x.IsActiveUserInTenantAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _workItemRepositoryMock.Verify(
            x => x.UpdateAsync(It.IsAny<WorkItem>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_CompletedWorkItem_ShouldReturnDomainFailure()
    {
        // Arrange
        var item = SetupWorkItem();
        item.Start(UserId);
        item.Complete(UserId);
        var assigneeId = Guid.NewGuid();
        _userRepositoryMock
            .Setup(x => x.IsActiveUserInTenantAsync(assigneeId, _tenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = item.Id, AssigneeUserId = assigneeId },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Completed");
        item.AssignedToUserId.Should().BeNull();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_NotAuthenticated_ShouldReturnFailure()
    {
        // Arrange
        _currentUserServiceMock.Setup(x => x.UserId).Returns((string)null!);

        // Act
        var result = await _handler.Handle(
            new AssignWorkItemCommand { Id = Guid.NewGuid(), AssigneeUserId = Guid.NewGuid() },
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("not authenticated");
    }

    [Fact]
    public void Validator_EmptyAssigneeGuid_ShouldHaveValidationError()
    {
        var command = new AssignWorkItemCommand { Id = Guid.NewGuid(), AssigneeUserId = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.AssigneeUserId);
    }

    [Fact]
    public void Validator_NullAssignee_ShouldNotHaveValidationError()
    {
        var command = new AssignWorkItemCommand { Id = Guid.NewGuid(), AssigneeUserId = null };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_EmptyId_ShouldHaveValidationError()
    {
        var command = new AssignWorkItemCommand { Id = Guid.Empty, AssigneeUserId = null };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id);
    }
}
