using System.Runtime.Serialization;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Serialization;
using FluentAssertions;
using Newtonsoft.Json;

namespace Evently.Common.UnitTests.Infrastructure;

public sealed class EventlySerializationBinderTests
{
    private sealed class SampleDomainEvent(Guid entityId) : DomainEvent
    {
        public Guid EntityId { get; init; } = entityId;
    }

    [Fact]
    public void SerializerSettings_ShouldRoundTripEventlyDomainEvents()
    {
        var original = new SampleDomainEvent(Guid.NewGuid());

        string json = JsonConvert.SerializeObject(original, SerializerSettings.Instance);
        IDomainEvent? deserialized = JsonConvert.DeserializeObject<IDomainEvent>(json, SerializerSettings.Instance);

        SampleDomainEvent typed = deserialized.Should().BeOfType<SampleDomainEvent>().Subject;
        typed.EntityId.Should().Be(original.EntityId);
        typed.Id.Should().Be(original.Id);
    }

    [Fact]
    public void SerializerSettings_ShouldRejectDisallowedGadgetTypes()
    {
        const string maliciousPayload = """
            {
                "$type": "System.Diagnostics.Process, System.Diagnostics.Process",
                "StartInfo": {
                    "$type": "System.Diagnostics.ProcessStartInfo, System.Diagnostics.Process",
                    "FileName": "cmd.exe"
                }
            }
            """;

        Action act = () => JsonConvert.DeserializeObject<object>(maliciousPayload, SerializerSettings.Instance);

        act.Should().Throw<JsonSerializationException>()
            .WithInnerException<SerializationException>();
    }
}
