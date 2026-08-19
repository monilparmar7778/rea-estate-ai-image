using System.Net;
using System.Text.Json;
using FluentValidation;

namespace RealEstateAI.Api.Middleware;

/// <summary>
/// Converts unhandled exceptions into a consistent JSON error envelope so
/// the frontend never has to parse raw stack traces.
///
/// Phase 30 ("Error Handling/Recovery"): every envelope now carries a real
/// `traceId` - ASP.NET Core's own `HttpContext.TraceIdentifier`, already
/// generated per-request for free, not a new correlation scheme invented
/// here. It's logged alongside the exception (so a support request citing
/// "error ID: {traceId}" is directly grep-able in server logs) and
/// returned to the caller - the one piece of information genuinely useful
/// for turning a vague "something broke" report into a specific server-
/// side log entry, without ever exposing the exception's own message or
/// stack trace.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (ValidationException validationEx)
        {
            var traceId = context.TraceIdentifier;
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            var errors = validationEx.Errors.Select(e => new { field = e.PropertyName, message = e.ErrorMessage });
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "Validation failed", details = errors, traceId }));
        }
        catch (Exception ex)
        {
            var traceId = context.TraceIdentifier;
            _logger.LogError(ex, "Unhandled exception processing {Method} {Path} (traceId: {TraceId})", context.Request.Method, context.Request.Path, traceId);
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "An unexpected error occurred.", traceId }));
        }
    }
}
