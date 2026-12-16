using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace BuildingBlocks.Common.Http;

/// <summary>
/// Ensures every request carries an <c>X-Correlation-ID</c> header, echoes it on the response
/// and pushes it (and the authenticated user id) into the Serilog log context so that every log
/// line written while handling the request can be correlated across services.
/// </summary>
public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    private const string ItemKey = "CorrelationId";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context);
        context.Items[ItemKey] = correlationId;

        // Keep the id on the request so anything that forwards it downstream passes it on.
        context.Request.Headers[HeaderName] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("UserId", context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub") ?? "anonymous"))
        {
            await _next(context);
        }
    }

    public static string GetCorrelationId(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : context.TraceIdentifier;

    private static string ResolveCorrelationId(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();

        // Only accept safe, bounded values to avoid log injection.
        return !string.IsNullOrWhiteSpace(incoming) && incoming.Length <= 64 && SafeId().IsMatch(incoming)
            ? incoming
            : Guid.NewGuid().ToString("N");
    }

    [GeneratedRegex("^[A-Za-z0-9-_.]+$", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex SafeId();
}
