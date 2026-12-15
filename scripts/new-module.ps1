<#
.SYNOPSIS
    Scaffolds a new Clean Architecture module inside Evently.

.DESCRIPTION
    Generates Domain, Application, Infrastructure, Presentation, IntegrationEvents,
    UnitTests, and ArchitectureTests projects under src/Modules/<Name>/ following
    Evently's Modular Monolith conventions, Central Package Management, and
    strict analyzer rules, then registers all projects in Evently.sln and Evently.CI.slnf.

.EXAMPLE
    ./scripts/new-module.ps1 -Name Notifications
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Z][A-Za-z0-9]+$')]
    [string]$Name
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$moduleRoot = Join-Path $repoRoot "src/Modules/$Name"
$schemaName = $Name.ToLowerInvariant()

if (Test-Path $moduleRoot) {
    throw "Module '$Name' already exists at $moduleRoot."
}

function Write-Utf8File {
    param([string]$Path, [string]$Content)
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    [System.IO.File]::WriteAllText($Path, $Content.TrimStart("`r", "`n"), [System.Text.UTF8Encoding]::new($false))
}

$projects = @(
    "src\Modules\$Name\Evently.Modules.$Name.Domain\Evently.Modules.$Name.Domain.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.Application\Evently.Modules.$Name.Application.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.IntegrationEvents\Evently.Modules.$Name.IntegrationEvents.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.Presentation\Evently.Modules.$Name.Presentation.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.Infrastructure\Evently.Modules.$Name.Infrastructure.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.UnitTests\Evently.Modules.$Name.UnitTests.csproj"
    "src\Modules\$Name\Evently.Modules.$Name.ArchitectureTests\Evently.Modules.$Name.ArchitectureTests.csproj"
)

# 1. Domain
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Domain/Evently.Modules.$Name.Domain.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Domain\Evently.Common.Domain.csproj" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Domain/AssemblyReference.cs") @"
using System.Reflection;

namespace Evently.Modules.$Name.Domain;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
"@

# 2. Application
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Application/Evently.Modules.$Name.Application.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Application\Evently.Common.Application.csproj" />
    <ProjectReference Include="..\Evently.Modules.$Name.Domain\Evently.Modules.$Name.Domain.csproj" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Application/AssemblyReference.cs") @"
using System.Reflection;

namespace Evently.Modules.$Name.Application;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Application/Abstractions/Data/IUnitOfWork.cs") @"
namespace Evently.Modules.$Name.Application.Abstractions.Data;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
"@

# 3. IntegrationEvents
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.IntegrationEvents/Evently.Modules.$Name.IntegrationEvents.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Application\Evently.Common.Application.csproj" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.IntegrationEvents/AssemblyReference.cs") @"
using System.Reflection;

namespace Evently.Modules.$Name.IntegrationEvents;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
"@

# 4. Presentation
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Presentation/Evently.Modules.$Name.Presentation.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Presentation\Evently.Common.Presentation.csproj" />
    <ProjectReference Include="..\Evently.Modules.$Name.Application\Evently.Modules.$Name.Application.csproj" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Presentation/AssemblyReference.cs") @"
using System.Reflection;

namespace Evently.Modules.$Name.Presentation;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Presentation/Tags.cs") @"
namespace Evently.Modules.$Name.Presentation;

internal static class Tags
{
    internal const string $Name = "$Name";
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Presentation/Permissions.cs") @"
namespace Evently.Modules.$Name.Presentation;

internal static class Permissions
{
    internal const string Read$Name = "${schemaName}:read";
}
"@

# 5. Infrastructure
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Infrastructure/Evently.Modules.$Name.Infrastructure.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Infrastructure\Evently.Common.Infrastructure.csproj" />
    <ProjectReference Include="..\Evently.Modules.$Name.Application\Evently.Modules.$Name.Application.csproj" />
    <ProjectReference Include="..\Evently.Modules.$Name.Presentation\Evently.Modules.$Name.Presentation.csproj" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Infrastructure/Database/Schemas.cs") @"
namespace Evently.Modules.$Name.Infrastructure.Database;

internal static class Schemas
{
    internal const string $Name = "$schemaName";
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Infrastructure/Database/${Name}DbContext.cs") @"
using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Outbox;
using Evently.Modules.$Name.Application.Abstractions.Data;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.$Name.Infrastructure.Database;

public sealed class ${Name}DbContext(DbContextOptions<${Name}DbContext> options)
    : DbContext(options), IUnitOfWork
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schemas.$Name);

        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConsumerConfiguration());
    }
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.Infrastructure/${Name}Module.cs") @"
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Presentation.Endpoints;
using Evently.Modules.$Name.Application.Abstractions.Data;
using Evently.Modules.$Name.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.$Name.Infrastructure;

public static class ${Name}Module
{
    public static IServiceCollection Add${Name}Module(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddInfrastructure(configuration);

        services.AddEndpoints(Presentation.AssemblyReference.Assembly);

        return services;
    }

    private static void AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<${Name}DbContext>((sp, options) =>
            options
                .UseNpgsql(
                    configuration.GetConnectionString("Database"),
                    npgsqlOptions => npgsqlOptions
                        .MigrationsHistoryTable(HistoryRepository.DefaultTableName, Schemas.$Name))
                .AddInterceptors(sp.GetRequiredService<InsertOutboxMessagesInterceptor>())
                .UseSnakeCaseNamingConvention());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<${Name}DbContext>());
    }
}
"@

# 6. UnitTests
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.UnitTests/Evently.Modules.$Name.UnitTests.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Bogus" />
    <PackageReference Include="coverlet.collector">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
    <PackageReference Include="FluentAssertions" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\Evently.Modules.$Name.Domain\Evently.Modules.$Name.Domain.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.UnitTests/Abstractions/BaseTest.cs") @"
