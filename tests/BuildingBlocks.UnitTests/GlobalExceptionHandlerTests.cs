using BuildingBlocks.Common.ErrorHandling;
using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingBlocks.UnitTests;

public class GlobalExceptionHandlerTests
{
    private static GlobalExceptionHandler CreateHandler(string environment, Mock<IProblemDetailsService>? service = null)
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environment);
        service ??= new Mock<IProblemDetailsService>();
        service.Setup(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>())).ReturnsAsync(true);
        return new GlobalExceptionHandler(service.Object, NullLogger<GlobalExceptionHandler>.Instance, env.Object);
    }

    private static DefaultHttpContext Context()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/test";
        return context;
    }

    public static TheoryData<Exception, int, string> Mappings => new()
    {
        { new NotFoundException("Feedback", 1), StatusCodes.Status404NotFound, ErrorCodes.NotFound },
        { new ConflictException("dup"), StatusCodes.Status409Conflict, ErrorCodes.Conflict },
        { new UnauthorizedException("no", ErrorCodes.InvalidCredentials), StatusCodes.Status401Unauthorized, ErrorCodes.InvalidCredentials },
        { new ForbiddenException(), StatusCodes.Status403Forbidden, ErrorCodes.Forbidden },
        { new TooManyRequestsException("slow down"), StatusCodes.Status429TooManyRequests, ErrorCodes.TooManyRequests },
        { new DomainException("rule"), StatusCodes.Status422UnprocessableEntity, ErrorCodes.BusinessRuleViolation },
        { new BadHttpRequestException("bad"), StatusCodes.Status400BadRequest, ErrorCodes.BadRequest },
        { new InvalidOperationException("boom"), StatusCodes.Status500InternalServerError, ErrorCodes.InternalError },
    };

    [Theory]
    [MemberData(nameof(Mappings))]
    public void Map_returns_expected_status_and_error_code(Exception exception, int status, string errorCode)
    {
        var problem = CreateHandler(Environments.Production).Map(Context(), exception);

        Assert.Equal(status, problem.Status);
        Assert.Equal(errorCode, problem.Extensions["errorCode"]);
        Assert.Equal("/api/test", problem.Instance);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
        Assert.True(problem.Extensions.ContainsKey("correlationId"));
    }

    [Fact]
    public void Validation_errors_are_returned_per_field()
    {
        var exception = new RequestValidationException(new Dictionary<string, string[]> { ["Rating"] = ["Rating must be between 1 and 5."] });

        var problem = Assert.IsType<ValidationProblemDetails>(CreateHandler(Environments.Production).Map(Context(), exception));

        Assert.Equal(400, problem.Status);
        Assert.Equal("Rating must be between 1 and 5.", problem.Errors["Rating"][0]);
    }

    [Fact]
    public void FluentValidation_exception_is_mapped_to_400()
    {
        var exception = new FluentValidation.ValidationException([new FluentValidation.Results.ValidationFailure("Email", "Invalid")]);

        var problem = Assert.IsType<ValidationProblemDetails>(CreateHandler(Environments.Production).Map(Context(), exception));

        Assert.Equal(ErrorCodes.ValidationFailed, problem.Extensions["errorCode"]);
        Assert.Contains("Email", problem.Errors.Keys);
    }

    [Fact]
    public void Unexpected_exception_details_are_hidden_in_production()
    {
        var problem = CreateHandler(Environments.Production).Map(Context(), new InvalidOperationException("connection string leaked"));

        Assert.DoesNotContain("leaked", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Unexpected_exception_details_are_shown_in_development()
    {
        var problem = CreateHandler(Environments.Development).Map(Context(), new InvalidOperationException("debug details"));

        Assert.Equal("debug details", problem.Detail);
    }

    [Fact]
    public async Task TryHandle_writes_problem_and_sets_status_code()
    {
        var service = new Mock<IProblemDetailsService>();
        var handler = CreateHandler(Environments.Production, service);
        var context = Context();

        var handled = await handler.TryHandleAsync(context, new NotFoundException("Store", "x"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(404, context.Response.StatusCode);
        service.Verify(s => s.TryWriteAsync(It.Is<ProblemDetailsContext>(c => c.ProblemDetails.Status == 404)), Times.Once);
    }

    [Fact]
    public async Task TryHandle_client_cancellation_returns_499_without_body()
    {
        var service = new Mock<IProblemDetailsService>();
        var handler = CreateHandler(Environments.Production, service);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var context = Context();
        context.RequestAborted = cts.Token;

        var handled = await handler.TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, context.Response.StatusCode);
        service.Verify(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>()), Times.Never);
    }
}
