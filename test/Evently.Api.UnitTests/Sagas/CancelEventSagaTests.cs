using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Events.Presentation.Events.CancelEventSaga;
using Evently.Modules.Ticketing.IntegrationEvents;
using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Api.UnitTests.Sagas;

public sealed class CancelEventSagaTests
{
    [Fact]
    public async Task CancelEventSaga_ShouldTransitionToTimedOut_WhenStepsDoNotCompleteBeforeTimeout()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .Configure<CancelEventSagaOptions>(_ => { })
            .AddMassTransitTestHarness(cfg =>
            {
                cfg.AddDelayedMessageScheduler();
                cfg.AddSagaStateMachine<CancelEventSaga, CancelEventState>()
                    .InMemoryRepository();
                cfg.UsingInMemory((context, bus) =>
                {
                    bus.UseDelayedMessageScheduler();
                    bus.ConfigureEndpoints(context);
                });
            })
            .BuildServiceProvider(true);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var eventId = Guid.NewGuid();
        await harness.Bus.Publish(new EventCanceledIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, eventId));

        ISagaStateMachineTestHarness<CancelEventSaga, CancelEventState> sagaHarness =
            harness.GetSagaStateMachineHarness<CancelEventSaga, CancelEventState>();

        (await sagaHarness.Exists(eventId, x => x.CancellationStarted)).Should().NotBeNull();

        // Simulate timeout expiration directly (as triggered by the MassTransit scheduler)
        await harness.Bus.Publish(new CancelEventTimeoutExpired(eventId));

        (await sagaHarness.Exists(eventId, x => x.TimedOut)).Should().NotBeNull();
        (await harness.Published.Any<EventCancellationTimedOutIntegrationEvent>(
            x => x.Context.Message.EventId == eventId)).Should().BeTrue();
    }

    [Fact]
    public async Task CancelEventSaga_ShouldRecoverAndFinalize_WhenLateEventsArriveAfterTimeout()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddMassTransitTestHarness(cfg =>
            {
                cfg.AddDelayedMessageScheduler();
                cfg.AddSagaStateMachine<CancelEventSaga, CancelEventState>()
                    .InMemoryRepository();
                cfg.UsingInMemory((context, bus) =>
                {
                    bus.UseDelayedMessageScheduler();
                    bus.ConfigureEndpoints(context);
                });
            })
            .BuildServiceProvider(true);

        ITestHarness harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var eventId = Guid.NewGuid();
        await harness.Bus.Publish(new EventCanceledIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, eventId));

        ISagaStateMachineTestHarness<CancelEventSaga, CancelEventState> sagaHarness =
            harness.GetSagaStateMachineHarness<CancelEventSaga, CancelEventState>();

        (await sagaHarness.Exists(eventId, x => x.CancellationStarted)).Should().NotBeNull();
        await harness.Bus.Publish(new CancelEventTimeoutExpired(eventId));
        (await sagaHarness.Exists(eventId, x => x.TimedOut)).Should().NotBeNull();

        await harness.Bus.Publish(new EventPaymentsRefundedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, eventId));
        await harness.Bus.Publish(new EventTicketsArchivedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, eventId));

        (await harness.Published.Any<EventCancellationCompletedIntegrationEvent>(
            x => x.Context.Message.EventId == eventId)).Should().BeTrue();
        (await sagaHarness.Exists(eventId, x => x.Final)).Should().NotBeNull();
    }
}