using Bogus;
using Evently.Common.Domain;

namespace Evently.Modules.$Name.UnitTests.Abstractions;

public abstract class BaseTest
{
    protected static readonly Faker Faker = new();

    public static T AssertDomainEventWasPublished<T>(Entity entity)
        where T : IDomainEvent
    {
        T? domainEvent = entity.DomainEvents.OfType<T>().SingleOrDefault();

        if (domainEvent is null)
        {
            throw new InvalidOperationException($"{typeof(T).Name} was not published");
        }

        return domainEvent;
    }
}
"@

# 7. ArchitectureTests
Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.ArchitectureTests/Evently.Modules.$Name.ArchitectureTests.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="coverlet.collector">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
    <PackageReference Include="FluentAssertions" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="NetArchTest.Rules" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\Evently.Modules.$Name.Infrastructure\Evently.Modules.$Name.Infrastructure.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

</Project>
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.ArchitectureTests/Abstractions/BaseTest.cs") @"
using System.Reflection;
using Evently.Modules.$Name.Infrastructure;

namespace Evently.Modules.$Name.ArchitectureTests.Abstractions;

public abstract class BaseTest
{
    protected static readonly Assembly ApplicationAssembly = typeof($Name.Application.AssemblyReference).Assembly;

    protected static readonly Assembly DomainAssembly = typeof($Name.Domain.AssemblyReference).Assembly;

    protected static readonly Assembly InfrastructureAssembly = typeof(${Name}Module).Assembly;

    protected static readonly Assembly PresentationAssembly = typeof($Name.Presentation.AssemblyReference).Assembly;
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.ArchitectureTests/Abstractions/TestResultExtensions.cs") @"
using FluentAssertions;
using NetArchTest.Rules;

namespace Evently.Modules.$Name.ArchitectureTests.Abstractions;

internal static class TestResultExtensions
{
    internal static void ShouldBeSuccessful(this TestResult testResult)
    {
        testResult.FailingTypes?.Should().BeEmpty();
    }
}
"@

Write-Utf8File (Join-Path $moduleRoot "Evently.Modules.$Name.ArchitectureTests/Layers/LayerTests.cs") @"
using Evently.Modules.$Name.ArchitectureTests.Abstractions;
using NetArchTest.Rules;

namespace Evently.Modules.$Name.ArchitectureTests.Layers;

public class LayerTests : BaseTest
{
    [Fact]
    public void DomainLayer_ShouldNotHaveDependencyOn_ApplicationLayer()
    {
        Types.InAssembly(DomainAssembly)
            .Should()
            .NotHaveDependencyOn(ApplicationAssembly.GetName().Name)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void DomainLayer_ShouldNotHaveDependencyOn_InfrastructureLayer()
    {
        Types.InAssembly(DomainAssembly)
            .Should()
            .NotHaveDependencyOn(InfrastructureAssembly.GetName().Name)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void ApplicationLayer_ShouldNotHaveDependencyOn_InfrastructureLayer()
    {
        Types.InAssembly(ApplicationAssembly)
            .Should()
            .NotHaveDependencyOn(InfrastructureAssembly.GetName().Name)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void ApplicationLayer_ShouldNotHaveDependencyOn_PresentationLayer()
    {
        Types.InAssembly(ApplicationAssembly)
            .Should()
            .NotHaveDependencyOn(PresentationAssembly.GetName().Name)
            .GetResult()
            .ShouldBeSuccessful();
    }

    [Fact]
    public void PresentationLayer_ShouldNotHaveDependencyOn_InfrastructureLayer()
    {
        Types.InAssembly(PresentationAssembly)
            .Should()
            .NotHaveDependencyOn(InfrastructureAssembly.GetName().Name)
            .GetResult()
            .ShouldBeSuccessful();
    }
}
"@

# Register in Evently.sln
Push-Location $repoRoot
try {
    foreach ($proj in $projects) {
        dotnet sln Evently.sln add $proj --solution-folder "src/Modules/$Name" | Out-Null
    }

    # Register in Evently.CI.slnf
    $slnfPath = Join-Path $repoRoot 'Evently.CI.slnf'
    $slnf = Get-Content $slnfPath -Raw | ConvertFrom-Json
    $list = [System.Collections.Generic.List[string]]::new()
    foreach ($existing in $slnf.solution.projects) { $list.Add($existing) }
    foreach ($proj in $projects) {
        if (-not $list.Contains($proj)) { $list.Add($proj) }
    }
    $list.Sort([System.StringComparer]::Ordinal)
    $slnf.solution.projects = $list.ToArray()
    $json = $slnf | ConvertTo-Json -Depth 5
    Write-Utf8File $slnfPath ($json + "`n")
}
finally {
    Pop-Location
}

Write-Host ""
Write-Host "Successfully scaffolded module '$Name' under src/Modules/$Name/" -ForegroundColor Green
Write-Host ""
Write-Host "Next steps to wire '$Name' into Evently.Api:"
Write-Host "  1. Add a ProjectReference to Evently.Modules.$Name.Infrastructure in src/API/Evently.Api/Evently.Api.csproj"
Write-Host "  2. Add Evently.Modules.$Name.Application.AssemblyReference.Assembly to moduleApplicationAssemblies in Program.cs"
Write-Host "  3. Call builder.Services.Add${Name}Module(builder.Configuration); in Program.cs"
Write-Host "  4. Add cross-module isolation tests in test/Evently.ArchitectureTests/Layers/ModuleTests.cs"
