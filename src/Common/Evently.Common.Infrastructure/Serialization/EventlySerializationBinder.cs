using System.Runtime.Serialization;
using Newtonsoft.Json.Serialization;

namespace Evently.Common.Infrastructure.Serialization;

internal sealed class EventlySerializationBinder : DefaultSerializationBinder
{
    private static readonly string[] AllowedAssemblyPrefixes =
    [
        "Evently.",
        "System.Private.CoreLib",
        "System.Collections",
        "System.Runtime",
        "mscorlib",
        "netstandard"
    ];

    private static readonly string[] AllowedSystemTypePrefixes =
    [
        "System.Guid",
        "System.DateTime",
        "System.DateTimeOffset",
        "System.TimeSpan",
        "System.Decimal",
        "System.String",
        "System.Boolean",
        "System.Int",
        "System.UInt",
        "System.Double",
        "System.Single",
        "System.Byte",
        "System.Nullable`1",
        "System.Uri",
        "System.Collections.Generic.",
        "System.Collections.ObjectModel."
    ];

    public override Type BindToType(string? assemblyName, string typeName)
    {
        if (!IsAllowed(assemblyName, typeName))
        {
            throw new SerializationException(
                $"Deserialization of type '{typeName}' from assembly '{assemblyName}' is not permitted.");
        }

        return base.BindToType(assemblyName, typeName);
    }

    internal static bool IsAllowed(string? assemblyName, string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return false;
        }

        if (typeName.StartsWith("Evently.", StringComparison.Ordinal))
        {
            return string.IsNullOrWhiteSpace(assemblyName) ||
                   assemblyName.StartsWith("Evently.", StringComparison.Ordinal);
        }

        bool assemblyAllowed = !string.IsNullOrWhiteSpace(assemblyName) &&
                               AllowedAssemblyPrefixes.Any(prefix =>
                                   assemblyName.StartsWith(prefix, StringComparison.Ordinal));

        if (!assemblyAllowed)
        {
            return false;
        }

        return AllowedSystemTypePrefixes.Any(prefix =>
            typeName.StartsWith(prefix, StringComparison.Ordinal));
    }
}
