using Evently.Modules.Audit.Application.Events.AppendAuditEvent;
using Evently.Modules.Audit.Domain.Streams;
using Evently.Modules.Audit.UnitTests.Abstractions;
using FluentAssertions;
using FluentValidation.Results;

namespace Evently.Modules.Audit.UnitTests.Application;

public class AppendAuditEventCommandValidatorTests : BaseTest
{
    private static readonly string[] ExpectedInvalidProperties =
    [
        nameof(AppendAuditEventCommand.StreamId),
        nameof(AppendAuditEventCommand.EventType),
        nameof(AppendAuditEventCommand.EntityType),
        nameof(AppendAuditEventCommand.EntityId),
        nameof(AppendAuditEventCommand.SourceModule),
        nameof(AppendAuditEventCommand.Payload),
        nameof(AppendAuditEventCommand.ExpectedVersion)
    ];

    private readonly AppendAuditEventCommandValidator _validator = new();

    [Fact]
    public async Task Validate_ShouldPass_WhenCommandIsValid()
    {
        // Arrange
        var command = new AppendAuditEventCommand(
            "User:123",
            "UserRegistered",
            "User",
            "123",
            "Users",
            "{\"email\":\"ada@example.com\"}",
            ExpectedVersion: ExpectedVersion.NoStream);

        // Act
        ValidationResult result = await _validator.ValidateAsync(command);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_ShouldFail_WhenRequiredFieldsAreMissingOrExpectedVersionInvalid()
    {
        // Arrange
        var command = new AppendAuditEventCommand(
            StreamId: "",
            EventType: "",
            EntityType: "",
            EntityId: "",
            SourceModule: "",
            Payload: "",
            ExpectedVersion: -5);

        // Act
        ValidationResult result = await _validator.ValidateAsync(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Select(e => e.PropertyName).Should().Contain(ExpectedInvalidProperties);
    }
}
