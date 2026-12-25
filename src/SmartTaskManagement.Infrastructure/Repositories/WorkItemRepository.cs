using Microsoft.EntityFrameworkCore;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Common.Models;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using SmartTaskManagement.Infrastructure.Data;
using System.Text.Json;

namespace SmartTaskManagement.Infrastructure.Repositories;

public class WorkItemRepository : GenericRepository<WorkItem>, IWorkItemRepository
{
    public WorkItemRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<PaginatedResult<WorkItem>> GetByTenantIdAsync(
        Guid tenantId,
        PaginationRequest pagination,
        SortingRequest? sorting = null,
        FilteringRequest? filtering = null,
        CancellationToken cancellationToken = default)
    {
        // Start with base query
        var query = _context.WorkItems
            .Include(w => w.Reminders)
            .Where(w => w.TenantId == tenantId);

        // Apply filtering
        if (filtering?.IsSpecified == true)
        {
            query = ApplyFiltering(query, filtering);
        }

        // Get total count before pagination
        var totalCount = await query.CountAsync(cancellationToken);

        // Apply sorting
        if (sorting?.IsSpecified == true)
        {
            query = ApplySorting(query, sorting);
        }
        else
        {
            // Default sorting by creation date (newest first)
            query = query.OrderByDescending(w => w.CreatedAtUtc);
        }

        // Apply pagination
        var items = await query
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<WorkItem>.Create(items, pagination.PageNumber, pagination.PageSize, totalCount);
    }

    public async Task<IReadOnlyList<WorkItem>> GetByStateAsync(
        Guid tenantId,
        WorkItemState state,
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkItems
            .Where(w => w.TenantId == tenantId && w.State == state)
            .OrderByDescending(w => w.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkItem>> GetOverdueAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return await _context.WorkItems
            .Where(w => w.TenantId == tenantId &&
                       w.DueDateUtc.HasValue &&
                       w.DueDateUtc.Value < now &&
                       w.State != WorkItemState.Completed &&
                       w.State != WorkItemState.Archived &&
                       w.State != WorkItemState.Cancelled)
            .OrderBy(w => w.DueDateUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkItem>> GetWithRemindersDueSoonAsync(
        Guid tenantId,
        DateTime cutoffDate,
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkItems
            .Include(w => w.Reminders)
            .Where(w => w.TenantId == tenantId &&
                       w.Reminders.Any(r => 
                           r.Status == ReminderStatus.Scheduled &&
                           r.ReminderDateUtc <= cutoffDate))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsTitleUniqueAsync(
        Guid tenantId,
        string title,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.WorkItems
            .Where(w => w.TenantId == tenantId &&
                       w.Title.ToLower() == title.ToLower());

        if (excludeId.HasValue)
        {
            query = query.Where(w => w.Id != excludeId.Value);
        }

        return !await query.AnyAsync(cancellationToken);
    }

    private IQueryable<WorkItem> ApplyFiltering(IQueryable<WorkItem> query, FilteringRequest filtering)
    {
        return filtering.Field.ToLower() switch
        {
            "title" => filtering.Operator switch
            {
                FilteringRequest.FilterOperator.Contains => 
                    query.Where(w => w.Title.Contains(filtering.Value)),
                FilteringRequest.FilterOperator.StartsWith => 
                    query.Where(w => w.Title.StartsWith(filtering.Value)),
                FilteringRequest.FilterOperator.Equals => 
                    query.Where(w => w.Title == filtering.Value),
                _ => query
            },
            "state" => Enum.TryParse<WorkItemState>(filtering.Value, ignoreCase: true, out var state)
                ? query.Where(w => w.State == state)
                : query,
            "priority" => Enum.TryParse<WorkItemPriority>(filtering.Value, ignoreCase: true, out var priority)
                ? query.Where(w => w.Priority == priority)
                : query,
            "duedate" => DateTime.TryParse(filtering.Value, out var dueDate)
                ? filtering.Operator switch
                {
                    FilteringRequest.FilterOperator.GreaterThan => 
                        query.Where(w => w.DueDateUtc > dueDate),
                    FilteringRequest.FilterOperator.LessThan => 
                        query.Where(w => w.DueDateUtc < dueDate),
                    FilteringRequest.FilterOperator.Equals => 
                        query.Where(w => w.DueDateUtc == dueDate),
                    _ => query
                }
                : query,
            // Exact (case-sensitive) tag match: "urgent" must not match "urgent-2".
            // Tags are stored as jsonb; JsonContains translates to the @> containment operator,
            // which compares whole elements. String methods such as ToLower()/ILike/Contains
            // are not translated for jsonb array elements by the Npgsql provider.
            "tag" or "tags" => string.IsNullOrWhiteSpace(filtering.Value)
                ? query
                : ApplyTagFilter(query, filtering.Value.Trim()),
            // Assignee filter: a user id, or "unassigned"/"null" for work items without an assignee
            "assignedto" or "assignedtouserid" or "assignee" or "assigneeid" => ApplyAssigneeFilter(query, filtering),
            _ => query
        };
    }

    private static IQueryable<WorkItem> ApplyAssigneeFilter(IQueryable<WorkItem> query, FilteringRequest filtering)
    {
        if (filtering.Operator != FilteringRequest.FilterOperator.Equals &&
            filtering.Operator != FilteringRequest.FilterOperator.Contains)
            return query;

        var value = filtering.Value?.Trim() ?? string.Empty;

        if (value.Equals("unassigned", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("null", StringComparison.OrdinalIgnoreCase))
            return query.Where(w => w.AssignedToUserId == null);

        // A value that is neither "unassigned" nor a user id can never match an assignee.
        return Guid.TryParse(value, out var assigneeId)
            ? query.Where(w => w.AssignedToUserId == assigneeId)
            : query.Where(w => false);
    }

    private static IQueryable<WorkItem> ApplyTagFilter(IQueryable<WorkItem> query, string tag)
    {
        var containment = JsonSerializer.Serialize(new[] { tag });
        return query.Where(w => EF.Functions.JsonContains(w.Tags, containment));
    }

    private IQueryable<WorkItem> ApplySorting(IQueryable<WorkItem> query, SortingRequest sorting)
    {
        var direction = sorting.Direction == SortingRequest.SortDirection.Ascending
            ? "asc"
            : "desc";

        return sorting.SortBy.ToLower() switch
        {
            "title" => direction == "asc"
                ? query.OrderBy(w => w.Title)
                : query.OrderByDescending(w => w.Title),
            "priority" => direction == "asc"
                ? query.OrderBy(w => w.Priority)
                : query.OrderByDescending(w => w.Priority),
            "duedate" => direction == "asc"
                ? query.OrderBy(w => w.DueDateUtc)
                : query.OrderByDescending(w => w.DueDateUtc),
            "createdat" => direction == "asc"
                ? query.OrderBy(w => w.CreatedAtUtc)
                : query.OrderByDescending(w => w.CreatedAtUtc),
            "state" => direction == "asc"
                ? query.OrderBy(w => w.State)
                : query.OrderByDescending(w => w.State),
            _ => query.OrderByDescending(w => w.CreatedAtUtc)
        };
    }
}
