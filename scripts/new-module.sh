#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <ModuleName>" >&2
  echo "Example: $0 Notifications" >&2
  exit 1
fi

NAME="$1"
if [[ ! "$NAME" =~ ^[A-Z][A-Za-z0-9]+$ ]]; then
  echo "Error: ModuleName must be PascalCase alphanumeric (e.g., Notifications)." >&2
  exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
MODULE_ROOT="$REPO_ROOT/src/Modules/$NAME"
SCHEMA_NAME="$(echo "$NAME" | tr '[:upper:]' '[:lower:]')"

if [[ -d "$MODULE_ROOT" ]]; then
  echo "Error: Module '$NAME' already exists at $MODULE_ROOT." >&2
  exit 1
fi

mkdir -p \
  "$MODULE_ROOT/Evently.Modules.$NAME.Domain" \
  "$MODULE_ROOT/Evently.Modules.$NAME.Application/Abstractions/Data" \
  "$MODULE_ROOT/Evently.Modules.$NAME.IntegrationEvents" \
  "$MODULE_ROOT/Evently.Modules.$NAME.Presentation" \
  "$MODULE_ROOT/Evently.Modules.$NAME.Infrastructure/Database" \
  "$MODULE_ROOT/Evently.Modules.$NAME.UnitTests/Abstractions" \
  "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Abstractions" \
  "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Layers"

# 1. Domain
cat > "$MODULE_ROOT/Evently.Modules.$NAME.Domain/Evently.Modules.$NAME.Domain.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Domain\Evently.Common.Domain.csproj" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Domain/AssemblyReference.cs" <<EOF
using System.Reflection;

namespace Evently.Modules.$NAME.Domain;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
EOF

# 2. Application
cat > "$MODULE_ROOT/Evently.Modules.$NAME.Application/Evently.Modules.$NAME.Application.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Application\Evently.Common.Application.csproj" />
    <ProjectReference Include="..\Evently.Modules.$NAME.Domain\Evently.Modules.$NAME.Domain.csproj" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Application/AssemblyReference.cs" <<EOF
using System.Reflection;

namespace Evently.Modules.$NAME.Application;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Application/Abstractions/Data/IUnitOfWork.cs" <<EOF
namespace Evently.Modules.$NAME.Application.Abstractions.Data;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
EOF

# 3. IntegrationEvents
cat > "$MODULE_ROOT/Evently.Modules.$NAME.IntegrationEvents/Evently.Modules.$NAME.IntegrationEvents.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Application\Evently.Common.Application.csproj" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.IntegrationEvents/AssemblyReference.cs" <<EOF
using System.Reflection;

namespace Evently.Modules.$NAME.IntegrationEvents;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
EOF

# 4. Presentation
cat > "$MODULE_ROOT/Evently.Modules.$NAME.Presentation/Evently.Modules.$NAME.Presentation.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Presentation\Evently.Common.Presentation.csproj" />
    <ProjectReference Include="..\Evently.Modules.$NAME.Application\Evently.Modules.$NAME.Application.csproj" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Presentation/AssemblyReference.cs" <<EOF
using System.Reflection;

namespace Evently.Modules.$NAME.Presentation;

public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Presentation/Tags.cs" <<EOF
namespace Evently.Modules.$NAME.Presentation;

internal static class Tags
{
    internal const string $NAME = "$NAME";
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Presentation/Permissions.cs" <<EOF
namespace Evently.Modules.$NAME.Presentation;

internal static class Permissions
{
    internal const string Read$NAME = "${SCHEMA_NAME}:read";
}
EOF

# 5. Infrastructure
cat > "$MODULE_ROOT/Evently.Modules.$NAME.Infrastructure/Evently.Modules.$NAME.Infrastructure.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <ProjectReference Include="..\..\..\Common\Evently.Common.Infrastructure\Evently.Common.Infrastructure.csproj" />
    <ProjectReference Include="..\Evently.Modules.$NAME.Application\Evently.Modules.$NAME.Application.csproj" />
    <ProjectReference Include="..\Evently.Modules.$NAME.Presentation\Evently.Modules.$NAME.Presentation.csproj" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Infrastructure/Database/Schemas.cs" <<EOF
namespace Evently.Modules.$NAME.Infrastructure.Database;

internal static class Schemas
{
    internal const string $NAME = "$SCHEMA_NAME";
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Infrastructure/Database/${NAME}DbContext.cs" <<EOF
using Evently.Common.Infrastructure.Inbox;
using Evently.Common.Infrastructure.Outbox;
using Evently.Modules.$NAME.Application.Abstractions.Data;
using Microsoft.EntityFrameworkCore;

namespace Evently.Modules.$NAME.Infrastructure.Database;

public sealed class ${NAME}DbContext(DbContextOptions<${NAME}DbContext> options)
    : DbContext(options), IUnitOfWork
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schemas.$NAME);

        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConsumerConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConsumerConfiguration());
    }
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.Infrastructure/${NAME}Module.cs" <<EOF
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Presentation.Endpoints;
using Evently.Modules.$NAME.Application.Abstractions.Data;
using Evently.Modules.$NAME.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.$NAME.Infrastructure;

public static class ${NAME}Module
{
    public static IServiceCollection Add${NAME}Module(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddInfrastructure(configuration);

        services.AddEndpoints(Presentation.AssemblyReference.Assembly);

        return services;
    }

