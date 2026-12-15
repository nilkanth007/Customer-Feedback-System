using BuildingBlocks.Common.Http;
using BuildingBlocks.Common.Logging;
using Microsoft.AspNetCore.Http;
using Serilog.Events;

namespace BuildingBlocks.UnitTests;

public class HttpMiddlewareTests
{
    [Fact]
    public async Task CorrelationId_is_generated_when_missing()
    {
        var context = new DefaultHttpContext();
        string? seen = null;
        var middleware = new CorrelationIdMiddleware(ctx =>
        {
            seen = CorrelationIdMiddleware.GetCorrelationId(ctx);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.False(string.IsNullOrWhiteSpace(seen));
        Assert.Equal(seen, context.Request.Headers[CorrelationIdMiddleware.HeaderName].ToString());
    }

    [Fact]
    public async Task Valid_incoming_correlation_id_is_preserved()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "abc-123";
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal("abc-123", CorrelationIdMiddleware.GetCorrelationId(context));
    }

    [Theory]
    [InlineData("bad id with spaces")]
    [InlineData("inject\r\nlog")]
    public async Task Unsafe_incoming_correlation_id_is_replaced(string incoming)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = incoming;
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.NotEqual(incoming, CorrelationIdMiddleware.GetCorrelationId(context));
    }

    [Fact]
    public void GetCorrelationId_falls_back_to_trace_identifier()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        Assert.Equal("trace-1", CorrelationIdMiddleware.GetCorrelationId(context));
    }

    [Fact]
    public async Task SecurityHeaders_middleware_calls_next()
    {
        var called = false;
        var middleware = new SecurityHeadersMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(new DefaultHttpContext());

        Assert.True(called);
    }

    [Theory]
    [InlineData("/api/feedback", 200, LogEventLevel.Information)]
    [InlineData("/api/feedback", 404, LogEventLevel.Warning)]
    [InlineData("/api/feedback", 500, LogEventLevel.Error)]
    [InlineData("/health/live", 200, LogEventLevel.Verbose)]
    public void Request_log_level_depends_on_status_and_path(string path, int status, LogEventLevel expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.StatusCode = status;

        Assert.Equal(expected, SerilogExtensions.GetLevel(context, null));
    }

    [Fact]
    public void Request_log_level_is_error_when_exception_thrown() =>
        Assert.Equal(LogEventLevel.Error, SerilogExtensions.GetLevel(new DefaultHttpContext(), new InvalidOperationException()));
}
