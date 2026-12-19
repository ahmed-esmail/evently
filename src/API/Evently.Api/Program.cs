using System.Reflection;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Evently.Api.Extensions;
using Evently.Api.Middleware;
using Evently.Api.OpenTelemetry;
using Evently.Common.Application;
using Evently.Common.Infrastructure;
using Evently.Common.Infrastructure.Configuration;
using Evently.Common.Infrastructure.EventBus;
using Evently.Common.Presentation.Endpoints;
using Evently.Modules.Attendance.Infrastructure;
using Evently.Modules.Audit.Infrastructure;
using Evently.Modules.Events.Infrastructure;
using Evently.Modules.Ticketing.Infrastructure;
using Evently.Modules.Users.Infrastructure;
using Evently.ServiceDefaults;
using Scalar.AspNetCore;
using Serilog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Host.UseSerilog((context, loggerConfig) => loggerConfig.ReadFrom.Configuration(context.Configuration));

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerDocumentation();
builder.Services.AddEventlyApiVersioning();
builder.Services.AddApiCors(builder.Configuration);
builder.Services.AddApiResponseCompression();
builder.Services.AddGracefulShutdown(builder.Configuration);
builder.Services.AddApiRateLimiting(builder.Configuration);

Assembly[] moduleApplicationAssemblies = [
    Evently.Modules.Users.Application.AssemblyReference.Assembly,
    Evently.Modules.Events.Application.AssemblyReference.Assembly,
    Evently.Modules.Ticketing.Application.AssemblyReference.Assembly,
    Evently.Modules.Attendance.Application.AssemblyReference.Assembly,
    Evently.Modules.Audit.Application.AssemblyReference.Assembly];

builder.Services.AddApplication(moduleApplicationAssemblies);

string databaseConnectionString = builder.Configuration.GetConnectionStringOrThrow("Database");
string redisConnectionString = builder.Configuration.GetConnectionStringOrThrow("Cache");

MessageBrokerSettings? messageBrokerSettings = builder.Configuration
    .GetSection(MessageBrokerSettings.SectionName)
    .Get<MessageBrokerSettings>();

builder.Services.AddInfrastructure(
    DiagnosticsConfig.ServiceName,
    [
        EventsModule.ConfigureConsumers(redisConnectionString),
        TicketingModule.ConfigureConsumers,
        AttendanceModule.ConfigureConsumers,
        AuditModule.ConfigureConsumers
    ],
    databaseConnectionString,
    redisConnectionString,
    messageBrokerSettings);

builder.Services.AddApiMultiTenancy(builder.Configuration);

Uri keyCloakHealthUrl = builder.Configuration.GetKeyCloakHealthUrl();

builder.Services.AddApiHealthChecks(databaseConnectionString, redisConnectionString, keyCloakHealthUrl);

builder.Configuration.AddModuleConfiguration(["users", "events", "ticketing", "attendance", "audit"]);

builder.Services.AddEventsModule(builder.Configuration);

builder.Services.AddUsersModule(builder.Configuration);

builder.Services.AddTicketingModule(builder.Configuration);

builder.Services.AddAttendanceModule(builder.Configuration);

builder.Services.AddAuditModule(builder.Configuration);

WebApplication app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    app.MapOpenApi().WithDocumentPerVersion();
    app.MapScalarApiReference();

    if (app.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
    {
        app.ApplyMigrations();
    }
}

app.MapApiHealthChecks();

app.UseCorrelationId();

app.UseSecurityHeaders();

app.UseResponseCompression();

app.UseCors(CorsExtensions.DefaultPolicyName);

app.UseLogContext();

app.UseSerilogRequestLogging();

app.UseExceptionHandler();

app.UseAuthentication();

app.UseTenantResolution();

app.UseAuthorization();

app.UseRateLimiter();

ApiVersionSet apiVersionSet = app.NewApiVersionSet()
    .HasApiVersion(new ApiVersion(1))
    .ReportApiVersions()
    .Build();

RouteGroupBuilder versionedGroup = app
    .MapGroup(string.Empty)
    .WithApiVersionSet(apiVersionSet);

app.MapEndpoints(versionedGroup);

await app.RunAsync();

public partial class Program;
