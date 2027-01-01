using Evently.Modules.Events.IntegrationEvents;
using Evently.Modules.Ticketing.IntegrationEvents;
using MassTransit;
using Microsoft.Extensions.Options;

namespace Evently.Modules.Events.Presentation.Events.CancelEventSaga;

public sealed class CancelEventSaga : MassTransitStateMachine<CancelEventState>
{
    public State CancellationStarted { get; private set; }
    public State PaymentsRefunded { get; private set; }
    public State TicketsArchived { get; private set; }
    public State TimedOut { get; private set; }

    public Event<EventCanceledIntegrationEvent> EventCanceled { get; private set; }
    public Event<EventPaymentsRefundedIntegrationEvent> EventPaymentsRefunded { get; private set; }
    public Event<EventTicketsArchivedIntegrationEvent> EventTicketsArchived { get; private set; }
    public Event EventCancellationCompleted { get; private set; }

    public Schedule<CancelEventState, CancelEventTimeoutExpired> CancellationTimeout { get; private set; }

    public CancelEventSaga()
        : this(options: null)
    {
    }

    public CancelEventSaga(IOptions<CancelEventSagaOptions>? options)
    {
        TimeSpan timeout = options?.Value.Timeout is { Ticks: > 0 } configuredTimeout
            ? configuredTimeout
            : TimeSpan.FromMinutes(5);

        Event(() => EventCanceled, c => c.CorrelateById(m => m.Message.EventId));
        Event(() => EventPaymentsRefunded, c => c.CorrelateById(m => m.Message.EventId));
        Event(() => EventTicketsArchived, c => c.CorrelateById(m => m.Message.EventId));

        Schedule(
            () => CancellationTimeout,
            state => state.TimeoutTokenId,
            schedule =>
            {
                schedule.Delay = timeout;
                schedule.Received = r => r.CorrelateById(context => context.Message.EventId);
            });

        ArgumentNullException.ThrowIfNull(CancellationTimeout);

        InstanceState(s => s.CurrentState);

        Initially(
            When(EventCanceled)
                .Then(context => context.Saga.StartedAtUtc = context.Message.OccurredOnUtc)
                .Schedule(
                    CancellationTimeout,
                    context => new CancelEventTimeoutExpired(context.Saga.CorrelationId))
                .Publish(context =>
                    new EventCancellationStartedIntegrationEvent(
                        Guid.NewGuid(),
                        context.Message.OccurredOnUtc,
                        context.Message.EventId))
                .TransitionTo(CancellationStarted));

        During(CancellationStarted,
            When(EventPaymentsRefunded)
                .TransitionTo(PaymentsRefunded),
            When(EventTicketsArchived)
                .TransitionTo(TicketsArchived),
            When(CancellationTimeout.Received)
                .Then(context =>
                {
                    DateTime now = DateTime.UtcNow;
                    context.Saga.TimedOutAtUtc = now;
                    EventsSagaMetrics.RecordCancelEventTimedOut(context.Saga.StartedAtUtc, now);
                })
                .Publish(context =>
                    new EventCancellationTimedOutIntegrationEvent(
                        Guid.NewGuid(),
                        DateTime.UtcNow,
                        context.Saga.CorrelationId))
                .TransitionTo(TimedOut));

        During(PaymentsRefunded,
            When(EventTicketsArchived)
                .TransitionTo(TicketsArchived),
            When(CancellationTimeout.Received)
                .Then(context =>
                {
                    DateTime now = DateTime.UtcNow;
                    context.Saga.TimedOutAtUtc = now;
                    EventsSagaMetrics.RecordCancelEventTimedOut(context.Saga.StartedAtUtc, now);
                })
                .Publish(context =>
                    new EventCancellationTimedOutIntegrationEvent(
                        Guid.NewGuid(),
                        DateTime.UtcNow,
                        context.Saga.CorrelationId))
                .TransitionTo(TimedOut));

        During(TicketsArchived,
            When(EventPaymentsRefunded)
                .TransitionTo(PaymentsRefunded),
            When(CancellationTimeout.Received)
                .Then(context =>
                {
                    DateTime now = DateTime.UtcNow;
                    context.Saga.TimedOutAtUtc = now;
                    EventsSagaMetrics.RecordCancelEventTimedOut(context.Saga.StartedAtUtc, now);
                })
                .Publish(context =>
                    new EventCancellationTimedOutIntegrationEvent(
                        Guid.NewGuid(),
                        DateTime.UtcNow,
                        context.Saga.CorrelationId))
                .TransitionTo(TimedOut));

        // Allow stalled/timed-out sagas to recover if delayed refund/archive events eventually arrive.
        During(TimedOut,
            When(EventPaymentsRefunded)
                .TransitionTo(PaymentsRefunded),
            When(EventTicketsArchived)
                .TransitionTo(TicketsArchived));

        CompositeEvent(
            () => EventCancellationCompleted,
            state => state.CancellationCompletedStatus,
            EventPaymentsRefunded, EventTicketsArchived);

        DuringAny(
            When(EventCancellationCompleted)
                .Unschedule(CancellationTimeout)
                .Then(context =>
                {
                    DateTime now = DateTime.UtcNow;
                    context.Saga.CompletedAtUtc = now;
                    EventsSagaMetrics.RecordCancelEventCompleted(context.Saga.StartedAtUtc, now);
                })
                .Publish(context =>
                    new EventCancellationCompletedIntegrationEvent(
                        Guid.NewGuid(),
                        DateTime.UtcNow,
                        context.Saga.CorrelationId))
                .Finalize());
    }
}
