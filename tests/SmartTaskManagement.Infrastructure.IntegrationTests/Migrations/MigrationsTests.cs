using Xunit;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartTaskManagement.Infrastructure.Data;

namespace SmartTaskManagement.Infrastructure.IntegrationTests.Migrations;

/// <summary>
/// Verifies that the EF Core migration chain can be applied to a brand-new,
/// empty PostgreSQL database (the same thing that happens on a fresh deployment).
/// </summary>
[Collection("Database")]
public class MigrationsTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;
    private readonly string _databaseName = $"migration_check_{Guid.NewGuid():N}";
    private string _adminConnectionString = null!;
    private string _freshConnectionString = null!;

    public MigrationsTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _adminConnectionString = _fixture.ConnectionString;

        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = _databaseName };
        _freshConnectionString = builder.ConnectionString;

        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", admin);
        await create.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    private ApplicationDbContext CreateFreshContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_freshConnectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task MigrateAsync_OnEmptyDatabase_AppliesAllMigrationsAndIsIdempotent()
    {
        await using var context = CreateFreshContext();

        // Act – the database starts empty, so every migration is pending.
        var pendingBefore = (await context.Database.GetPendingMigrationsAsync()).ToList();
        pendingBefore.Should().NotBeEmpty();

        await context.Database.MigrateAsync();

        var pendingAfter = (await context.Database.GetPendingMigrationsAsync()).ToList();
        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();

        // Assert – everything is applied, including the assignment migration.
        pendingAfter.Should().BeEmpty();
        applied.Should().BeEquivalentTo(pendingBefore);
        applied.Should().Contain(m => m.EndsWith("AddWorkItemAssignment"));

        // Running the migration again must be a harmless no-op.
        await context.Database.MigrateAsync();
        (await context.Database.GetAppliedMigrationsAsync()).Should().BeEquivalentTo(applied);

        // The schema really exists and uses PostgreSQL-specific types.
        var tables = new List<string>();
        await using (var command = context.Database.GetDbConnection().CreateCommand())
        {
            await context.Database.OpenConnectionAsync();
            command.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        tables.Should().Contain(new[]
        {
            "work_items", "tenants", "application_users", "refresh_tokens", "reminders", "audit_logs", "__EFMigrationsHistory"
        });

        await using (var command = context.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText = "SELECT data_type FROM information_schema.columns WHERE table_name = 'work_items' AND column_name = 'Tags'";
            var tagsType = (string?)await command.ExecuteScalarAsync();
            tagsType.Should().Be("jsonb");
        }

        await using (var command = context.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText = "SELECT data_type FROM information_schema.columns WHERE table_name = 'work_items' AND column_name = 'AssignedToUserId'";
            var assigneeType = (string?)await command.ExecuteScalarAsync();
            assigneeType.Should().Be("uuid");
        }

        await context.Database.CloseConnectionAsync();
    }

    [Fact]
    public async Task MigrateAsync_ShouldCreateIndexesIncludingTheAssignmentIndex()
    {
        await using var context = CreateFreshContext();
        await context.Database.MigrateAsync();

        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT indexname FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'work_items'";
        var indexes = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                indexes.Add(reader.GetString(0));
            }
        }

        indexes.Should().Contain(new[]
        {
            "IX_work_items_TenantId_AssignedToUserId",
            "IX_work_items_TenantId_State",
            "IX_work_items_State",
            "IX_work_items_TenantId_DueDateUtc"
        });
    }
}
