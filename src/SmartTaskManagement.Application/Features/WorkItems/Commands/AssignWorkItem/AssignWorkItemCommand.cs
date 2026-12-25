using FluentValidation;
using MediatR;
using SmartTaskManagement.Application.Common.Behaviors;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Common.Models;

namespace SmartTaskManagement.Application.Features.WorkItems.Commands.AssignWorkItem;

/// <summary>
/// Assigns a work item to a user of the same tenant, or removes the assignee when
/// <see cref="AssigneeUserId"/> is null.
/// </summary>
[Authorize("User")]
[Transactional]
public class AssignWorkItemCommand : IRequest<Result>
{
    public Guid Id { get; set; }

    /// <summary>Target assignee user ID. Null removes the current assignee.</summary>
    public Guid? AssigneeUserId { get; set; }
}

public class AssignWorkItemCommandHandler : IRequestHandler<AssignWorkItemCommand, Result>
{
    private readonly IWorkItemRepository _workItemRepository;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public AssignWorkItemCommandHandler(
        IWorkItemRepository workItemRepository,
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _workItemRepository = workItemRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> Handle(
        AssignWorkItemCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        var tenantId = _currentUserService.TenantId;

        if (string.IsNullOrEmpty(userId) || !tenantId.HasValue)
            return Result.Failure("User not authenticated or tenant not found");

        var workItem = await _workItemRepository.GetByIdAsync(request.Id, cancellationToken);

        if (workItem == null)
            return Result.Failure("Work item not found");

        // Check tenant access
        if (workItem.TenantId != tenantId.Value)
            return Result.Failure("Access denied");

        try
        {
            if (request.AssigneeUserId.HasValue)
            {
                // The assignee must be an active user of the caller's tenant
                var isAssigneeValid = await _userRepository.IsActiveUserInTenantAsync(
                    request.AssigneeUserId.Value,
                    tenantId.Value,
                    cancellationToken);

                if (!isAssigneeValid)
                    return Result.Failure("Assignee must be an active user in the same tenant");

                workItem.AssignTo(request.AssigneeUserId.Value, userId);
            }
            else
            {
                workItem.Unassign(userId);
            }
        }
        catch (InvalidOperationException ex)
        {
            return Result.Failure(ex.Message);
        }

        await _workItemRepository.UpdateAsync(workItem, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _unitOfWork.DispatchDomainEventsAsync(cancellationToken);

        return Result.Success();
    }
}

public class AssignWorkItemCommandValidator : AbstractValidator<AssignWorkItemCommand>
{
    public AssignWorkItemCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Work item ID is required");

        RuleFor(x => x.AssigneeUserId)
            .NotEqual(Guid.Empty)
            .When(x => x.AssigneeUserId.HasValue)
            .WithMessage("Assignee user ID cannot be empty");
    }
}
