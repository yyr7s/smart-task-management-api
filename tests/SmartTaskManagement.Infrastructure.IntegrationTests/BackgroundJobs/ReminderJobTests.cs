using Xunit;
using FluentAssertions;
using Hangfire;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Common.Models;
using SmartTaskManagement.Application.Features.Reminders.Commands.TriggerReminder;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Domain.Enums;
using SmartTaskManagement.Infrastructure.BackgroundJobs;
using SmartTaskManagement.Infrastructure.Data;

namespace SmartTaskManagement.Infrastructure.IntegrationTests.BackgroundJobs;

[Collection("Database")]
public class ReminderJobTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;
    private readonly ApplicationDbContext _context;
    private readonly Mock<IEmailService> _emailServiceMock = new();
    private readonly Mock<IMediator> _mediatorMock = new();
    private readonly ReminderJob _job;
    private readonly string _userId = "system";
    private Guid _tenantId;

    public ReminderJobTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
        _context = fixture.CreateDbContext();

        var dbContextFactoryMock = new Mock<IDbContextFactory<ApplicationDbContext>>();
        dbContextFactoryMock.Setup(x => x.CreateDbContext())
            .Returns(() => fixture.CreateDbContext());

        _job = new ReminderJob(
            _mediatorMock.Object,
            NullLogger<ReminderJob>.Instance,
            dbContextFactoryMock.Object,
            _emailServiceMock.Object);
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();

        _mediatorMock
            .Setup(m => m.Send(It.IsAny<TriggerReminderCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var tenant = new Tenant("Test Tenant", "Description", _userId);
        _context.Tenants.Add(tenant);
        await _context.SaveChangesAsync();
        _tenantId = tenant.Id;
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
    }

    private async Task<Reminder> SeedScheduledReminderAsync(string title)
    {
        var workItem = new WorkItem(_tenantId, title, null, WorkItemPriority.Medium, null, _userId);
        _context.WorkItems.Add(workItem);
        await _context.SaveChangesAsync();

        var reminder = new Reminder(workItem.Id, DateTime.UtcNow.AddMinutes(5), "Test Reminder", _userId);
        _context.Reminders.Add(reminder);
        await _context.SaveChangesAsync();
        return reminder;
    }

    [Fact]
    public async Task ProcessReminderAsync_WhenReminderIsScheduled_ShouldTriggerItAndSendEmail()
    {
        // Arrange
        var reminder = await SeedScheduledReminderAsync("Test Item");

        // Act
        await _job.ProcessReminderAsync(reminder.Id, JobCancellationToken.Null);

        // Assert – the job delegates the state change to the TriggerReminder command
        _mediatorMock.Verify(
            m => m.Send(It.Is<TriggerReminderCommand>(c => c.ReminderId == reminder.Id && c.ErrorMessage == null),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _emailServiceMock.Verify(
            e => e.SendReminderEmailAsync("user@example.com", "Test Item", "Test Reminder", It.IsAny<DateTime>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessReminderAsync_WhenReminderDoesNotExist_ShouldDoNothing()
    {
        // Act
        await _job.ProcessReminderAsync(Guid.NewGuid(), JobCancellationToken.Null);

        // Assert
        _mediatorMock.Verify(m => m.Send(It.IsAny<TriggerReminderCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _emailServiceMock.Verify(
            e => e.SendReminderEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessReminderAsync_WhenReminderIsNoLongerScheduled_ShouldSkipIt()
    {
        // Arrange – simulate a reminder that was already cancelled (not due for processing).
        var reminder = await SeedScheduledReminderAsync("Cancelled Item");
        reminder.Cancel(_userId);
        await _context.SaveChangesAsync();

        // Act
        await _job.ProcessReminderAsync(reminder.Id, JobCancellationToken.Null);

        // Assert
        _mediatorMock.Verify(m => m.Send(It.IsAny<TriggerReminderCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
