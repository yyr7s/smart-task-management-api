using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Respawn;
using SmartTaskManagement.Infrastructure.Data;
using Testcontainers.PostgreSql;

namespace SmartTaskManagement.API.IntegrationTests.WebApplicationFactory;

/// <summary>
/// Boots the real API (Program.cs) against a throw-away PostgreSQL container.
/// Nothing is faked: real JWT authentication, real EF Core migrations, real jsonb queries.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string HangfireDatabase = "Hangfire";
    private readonly PostgreSqlContainer _container;
    private Respawner _respawner = null!;
    private NpgsqlConnection _dbConnection = null!;

    public CustomWebApplicationFactory()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("SmartTaskManagement_Test")
            .WithUsername("postgres")
            .WithPassword("testpassword")
            .WithCleanUp(true)
            .Build();
    }

    private string HangfireConnectionString =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = HangfireDatabase }.ConnectionString;

    private readonly Dictionary<string, string?> _originalEnvironment = new();

    /// <summary>
    /// Values that replace the developer-machine configuration (appsettings.Development.json,
    /// user secrets) while the test host runs.
    /// </summary>
    private Dictionary<string, string?> BuildConfigurationOverrides() => new()
    {
        ["ConnectionStrings:DefaultConnection"] = _container.GetConnectionString(),
        ["ConnectionStrings:HangfireConnection"] = HangfireConnectionString,
        ["Jwt:SigningKey"] = "integration-tests-only-signing-key-change-me-0123456789abcdef",
        ["Jwt:Issuer"] = "SmartTaskManagement.Tests",
        ["Jwt:Audience"] = "SmartTaskManagement.Tests",
        // Every request in this suite comes from the same in-process client,
        // so the production 100 req/min limit would be hit by the suite itself.
        ["RateLimiting:PermitLimit"] = "100000",
        ["RateLimiting:QueueLimit"] = "0"
    };

    /// <summary>
    /// Program.cs reads the connection strings, JWT settings and rate-limit settings eagerly while
    /// registering services — that happens before WebApplicationFactory's ConfigureAppConfiguration
    /// callbacks are applied, so an in-memory provider alone is too late. Environment variables are
    /// part of WebApplication.CreateBuilder's configuration from the start, so publishing the
    /// overrides as environment variables (set after the container has started and before the host
    /// is built on first access to Services) makes the real Program.cs pick them up. The previous
    /// values are restored on disposal.
    /// </summary>
    private void PublishEnvironmentOverrides()
    {
        foreach (var (key, value) in BuildConfigurationOverrides())
        {
            var variable = key.Replace(":", "__");
            if (!_originalEnvironment.ContainsKey(variable))
            {
                _originalEnvironment[variable] = Environment.GetEnvironmentVariable(variable);
            }

            Environment.SetEnvironmentVariable(variable, value);
        }
    }

    private void RestoreEnvironmentOverrides()
    {
        foreach (var (variable, value) in _originalEnvironment)
        {
            Environment.SetEnvironmentVariable(variable, value);
        }

        _originalEnvironment.Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The WebApplicationFactory tries to guess the content root through the test manifest.
        // Resolving it explicitly keeps the tests runnable from any test runner / CI agent.
        builder.UseContentRoot(ResolveApiContentRoot());
        builder.UseEnvironment("Development");

        // Also register the values as an in-memory source for anything resolved after the host
        // has been built. The eager reads in Program.cs are covered by PublishEnvironmentOverrides.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(BuildConfigurationOverrides());
        });

        builder.ConfigureTestServices(services =>
        {
            // Expose the test-only fault controller so unhandled exceptions can be
            // raised from inside the real middleware pipeline.
            services.AddControllers().AddApplicationPart(typeof(TestFaultController).Assembly);
        });
    }

    private static string ResolveApiContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SmartTaskManagement.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("Could not locate SmartTaskManagement.sln above " + AppContext.BaseDirectory);
        }

        return Path.Combine(directory.FullName, "src", "SmartTaskManagement.API");
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        PublishEnvironmentOverrides();

        try
        {
            // Hangfire lives in its own database so that Respawn only cleans application tables.
        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var cmd = new NpgsqlCommand("CREATE DATABASE \"" + HangfireDatabase + "\";", connection);
            await cmd.ExecuteNonQueryAsync();
        }

        // Build the host (runs Program.cs: applies migrations and seeds the default workspace),
        // then make sure the schema is up to date.
        using (var scope = Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbContext.Database.MigrateAsync();
        }

        _dbConnection = new NpgsqlConnection(_container.GetConnectionString());
        await _dbConnection.OpenAsync();
        _respawner = await Respawner.CreateAsync(_dbConnection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = new[] { "public" },
            TablesToIgnore = new[] { new Respawn.Graph.Table("__EFMigrationsHistory") }
        });
        }
        catch
        {
            RestoreEnvironmentOverrides();
            throw;
        }
    }

    /// <summary>
    /// Removes all rows from the application database (schema and migration history stay intact).
    /// Called before every test so tests never see each other's data.
    /// </summary>
    public async Task ResetDatabaseAsync()
    {
        await _respawner.ResetAsync(_dbConnection);
    }

    public new async Task DisposeAsync()
    {
        try
        {
            if (_dbConnection is not null)
            {
                await _dbConnection.DisposeAsync();
            }

            await base.DisposeAsync();
        }
        finally
        {
            await _container.DisposeAsync();
            RestoreEnvironmentOverrides();
        }
    }
}
