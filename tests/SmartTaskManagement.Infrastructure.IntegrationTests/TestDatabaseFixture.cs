using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Respawn;
using SmartTaskManagement.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace SmartTaskManagement.Infrastructure.IntegrationTests;

/// <summary>
/// Starts one real PostgreSQL container per test collection, applies the EF Core
/// migrations to it and provides Respawn-based cleanup between tests.
/// </summary>
public sealed class TestDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container;
    private Respawner _respawner = null!;
    private NpgsqlConnection _dbConnection = null!;

    public string ConnectionString { get; private set; } = null!;

    public TestDatabaseFixture()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("SmartTaskManagement_Test")
            .WithUsername("postgres")
            .WithPassword("testpassword")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        // Apply every EF Core migration to the freshly started container.
        await using (var context = CreateDbContext())
        {
            await context.Database.MigrateAsync();
        }

        // Respawn deletes rows (not the schema), so the EF migration history table
        // must be preserved – otherwise later tests would try to re-apply migrations.
        _dbConnection = new NpgsqlConnection(ConnectionString);
        await _dbConnection.OpenAsync();
        _respawner = await Respawner.CreateAsync(_dbConnection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = new[] { "public" },
            TablesToIgnore = new[] { new Respawn.Graph.Table("__EFMigrationsHistory") }
        });
    }

    /// <summary>
    /// Creates a brand-new DbContext on its own connection, using the container's connection string.
    /// </summary>
    public ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    public async Task ResetDatabaseAsync()
    {
        if (_respawner != null && _dbConnection != null)
        {
            await _respawner.ResetAsync(_dbConnection);
        }
    }

    public async Task DisposeAsync()
    {
        await _dbConnection.CloseAsync();
        await _dbConnection.DisposeAsync();
        await _container.DisposeAsync();
    }
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<TestDatabaseFixture> { }
