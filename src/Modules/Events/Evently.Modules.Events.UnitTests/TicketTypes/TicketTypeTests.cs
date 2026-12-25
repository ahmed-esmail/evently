using Evently.Common.Domain;
using Evently.Modules.Events.Domain.Categories;
using Evently.Modules.Events.Domain.Events;
using Evently.Modules.Events.Domain.TicketTypes;
using Evently.Modules.Events.UnitTests.Abstractions;
using FluentAssertions;

namespace Evently.Modules.Events.UnitTests.TicketTypes;

public class TicketTypeTests : BaseTest
{
    [Fact]
    public void Create_ShouldRejectFractionalCapacityAndInvalidPrices()
    {
        Event item = Event.Create(Category.Create("Talks"), "Title", "Description", "Venue", DateTime.UnixEpoch, null).Value;
        TicketType.Create(item, "GA", 10m, "USD", 1.5m).Error.Should().Be(TicketTypeErrors.InvalidCapacity);
        TicketType.Create(item, "GA", 0, "USD", 10).Error.Should().Be(TicketTypeErrors.InvalidPrice);
        TicketType.Create(item, "GA", 10m, " ", 10).Error.Should().Be(TicketTypeErrors.InvalidPrice);

        TicketType type = TicketType.Create(item, "GA", 10m, "usd", 10).Value;
        type.UpdatePrice(-1).Error.Should().Be(TicketTypeErrors.InvalidPrice);
        type.Price.Should().Be(10m);
        type.Currency.Should().Be("USD");
        type.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Create_ShouldReturnValue_WhenTicketTypeIsCreated()
    {
        //Arrange
        var category = Category.Create(Faker.Music.Genre());
        DateTime startsAtUtc = DateTime.UtcNow;

        Result<Event> eventResult = Event.Create(
            category,
            Faker.Music.Genre(),
            Faker.Music.Genre(),
            Faker.Address.StreetAddress(),
            startsAtUtc,
            null);

        //Act
        Result<TicketType> result = TicketType.Create(
            eventResult.Value,
            Faker.Music.Genre(),
            25m,
            "USD",
            10m);

        //Assert
        result.Value.Should().NotBeNull();
    }

    [Fact]
    public void UpdatePrice_ShouldRaiseDomainEvent_WhenTicketTypeIsUpdated()
    {
        //Arrange
        var category = Category.Create(Faker.Music.Genre());
        DateTime startsAtUtc = DateTime.UtcNow;

        Result<Event> eventResult = Event.Create(
            category,
            Faker.Music.Genre(),
            Faker.Music.Genre(),
            Faker.Address.StreetAddress(),
            startsAtUtc,
            null);

        Result<TicketType> result = TicketType.Create(
            eventResult.Value,
            Faker.Music.Genre(),
            25m,
            "USD",
            10m);

        TicketType ticketType = result.Value;

        //Act
        ticketType.UpdatePrice(10m);

        //Assert
        TicketTypePriceChangedDomainEvent domainEvent =
            AssertDomainEventWasPublished<TicketTypePriceChangedDomainEvent>(ticketType);

        domainEvent.TicketTypeId.Should().Be(ticketType.Id);
    }
}