    private static void AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<${NAME}DbContext>((sp, options) =>
            options
                .UseNpgsql(
                    configuration.GetConnectionString("Database"),
                    npgsqlOptions => npgsqlOptions
                        .MigrationsHistoryTable(HistoryRepository.DefaultTableName, Schemas.$NAME))
                .AddInterceptors(sp.GetRequiredService<InsertOutboxMessagesInterceptor>())
                .UseSnakeCaseNamingConvention());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<${NAME}DbContext>());
    }
}
EOF

# 6. UnitTests
cat > "$MODULE_ROOT/Evently.Modules.$NAME.UnitTests/Evently.Modules.$NAME.UnitTests.csproj" <<EOF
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
    <ProjectReference Include="..\Evently.Modules.$NAME.Domain\Evently.Modules.$NAME.Domain.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.UnitTests/Abstractions/BaseTest.cs" <<EOF
using Bogus;
using Evently.Common.Domain;

namespace Evently.Modules.$NAME.UnitTests.Abstractions;

public abstract class BaseTest
{
    protected static readonly Faker Faker = new();

    public static T AssertDomainEventWasPublished<T>(Entity entity)
        where T : IDomainEvent
    {
        T? domainEvent = entity.DomainEvents.OfType<T>().SingleOrDefault();

        if (domainEvent is null)
        {
            throw new InvalidOperationException(\$"{typeof(T).Name} was not published");
        }

        return domainEvent;
    }
}
EOF

# 7. ArchitectureTests
cat > "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Evently.Modules.$NAME.ArchitectureTests.csproj" <<EOF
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
    <ProjectReference Include="..\Evently.Modules.$NAME.Infrastructure\Evently.Modules.$NAME.Infrastructure.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

</Project>
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Abstractions/BaseTest.cs" <<EOF
using System.Reflection;
using Evently.Modules.$NAME.Infrastructure;

namespace Evently.Modules.$NAME.ArchitectureTests.Abstractions;

public abstract class BaseTest
{
    protected static readonly Assembly ApplicationAssembly = typeof($NAME.Application.AssemblyReference).Assembly;

    protected static readonly Assembly DomainAssembly = typeof($NAME.Domain.AssemblyReference).Assembly;

    protected static readonly Assembly InfrastructureAssembly = typeof(${NAME}Module).Assembly;

    protected static readonly Assembly PresentationAssembly = typeof($NAME.Presentation.AssemblyReference).Assembly;
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Abstractions/TestResultExtensions.cs" <<EOF
using FluentAssertions;
using NetArchTest.Rules;

namespace Evently.Modules.$NAME.ArchitectureTests.Abstractions;

internal static class TestResultExtensions
{
    internal static void ShouldBeSuccessful(this TestResult testResult)
    {
        testResult.FailingTypes?.Should().BeEmpty();
    }
}
EOF

cat > "$MODULE_ROOT/Evently.Modules.$NAME.ArchitectureTests/Layers/LayerTests.cs" <<EOF
using Evently.Modules.$NAME.ArchitectureTests.Abstractions;
using NetArchTest.Rules;

namespace Evently.Modules.$NAME.ArchitectureTests.Layers;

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
EOF

cd "$REPO_ROOT"
PROJECTS=(
  "src/Modules/$NAME/Evently.Modules.$NAME.Domain/Evently.Modules.$NAME.Domain.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.Application/Evently.Modules.$NAME.Application.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.IntegrationEvents/Evently.Modules.$NAME.IntegrationEvents.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.Presentation/Evently.Modules.$NAME.Presentation.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.Infrastructure/Evently.Modules.$NAME.Infrastructure.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.UnitTests/Evently.Modules.$NAME.UnitTests.csproj"
  "src/Modules/$NAME/Evently.Modules.$NAME.ArchitectureTests/Evently.Modules.$NAME.ArchitectureTests.csproj"
)

for proj in "${PROJECTS[@]}"; do
  dotnet sln Evently.sln add "$proj" --solution-folder "src/Modules/$NAME" >/dev/null
done

if command -v python3 >/dev/null 2>&1; then
  python3 - "$REPO_ROOT/Evently.CI.slnf" "$NAME" <<'PY'
import json, sys
path, name = sys.argv[1], sys.argv[2]
with open(path, "r", encoding="utf-8") as f:
    data = json.load(f)
projs = set(data["solution"]["projects"])
for layer in ("Domain", "Application", "IntegrationEvents", "Presentation", "Infrastructure", "UnitTests", "ArchitectureTests"):
    projs.add(f"src\\Modules\\{name}\\Evently.Modules.{name}.{layer}\\Evently.Modules.{name}.{layer}.csproj")
data["solution"]["projects"] = sorted(projs)
with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, indent=2)
    f.write("\n")
PY
fi

echo ""
echo "Successfully scaffolded module '$NAME' under src/Modules/$NAME/"
echo ""
echo "Next steps to wire '$NAME' into Evently.Api:"
echo "  1. Add a ProjectReference to Evently.Modules.$NAME.Infrastructure in src/API/Evently.Api/Evently.Api.csproj"
echo "  2. Add Evently.Modules.$NAME.Application.AssemblyReference.Assembly to moduleApplicationAssemblies in Program.cs"
echo "  3. Call builder.Services.Add${NAME}Module(builder.Configuration); in Program.cs"
echo "  4. Add cross-module isolation tests in test/Evently.ArchitectureTests/Layers/ModuleTests.cs"
