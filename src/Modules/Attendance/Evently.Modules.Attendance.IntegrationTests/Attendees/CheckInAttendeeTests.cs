using System.Data.Common;
using Dapper;
using Evently.Common.Application.Data;
using Evently.Common.Domain;
using Evently.Modules.Attendance.Application.Attendees.CheckInAttendee;
using Evently.Modules.Attendance.Domain.Attendees;
using Evently.Modules.Attendance.Domain.Tickets;
using Evently.Modules.Attendance.IntegrationTests.Abstractions;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Evently.Modules.Attendance.IntegrationTests.Attendees;

public class CheckInAttendeeTests : BaseIntegrationTest
{
    public CheckInAttendeeTests(IntegrationTestWebAppFactory factory)
       : base(factory)
    {
    }

    [Fact]
    public async Task Should_ReturnFailure_WhenAttendeeDoesNotExist()
    {
        // Arrange
        var command = new CheckInAttendeeCommand(
            Guid.NewGuid(),
            Guid.NewGuid());

        // Act
        Result result = await Sender.Send(command);

        // Assert
        result.Error.Should().Be(AttendeeErrors.NotFound(command.AttendeeId));
    }

    [Fact]
    public async Task Should_ReturnFailure_WhenTicketDoesNotExist()
    {
        // Arrange
        Guid attendeeId = await Sender.CreateAttendeeAsync(Guid.NewGuid());

        var command = new CheckInAttendeeCommand(
            attendeeId,
            Guid.NewGuid());

        // Act
        Result result = await Sender.Send(command);

        // Assert
        result.Error.Should().Be(TicketErrors.NotFound);
    }

    [Fact]
    public async Task Should_ReturnSuccess_WhenAttendeeCheckedIn()
    {
        //Arrange
        Guid attendeeId = await Sender.CreateAttendeeAsync(Guid.NewGuid());
        Guid eventId = await Sender.CreateEventAsync(Guid.NewGuid());
        Guid ticketId = await Sender.CreateTicketAsync(Guid.NewGuid(), attendeeId, eventId);

        var command = new CheckInAttendeeCommand(
            attendeeId,
            ticketId);

        //Act
        Result result = await Sender.Send(command);

        //Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Should_AllowAtMostOneSuccess_WhenConcurrentCheckInsRun()
    {
        const int concurrentRequests = 8;

        Guid attendeeId = await Sender.CreateAttendeeAsync(Guid.NewGuid());
        Guid eventId = await Sender.CreateEventAsync(Guid.NewGuid());
        Guid ticketId = await Sender.CreateTicketAsync(Guid.NewGuid(), attendeeId, eventId);

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result>[] tasks = Enumerable.Range(0, concurrentRequests)
            .Select(_ => Task.Run(async () =>
            {
                using IServiceScope scope = Factory.Services.CreateScope();
                ISender scopedSender = scope.ServiceProvider.GetRequiredService<ISender>();
                await startGate.Task;
                return await scopedSender.Send(new CheckInAttendeeCommand(attendeeId, ticketId));
            }))
            .ToArray();

        startGate.SetResult();
        Result[] results = await Task.WhenAll(tasks);

        results.Count(r => r.IsSuccess).Should().Be(1);
        results.Count(r => r.IsFailure && r.Error == TicketErrors.DuplicateCheckIn)
            .Should()
            .Be(concurrentRequests - 1);

        using IServiceScope verifyScope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = verifyScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        List<string> outboxTypes = (await connection.QueryAsync<string>(
            """
            SELECT type
            FROM attendance.outbox_messages
            WHERE content::text LIKE @EventPattern OR content::text LIKE @TicketPattern
            """,
            new
            {
                EventPattern = $"%{eventId}%",
                TicketPattern = $"%{ticketId}%"
            })).AsList();

        outboxTypes.Count(t => t == nameof(AttendeeCheckedInDomainEvent)).Should().Be(1);
        outboxTypes.Count(t => t == nameof(TicketUsedDomainEvent)).Should().Be(1);
        outboxTypes.Count(t => t == nameof(DuplicateCheckInAttemptedDomainEvent))
            .Should()
            .Be(concurrentRequests - 1);
    }

    [Fact]
    public async Task Should_ReturnInvalidCheckIn_AndPersistDomainEvent_WhenWrongAttendeeChecksIn()
    {
        Guid ownerId = await Sender.CreateAttendeeAsync(Guid.NewGuid());
        Guid wrongAttendeeId = await Sender.CreateAttendeeAsync(Guid.NewGuid());
        Guid eventId = await Sender.CreateEventAsync(Guid.NewGuid());
        Guid ticketId = await Sender.CreateTicketAsync(Guid.NewGuid(), ownerId, eventId);

        Result invalidResult = await Sender.Send(new CheckInAttendeeCommand(wrongAttendeeId, ticketId));
        invalidResult.IsFailure.Should().BeTrue();
        invalidResult.Error.Should().Be(TicketErrors.InvalidCheckIn);

        Result validResult = await Sender.Send(new CheckInAttendeeCommand(ownerId, ticketId));
        validResult.IsSuccess.Should().BeTrue();

        using IServiceScope verifyScope = Factory.Services.CreateScope();
        IDbConnectionFactory connectionFactory = verifyScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>();
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync();

        int invalidEventCount = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*)
            FROM attendance.outbox_messages
            WHERE type = @Type AND content::text LIKE @TicketPattern
            """,
            new
            {
                Type = nameof(InvalidCheckInAttemptedDomainEvent),
                TicketPattern = $"%{ticketId}%"
            });

        invalidEventCount.Should().Be(1);
    }
}
