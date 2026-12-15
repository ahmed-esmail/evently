using Evently.Common.Domain;
using Evently.Common.Presentation.Results;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Evently.Common.UnitTests.Presentation;

public sealed class ApiResultsTests
{
    [Fact]
    public void Problem_ShouldThrow_WhenResultIsSuccess()
    {
        Action act = () => ApiResults.Problem(Result.Success());

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(ErrorType.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(ErrorType.Problem, StatusCodes.Status400BadRequest)]
    [InlineData(ErrorType.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ErrorType.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ErrorType.Failure, StatusCodes.Status500InternalServerError)]
    public void Problem_ShouldMapErrorTypeToExpectedHttpStatusCode(ErrorType errorType, int expectedStatusCode)
    {
        var error = new Error("Test.Code", "Test description", errorType);
        var result = Result.Failure(error);

        IResult httpResult = ApiResults.Problem(result);

        ProblemHttpResult problemResult = httpResult.Should().BeOfType<ProblemHttpResult>().Subject;
        problemResult.StatusCode.Should().Be(expectedStatusCode);
    }

    [Fact]
    public void Problem_ShouldIncludeErrorsExtension_WhenValidationError()
    {
        Error[] errors = [Error.Problem("Email", "Invalid email")];
        var result = Result.Failure(new ValidationError(errors));

        IResult httpResult = ApiResults.Problem(result);

        ProblemHttpResult problemResult = httpResult.Should().BeOfType<ProblemHttpResult>().Subject;
        problemResult.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        problemResult.ProblemDetails.Extensions.Should().ContainKey("errors");
    }
}
