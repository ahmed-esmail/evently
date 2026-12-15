using Evently.Common.Domain;
using FluentAssertions;

namespace Evently.Common.UnitTests.Domain;

public sealed class EntityTests
{
    private sealed class SampleDomainEvent : DomainEvent;

    private sealed class SampleEntity : Entity
    {
        public void Trigger() => Raise(new SampleDomainEvent());
    }

    [Fact]
    public void Raise_ShouldRecordDomainEvent()
    {
        var entity = new SampleEntity();

        entity.Trigger();

        entity.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<SampleDomainEvent>();
    }

    [Fact]
    public void ClearDomainEvents_ShouldRemoveAllRecordedEvents()
    {
        var entity = new SampleEntity();
        entity.Trigger();
        entity.Trigger();

        entity.ClearDomainEvents();

        entity.DomainEvents.Should().BeEmpty();
    }
}
