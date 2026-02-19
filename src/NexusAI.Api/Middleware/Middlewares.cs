using System.Diagnostics;

namespace NexusAI.Api.Middleware;

/// <summary>
/// Logs all HTTP requests with timing, status codes, and correlation IDs.
/// </summary>
public sealed class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var sw = Stopwatch.StartNew();
        var traceId = context.TraceIdentifier;

        // Log request
        logger.LogInformation(
            "HTTP {Method} {Path} started [TraceId: {TraceId}]",
            context.Request.Method,
            context.Request.Path,
            traceId);

        try
        {
            await next(context);
        }
        finally
        {
            sw.Stop();

            var level = context.Response.StatusCode >= 500
                ? LogLevel.Error
                : context.Response.StatusCode >= 400
                    ? LogLevel.Warning
                    : LogLevel.Information;

            logger.Log(level,
                "HTTP {Method} {Path} responded {StatusCode} in {Duration}ms [TraceId: {TraceId}]",
                context.Request.Method,
                context.Request.Path,
                context.Response.StatusCode,
                sw.ElapsedMilliseconds,
                traceId);
        }
    }
}

/// <summary>
/// Global exception handling middleware.
/// Returns structured error responses with trace IDs.
/// </summary>
public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);

            context.Response.StatusCode = ex switch
            {
                UnauthorizedAccessException => StatusCodes.Status403Forbidden,
                ArgumentException or ArgumentNullException => StatusCodes.Status400BadRequest,
                NotSupportedException => StatusCodes.Status422UnprocessableEntity,
                OperationCanceledException => StatusCodes.Status499ClientClosedRequest,
                _ => StatusCodes.Status500InternalServerError
            };

            context.Response.ContentType = "application/json";

            var errorResponse = new
            {
                success = false,
                error = context.Response.StatusCode >= 500
                    ? "An internal server error occurred."
                    : ex.Message,
                trace_id = context.TraceIdentifier,
                timestamp = DateTime.UtcNow
            };

            await context.Response.WriteAsJsonAsync(errorResponse);
        }
    }
}
