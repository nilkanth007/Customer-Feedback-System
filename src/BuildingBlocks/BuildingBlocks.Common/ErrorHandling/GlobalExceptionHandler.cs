using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Common.ErrorHandling;

/// <summary>
/// Last-resort handler that converts every unhandled exception into a standardized
/// <see cref="ProblemDetails"/> response. Expected application errors are logged at
/// Warning level; unexpected failures at Error level without leaking internals to clients.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<GlobalExceptionHandler> logger,
        IHostEnvironment environment)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
        _environment = environment;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request {Method} {Path} was cancelled by the client", httpContext.Request.Method, httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        var problem = Map(httpContext, exception);
        Log(httpContext, exception, problem.Status ?? StatusCodes.Status500InternalServerError);

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    internal ProblemDetails Map(HttpContext context, Exception exception) => exception switch
    {
        RequestValidationException validation => ProblemDetailsFactoryHelper.Create(
            context, validation.StatusCode, validation.ErrorCode, validation.Message, validation.Errors),

        AppException app => ProblemDetailsFactoryHelper.Create(context, app.StatusCode, app.ErrorCode, app.Message, title: app.Title),

        FluentValidation.ValidationException fluent => ProblemDetailsFactoryHelper.Create(
            context,
            StatusCodes.Status400BadRequest,
            ErrorCodes.ValidationFailed,
            "One or more validation errors occurred.",
            fluent.Errors
                .GroupBy(e => e.PropertyName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray(), StringComparer.OrdinalIgnoreCase)),

        DomainException domain => ProblemDetailsFactoryHelper.Create(
            context, StatusCodes.Status422UnprocessableEntity, ErrorCodes.BusinessRuleViolation, domain.Message),

        BadHttpRequestException badRequest => ProblemDetailsFactoryHelper.Create(
            context, badRequest.StatusCode, ErrorCodes.BadRequest, "The request could not be processed."),

        _ => ProblemDetailsFactoryHelper.Create(
            context,
            StatusCodes.Status500InternalServerError,
            ErrorCodes.InternalError,
            _environment.IsDevelopment()
                ? exception.Message
                : "An unexpected error occurred. Please quote the traceId when contacting support."),
    };

    private void Log(HttpContext context, Exception exception, int statusCode)
    {
        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "Unhandled exception processing {Method} {Path}", context.Request.Method, context.Request.Path);
        }
        else
        {
            _logger.LogWarning("Request {Method} {Path} failed with {StatusCode}: {ErrorType} - {ErrorMessage}",
                context.Request.Method, context.Request.Path, statusCode, exception.GetType().Name, exception.Message);
        }
    }
}
