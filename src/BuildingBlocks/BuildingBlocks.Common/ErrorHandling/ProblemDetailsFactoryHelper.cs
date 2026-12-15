using System.Diagnostics;
using BuildingBlocks.Common.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace BuildingBlocks.Common.ErrorHandling;

/// <summary>
/// Builds RFC 7807 <see cref="ProblemDetails"/> responses with a consistent set of extensions
/// (<c>errorCode</c>, <c>traceId</c>, <c>correlationId</c>, <c>timestamp</c> and optional <c>errors</c>).
/// </summary>
public static class ProblemDetailsFactoryHelper
{
    public static ProblemDetails Create(
        HttpContext context,
        int statusCode,
        string errorCode,
        string detail,
        IReadOnlyDictionary<string, string[]>? errors = null,
        string? title = null)
    {
        ProblemDetails problem = errors is null
            ? new ProblemDetails()
            : new ValidationProblemDetails(errors.ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase));

        problem.Status = statusCode;
        problem.Title = title ?? ReasonPhrases.GetReasonPhrase(statusCode);
        problem.Detail = detail;
        problem.Type = $"https://httpstatuses.io/{statusCode}";
        problem.Instance = context.Request.Path;
        Enrich(problem, context, errorCode);
        return problem;
    }

    public static void Enrich(ProblemDetails problem, HttpContext context, string? errorCode = null)
    {
        problem.Extensions["errorCode"] = errorCode
            ?? (problem.Extensions.TryGetValue("errorCode", out var existing) ? existing : null)
            ?? DefaultCodeFor(problem.Status);
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.GetCorrelationId(context);
        problem.Extensions["timestamp"] = DateTime.UtcNow;
    }

    private static string DefaultCodeFor(int? statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => Exceptions.ErrorCodes.BadRequest,
        StatusCodes.Status401Unauthorized => Exceptions.ErrorCodes.Unauthorized,
        StatusCodes.Status403Forbidden => Exceptions.ErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => Exceptions.ErrorCodes.NotFound,
        StatusCodes.Status409Conflict => Exceptions.ErrorCodes.Conflict,
        StatusCodes.Status429TooManyRequests => Exceptions.ErrorCodes.TooManyRequests,
        _ => Exceptions.ErrorCodes.InternalError,
    };
}
