using SmartTaskManagement.Application.Features.Reminders.Dtos;
using SmartTaskManagement.Application.Features.Tenants.Dtos;
using SmartTaskManagement.Application.Features.WorkItems.Dtos;
using SmartTaskManagement.Domain.Entities;

namespace SmartTaskManagement.Application.Mappings;

/// <summary>
/// Explicit entity projections. These replace AutoMapper so mapping behavior is
/// transparent and the project has no dependency on a commercially licensed mapper.
/// </summary>
public static class EntityMappings
{
    public static WorkItemDto ToDto(this WorkItem workItem) => new()
    {
        Id = workItem.Id,
        TenantId = workItem.TenantId,
        Title = workItem.Title,
        Description = workItem.Description,
        State = workItem.State,
        Priority = workItem.Priority,
        DueDateUtc = workItem.DueDateUtc,
        CompletedAtUtc = workItem.CompletedAtUtc,
        EstimatedHours = workItem.EstimatedHours,
        ActualHours = workItem.ActualHours,
        AssignedToUserId = workItem.AssignedToUserId,
        Tags = workItem.Tags.ToList(),
        CreatedAtUtc = workItem.CreatedAtUtc,
        CreatedBy = workItem.CreatedBy,
        UpdatedAtUtc = workItem.UpdatedAtUtc,
        UpdatedBy = workItem.UpdatedBy
    };

    public static ReminderDto ToDto(this Reminder reminder) => new()
    {
        Id = reminder.Id,
        WorkItemId = reminder.WorkItemId,
        WorkItemTitle = reminder.WorkItem?.Title ?? string.Empty,
        ReminderDateUtc = reminder.ReminderDateUtc,
        Message = reminder.Message,
        Status = reminder.Status,
        TriggeredAtUtc = reminder.TriggeredAtUtc,
        ErrorMessage = reminder.ErrorMessage,
        CreatedAtUtc = reminder.CreatedAtUtc,
        CreatedBy = reminder.CreatedBy,
        UpdatedAtUtc = reminder.UpdatedAtUtc,
        UpdatedBy = reminder.UpdatedBy,
        IsPending = reminder.IsPending(),
        IsDue = reminder.IsDue()
    };

    public static TenantDto ToDto(this Tenant tenant) => new()
    {
        Id = tenant.Id,
        Name = tenant.Name,
        Description = tenant.Description,
        IsActive = tenant.IsActive,
        CreatedAtUtc = tenant.CreatedAtUtc,
        CreatedBy = tenant.CreatedBy,
        UpdatedAtUtc = tenant.UpdatedAtUtc,
        UpdatedBy = tenant.UpdatedBy,
        DeletedAtUtc = tenant.DeletedAtUtc,
        DeletedBy = tenant.DeletedBy,
        IsDeleted = tenant.IsDeleted
    };
}
