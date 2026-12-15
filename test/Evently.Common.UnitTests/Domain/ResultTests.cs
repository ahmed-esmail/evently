using Evently.Common.Domain;
using FluentAssertions;

namespace Evently.Common.UnitTests.Domain;

public sealed class ResultTests
{
    [Fact]
    public void Success_ShouldSetIsSuccessTrueAndErrorNone()
    {
        var result = Result.Success();

        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        result.Error.Should().Be(Error.None);
    }

    [Fact]
    public void Failure_ShouldSetIsFailureTrueAndExposeError()
    {
        var error = Error.NotFound("Item.NotFound", "The item was not found.");

        var result = Result.Failure(error);

        result.IsSuccess.Should().BeFalse();
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(error);
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenSuccessWithNonEmptyError()
    {
        var error = Error.Problem("Test.Error", "Invalid");

        Action act = () => _ = new Result(true, error);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_ShouldThrow_WhenFailureWithErrorNone()
    {
        Action act = () => _ = new Result(false, Error.None);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void GenericValue_ShouldReturnValue_WhenSuccess()
    {
        Result<string> result = "hello";

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("hello");
    }

    [Fact]
    public void GenericImplicitConversion_ShouldReturnNullValueFailure_WhenNull()
    {
        string? value = null;

        Result<string> result = value;

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(Error.NullValue);
    }

    [Fact]
    public void GenericValue_ShouldThrowInvalidOperationException_WhenFailure()
    {
        var result = Result.Failure<string>(Error.Conflict("Test.Conflict", "Duplicate"));

        Action act = () => _ = result.Value;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ValidationError_FromResults_ShouldCollectOnlyFailureErrors()
    {
        var first = Error.Problem("Field1", "Required");
        var second = Error.Problem("Field2", "Too long");

        var validationError = ValidationError.FromResults([
            Result.Success(),
            Result.Failure(first),
            Result.Failure(second)
        ]);

        validationError.Type.Should().Be(ErrorType.Validation);
        validationError.Errors.Should().BeEquivalentTo([first, second]);
    }
}
