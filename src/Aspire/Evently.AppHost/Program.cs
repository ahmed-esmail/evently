using Aspire.Hosting.ApplicationModel;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<ParameterResource> postgresUser = builder.AddParameter("postgres-user", secret: false);
IResourceBuilder<ParameterResource> postgresPassword = builder.AddParameter("postgres-password", secret: true);

IResourceBuilder<PostgresServerResource> postgres = builder
    .AddPostgres("postgres", postgresUser, postgresPassword)
    .WithImageTag("17-alpine")
    .WithDataVolume();

IResourceBuilder<PostgresDatabaseResource> database = postgres
    .AddDatabase("Database", databaseName: "evently");

IResourceBuilder<RedisResource> cache = builder
    .AddRedis("Cache")
    .WithImageTag("7-alpine")
    .WithDataVolume();

IResourceBuilder<ParameterResource> keycloakUser = builder.AddParameter("keycloak-user", secret: false);
IResourceBuilder<ParameterResource> keycloakPassword = builder.AddParameter("keycloak-password", secret: true);

string realmImportDirectory = Path.GetFullPath(
    Path.Combine(builder.AppHostDirectory, "..", "..", "..", ".files"));

IResourceBuilder<KeycloakResource> keycloak = builder
    .AddKeycloak("keycloak", port: 18080, adminUsername: keycloakUser, adminPassword: keycloakPassword)
    .WithImageTag("26.0")
    .WithDataVolume()
    .WithRealmImport(realmImportDirectory);

IResourceBuilder<SeqResource> seq = builder
    .AddSeq("seq")
    .WithImageTag("2024.3")
    .WithEnvironment("ACCEPT_EULA", "Y")
    .WithDataVolume();

EndpointReferenceExpression keycloakHttpUrl = keycloak.GetEndpoint("http").Property(EndpointProperty.Url);
EndpointReferenceExpression keycloakManagementUrl = keycloak.GetEndpoint("management").Property(EndpointProperty.Url);
EndpointReferenceExpression seqHttpUrl = seq.GetEndpoint("http").Property(EndpointProperty.Url);

builder
    .AddDotnetProject("evently-api", "../../API/Evently.Api/Evently.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReference(database)
    .WithReference(cache)
    .WithReference(keycloak)
    .WithReference(seq)
    .WaitFor(database)
    .WaitFor(cache)
    .WaitFor(keycloak)
    .WithEnvironment("Authentication__Audience", "account")
    .WithEnvironment(
        "Authentication__MetadataAddress",
        ReferenceExpression.Create($"{keycloakHttpUrl}/realms/evently/.well-known/openid-configuration"))
    .WithEnvironment(
        "Authentication__TokenValidationParameters__ValidIssuers__0",
        ReferenceExpression.Create($"{keycloakHttpUrl}/realms/evently"))
    .WithEnvironment("Authentication__RequireHttpsMetadata", "false")
    .WithEnvironment(
        "KeyCloak__HealthUrl",
        ReferenceExpression.Create($"{keycloakManagementUrl}/health/ready"))
    .WithEnvironment(
        "Users__KeyCloak__AdminUrl",
        ReferenceExpression.Create($"{keycloakHttpUrl}/admin/realms/evently/"))
    .WithEnvironment(
        "Users__KeyCloak__TokenUrl",
        ReferenceExpression.Create($"{keycloakHttpUrl}/realms/evently/protocol/openid-connect/token"))
    .WithEnvironment(
        "Serilog__WriteTo__1__Args__serverUrl",
        ReferenceExpression.Create($"{seqHttpUrl}"));

await using DistributedApplication app = builder.Build();

await app.RunAsync();
