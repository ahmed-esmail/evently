using Evently.Common.Application.Messaging;
using Evently.Common.Domain;
using Evently.Common.Infrastructure.Outbox;
using Evently.Common.Infrastructure.Serialization;
using Evently.IntegrationTests.Abstractions;
using Evently.Modules.Users.Domain.Users;
using Evently.Modules.Users.Infrastructure.Database;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;

namespace Evently.IntegrationTests.Messaging;

public sealed class DeadLetterOperationsTests : BaseIntegrationTest
{
    private readonly IntegrationTestWebAppFactory _factory;

    public DeadLetterOperationsTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MessagingOperations_ShouldInspectBacklogAndReplayOrResolveDeadLetters()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        UsersDbContext users = scope.ServiceProvider.GetRequiredService<UsersDbContext>();
        IMessagingOperationsService operations = scope.ServiceProvider.GetRequiredService<IMessagingOperationsService>();

        var replayEvent = new UserRegisteredDomainEvent(Guid.NewGuid());
        var resolveEvent = new UserRegisteredDomainEvent(Guid.NewGuid());
        DateTime now = DateTime.UtcNow;

        users.AddRange(
            new OutboxMessage
            {
                Id = replayEvent.Id,
                Type = nameof(UserRegisteredDomainEvent),
                Content = JsonConvert.SerializeObject(replayEvent, SerializerSettings.Instance),
                OccurredOnUtc = now.AddMinutes(-5),
                ProcessedOnUtc = now.AddMinutes(-1),
                Error = "[dead-lettered after 3 attempts] simulated error for replay"
            },
            new OutboxMessage
            {
                Id = resolveEvent.Id,
                Type = nameof(UserRegisteredDomainEvent),
                Content = JsonConvert.SerializeObject(resolveEvent, SerializerSettings.Instance),
                OccurredOnUtc = now.AddMinutes(-4),
                ProcessedOnUtc = now.AddMinutes(-1),
                Error = "[dead-lettered after 3 attempts] simulated error for resolve"
            });
        await users.SaveChangesAsync();

        IReadOnlyCollection<QueueBacklogSnapshot> backlog = await operations.GetBacklogAsync();
        backlog.Should().Contain(b => b.Module == "Users" && b.Direction == "outbox" && b.DeadLetterCount >= 2);

        IReadOnlyCollection<DeadLetterMessage> deadLetters = await operations.GetDeadLettersAsync("Users", "outbox");
        deadLetters.Select(d => d.Id).Should().Contain([replayEvent.Id, resolveEvent.Id]);

        Result resolveResult = await operations.ResolveDeadLetterAsync("Users", "outbox", resolveEvent.Id, "verified safe to ignore");
        resolveResult.IsSuccess.Should().BeTrue();

        OutboxMessage resolvedRow = await users.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == resolveEvent.Id);
        resolvedRow.Error.Should().Contain("[resolved at").And.Contain("verified safe to ignore");

        Result replayResult = await operations.ReplayDeadLetterAsync("Users", "outbox", replayEvent.Id);
        replayResult.IsSuccess.Should().BeTrue();

        IReadOnlyCollection<DeadLetterMessage> remaining = await operations.GetDeadLettersAsync("Users", "outbox");
        remaining.Select(d => d.Id).Should().NotContain(resolveEvent.Id);
    }
}
