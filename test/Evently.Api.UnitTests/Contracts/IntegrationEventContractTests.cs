using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Evently.Common.Application.EventBus;
using Evently.Modules.Audit.IntegrationEvents;
using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Ticketing.IntegrationEvents;
using Evently.Modules.Users.IntegrationEvents;
using FluentAssertions;

namespace Evently.Api.UnitTests.Contracts;

public sealed class IntegrationEventContractTests
{
    private static readonly Assembly[] IntegrationEventAssemblies =
    [
        typeof(UserRegisteredIntegrationEvent).Assembly,
        typeof(EventPublishedIntegrationEvent).Assembly,
        typeof(OrderCreatedIntegrationEvent).Assembly,
        typeof(AuditEventRecordedIntegrationEvent).Assembly
    ];

    [Fact]
    public void AllIntegrationEvents_ShouldBeSealedImmutableVersionedContracts()
    {
        Type[] eventTypes = GetIntegrationEventTypes();
        eventTypes.Should().NotBeEmpty();

        foreach (Type eventType in eventTypes)
        {
            eventType.IsSealed.Should().BeTrue($"{eventType.Name} must be sealed.");
            eventType.IsAssignableTo(typeof(IntegrationEvent)).Should().BeTrue($"{eventType.Name} must inherit IntegrationEvent.");

            PropertyInfo? schemaVersionProp = eventType.GetProperty(nameof(IIntegrationEvent.SchemaVersion));
            schemaVersionProp.Should().NotBeNull();

            foreach (PropertyInfo property in eventType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.SetMethod is not null && property.SetMethod.IsPublic)
                {
                    bool isInitOnly = property.SetMethod.ReturnParameter
                        .GetRequiredCustomModifiers()
                        .Contains(typeof(IsExternalInit));

                    isInitOnly.Should().BeTrue(
                        $"{eventType.Name}.{property.Name} must be init-only or read-only to preserve immutable event contracts.");
                }
            }
        }
    }

    [Fact]
    public async Task AllIntegrationEvents_ShouldMatchCommittedContractSnapshot()
    {
        Dictionary<string, Dictionary<string, string>> actualContracts = GetIntegrationEventTypes()
            .ToDictionary(
                t => t.FullName!,
                t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .ToDictionary(p => p.Name, p => FormatTypeName(p.PropertyType), StringComparer.Ordinal),
                StringComparer.Ordinal);

        string snapshotPath = Path.Combine(
            AppContext.BaseDirectory,
            "Contracts",
            "integration-events.contracts.snapshot.json");

        string snapshotJson = await File.ReadAllTextAsync(snapshotPath);
        Dictionary<string, Dictionary<string, string>> expectedContracts =
            JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(snapshotJson)!;

        actualContracts.Should().BeEquivalentTo(expectedContracts);
    }

    private static Type[] GetIntegrationEventTypes() =>
        IntegrationEventAssemblies
            .Distinct()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(t => !t.IsAbstract && !t.IsInterface && t.IsAssignableTo(typeof(IIntegrationEvent)))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToArray();

    private static string FormatTypeName(Type type)
    {
        Type? nullableUnderlying = Nullable.GetUnderlyingType(type);
        if (nullableUnderlying is not null)
        {
            return $"{FormatTypeName(nullableUnderlying)}?";
        }

        if (type.IsGenericType)
        {
            string baseName = type.Name[..type.Name.IndexOf('`')];
            string args = string.Join(", ", type.GetGenericArguments().Select(FormatTypeName));
            return $"{baseName}<{args}>";
        }

        return type.Name;
    }
}
