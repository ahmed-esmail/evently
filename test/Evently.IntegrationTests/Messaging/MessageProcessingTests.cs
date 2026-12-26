using Evently.Common.Application.EventBus;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Inbox;
using Evently.IntegrationTests.Abstractions;
using Evently.Modules.Attendance.Application.Attendees.GetAttendee;
using Evently.Modules.Attendance.Infrastructure.Database;
using Evently.Modules.Ticketing.Application.Customers.GetCustomer;
using Evently.Modules.Ticketing.Infrastructure.Database;
using Evently.Modules.Users.IntegrationEvents;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.IntegrationTests.Messaging;

public sealed class MessageProcessingTests : BaseIntegrationTest
{
    private readonly IntegrationTestWebAppFactory _factory;

    public MessageProcessingTests(IntegrationTestWebAppFactory factory) : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Inbox_ShouldSkipCompletedHandlerOnlyInItsOwnModule()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        TicketingDbContext ticketing = scope.ServiceProvider.GetRequiredService<TicketingDbContext>();
        IEventBus bus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        var message = new UserRegisteredIntegrationEvent(
            Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), Faker.Internet.Email(), "Sam", "Lee");

        // Attendance handles the same event with the same handler name, but has no completion record.
        const string handlerName = "UserRegisteredIntegrationEventHandler";
        ticketing.Add(new InboxMessageConsumer(message.Id, handlerName));
        await ticketing.SaveChangesAsync();
        await bus.PublishAsync(message);
        await bus.PublishAsync(message);

        Result<InboxMessage> processed = await Poller.WaitAsync(TimeSpan.FromSeconds(20), async () =>
        {
            InboxMessage? row = await ticketing.Set<InboxMessage>().AsNoTracking()
                .SingleOrDefaultAsync(m => m.Id == message.Id && m.ProcessedOnUtc != null);
            return row is null ? Result.Failure<InboxMessage>(Error.NullValue) : Result.Success(row);
        });

        processed.IsSuccess.Should().BeTrue();
        processed.Value.Error.Should().BeNull();
        (await Sender.Send(new GetCustomerQuery(message.UserId))).IsFailure.Should().BeTrue();

        AttendanceDbContext attendance = scope.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        Result<InboxMessageConsumer> completed = await Poller.WaitAsync(TimeSpan.FromSeconds(20), async () =>
        {
            InboxMessageConsumer? marker = await attendance.Set<InboxMessageConsumer>().AsNoTracking()
                .SingleOrDefaultAsync(c => c.InboxMessageId == message.Id && c.Name == handlerName);
            return marker is null ? Result.Failure<InboxMessageConsumer>(Error.NullValue) : Result.Success(marker);
        });

        completed.IsSuccess.Should().BeTrue();
        (await Sender.Send(new GetAttendeeQuery(message.UserId))).IsSuccess.Should().BeTrue();
    }
}
