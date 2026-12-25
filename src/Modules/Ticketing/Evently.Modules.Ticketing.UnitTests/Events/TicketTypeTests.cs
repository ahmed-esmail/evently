using Evently.Common.Domain;
using Evently.Modules.Ticketing.Domain;
using Evently.Modules.Ticketing.Domain.Events;
using Evently.Modules.Ticketing.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Ticketing.UnitTests.Events;

public class TicketTypeTests : BaseTest
{
    [Fact]
    public void Create_ShouldReturnValue_WhenTicketTypeIsCreated()
    {
        //Arrange
        DateTime startsAtUtc = DateTime.UtcNow;
        var @event = Event.Create(
            Guid.NewGuid(),
            Faker.Music.Genre(),
            Faker.Music.Genre(),
            Faker.Address.StreetAddress(),
            startsAtUtc,
            null);

        //Act
        Result<TicketType> result = TicketType.Create(
            Guid.NewGuid(),
            @event.Id,
            Faker.Name.FirstName(),
            25m,
            "USD",
            10m);

        //Assert
        result.Value.Should().NotBeNull();
    }

    [Fact]
    public void UpdateQuantity_ShouldReturnFailure_WhenNotEnoughQuanitity()
    {
        //Arrange
        DateTime startsAtUtc = DateTime.UtcNow;
        var @event = Event.Create(
            Guid.NewGuid(),
            Faker.Music.Genre(),
            Faker.Music.Genre(),
            Faker.Address.StreetAddress(),
            startsAtUtc,
            null);

        decimal quantity = 10m;
        Result<TicketType> ticketType = TicketType.Create(
            Guid.NewGuid(),
            @event.Id,
            Faker.Name.FirstName(),
            25m,
            "USD",
            quantity);

        //Act
        Result result = ticketType.Value.UpdateQuantity(TicketQuantity.Create(quantity + 1).Value);

        //Assert
        result.Error.Should().Be(TicketTypeErrors.NotEnoughQuantity(quantity));
    }

    [Fact]
    public void UpdateQuantity_ShouldRaiseDomainEvent_WhenTicketTypesIsSoldOut()
    {
        //Arrange
        DateTime startsAtUtc = DateTime.UtcNow;
        var @event = Event.Create(
            Guid.NewGuid(),
            Faker.Music.Genre(),
            Faker.Music.Genre(),
            Faker.Address.StreetAddress(),
            startsAtUtc,
            null);

        decimal quantity = 10m;
        Result<TicketType> ticketType = TicketType.Create(
            Guid.NewGuid(),
            @event.Id,
            Faker.Name.FirstName(),
            25m,
            "USD",
            quantity);

        //Act
        ticketType.Value.UpdateQuantity(TicketQuantity.Create(quantity).Value);

        //Assert
        TicketTypeSoldOutDomainEvent domainEvent = AssertDomainEventWasPublished<TicketTypeSoldOutDomainEvent>(ticketType.Value);

        domainEvent.TicketTypeId.Should().Be(ticketType.Value.Id);
    }
}
