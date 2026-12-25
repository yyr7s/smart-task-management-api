using System.Security.Claims;
using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SendGrid;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Infrastructure.Authentication;
using SmartTaskManagement.Infrastructure.BackgroundJobs;
using SmartTaskManagement.Infrastructure.Data;
using SmartTaskManagement.Infrastructure.Repositories;
using SmartTaskManagement.Infrastructure.Services;

namespace SmartTaskManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDatabase(configuration);
        services.AddRepositories();
        services.AddAuthentication(configuration);
        services.AddBackgroundJobs(configuration);
        services.AddInfrastructureServices();
        services.AddHttpContextAccessor();
        return services;
    }

    private static void AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        services.AddDbContextFactory<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<ApplicationDbContext>(sp =>
            sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext());
    }

    private static void AddRepositories(this IServiceCollection services)
    {
        services.AddScoped(typeof(IRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IWorkItemRepository, WorkItemRepository>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
    }

    private static void AddAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection(JwtSettings.SectionName);
        var jwtSettings = jwtSection.Get<JwtSettings>() ?? new JwtSettings();

        if (string.IsNullOrWhiteSpace(jwtSettings.SigningKey) ||
            Encoding.UTF8.GetByteCount(jwtSettings.SigningKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured. Set a key of at least 32 bytes using " +
                "dotnet user-secrets (development) or the Jwt__SigningKey environment variable.");
        }

        services.Configure<JwtSettings>(jwtSection);
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey));

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtSettings.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtSettings.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(jwtSettings.ClockSkewSeconds),
                NameClaimType = ClaimTypes.NameIdentifier,
                RoleClaimType = ClaimTypes.Role
            };
            options.EventsType = typeof(JwtBearerEventsHandler);
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy("Admin", policy => policy.RequireRole("Admin"));
            options.AddPolicy("User", policy => policy.RequireRole("User", "Admin"));
            options.AddPolicy("TenantAccess", policy =>
                policy.RequireAssertion(context =>
                {
                    var tenantId = context.User.FindFirst("tenantId")?.Value;
                    return !string.IsNullOrEmpty(tenantId);
                }));
        });

        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<JwtBearerEventsHandler>();
    }

    private static void AddBackgroundJobs(this IServiceCollection services, IConfiguration configuration)
    {
        var hangfireConnectionString = configuration.GetConnectionString("HangfireConnection")
            ?? configuration.GetConnectionString("DefaultConnection");

        /*
    Source - https://stackoverflow.com/a/78529481
    Posted by Sergey M.
    Retrieved 2026-02-11, License - CC BY-SA 4.0 */
        services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnectionString))
    );


        services.AddHangfireServer(options =>
        {
            options.WorkerCount = Environment.ProcessorCount * 2;
            options.Queues = new[] { "default", "reminders", "emails" };
            options.SchedulePollingInterval = TimeSpan.FromSeconds(15);
        });

        services.AddScoped<IBackgroundJobService, HangfireBackgroundJobService>();
        services.AddScoped<ReminderJob>();
        services.AddScoped<DueRemindersCheckJob>();
        services.AddSingleton<HangfireDashboardAuthorizationFilter>();
    }

    private static void AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IDateTimeService, DateTimeService>();
        services.AddScoped<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();

        services.Configure<EmailSettings>(options =>
            options.SendGridApiKey = Environment.GetEnvironmentVariable("SENDGRID_API_KEY") ?? string.Empty);

        services.AddSingleton<ISendGridClient>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<EmailSettings>>().Value;
            return new SendGridClient(settings.SendGridApiKey);
        });

        services.AddScoped<IEmailService, EmailService>();
    }

    public static async Task SeedDatabaseAsync(this IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // await context.Database.MigrateAsync();
        await ApplicationDbContextSeed.SeedAsync(context);
    }
}

public class EmailSettings
{
    public string FromEmail { get; set; } = "noreply@smarttaskmanagement.com";
    public string FromName { get; set; } = "Smart Task Management";
    public string SendGridApiKey { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}
