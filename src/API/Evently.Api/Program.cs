using System.Diagnostics;
using System.Reflection;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Evently.Api.Endpoints;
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
using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Ticketing.Infrastructure;
using Evently.Modules.Ticketing.IntegrationEvents;
using Evently.Modules.Users.Infrastructure;
using Evently.Modules.Users.IntegrationEvents;
using Evently.ServiceDefaults;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
using Serilog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Host.UseSerilog(
    (context, loggerConfig) => loggerConfig.ReadFrom.Configuration(context.Configuration),
    writeToProviders: true);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
        context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

        string? traceId = Activity.Current?.TraceId.ToString();
        if (!string.IsNullOrWhiteSpace(traceId))
        {
            context.ProblemDetails.Extensions["traceId"] = traceId;
        }
    };
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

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
    messageBrokerSettings,
    moduleConfigureRiders: messageBrokerSettings?.ResolveTransport() == MessageBrokerTransport.Kafka
        ? [
            rider =>
            {
                KafkaSettings kafka = messageBrokerSettings.Kafka;
                rider.AddKafkaProducer<UserRegisteredIntegrationEvent>(kafka);
                rider.AddKafkaProducer<UserProfileUpdatedIntegrationEvent>(kafka);
                rider.AddKafkaProducer<EventPublishedIntegrationEvent>(kafka);
                rider.AddKafkaProducer<EventRescheduledIntegrationEvent>(kafka);
                rider.AddKafkaProducer<EventCanceledIntegrationEvent>(kafka);
                rider.AddKafkaProducer<OrderCreatedIntegrationEvent>(kafka);
                rider.AddKafkaProducer<TicketIssuedIntegrationEvent>(kafka);
                rider.AddKafkaProducer<TicketArchivedIntegrationEvent>(kafka);
            }
          ]
        : null);

builder.Services.AddApiMultiTenancy(builder.Configuration);

Uri keyCloakHealthUrl = builder.Configuration.GetKeyCloakHealthUrl();

builder.Services.AddApiHealthChecks(databaseConnectionString, redisConnectionString, keyCloakHealthUrl);

builder.Configuration.AddModuleConfiguration(
    ["users", "events", "ticketing", "attendance", "audit"],
    builder.Environment.EnvironmentName);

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

    app.MapOpenApi();
    app.MapScalarApiReference();

    if (app.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
    {
        app.ApplyMigrations();
    }
}

app.MapApiHealthChecks();

app.UseForwardedHeaders();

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
versionedGroup.MapMessagingOperationsEndpoints();

await app.RunAsync();

public partial class Program;
