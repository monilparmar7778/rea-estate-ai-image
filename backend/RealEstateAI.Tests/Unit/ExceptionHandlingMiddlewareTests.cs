using System.Text.Json;
using FluentAssertions;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using RealEstateAI.Api.Middleware;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Phase 30 ("Error Handling/Recovery"). Constructs the real middleware
/// directly against a fake HttpContext - the cleanest way to exercise it
/// in isolation, since every real endpoint that could throw already
/// catches its own exceptions before they'd reach this middleware
/// (per-asset AI failures, sanitized job/enhancement errors - see
/// docs/SECURITY.md) - there's no already-wired HTTP-synchronous crash
/// point left to trigger it through the full stack.
/// </summary>
public class ExceptionHandlingMiddlewareTests
{
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<(int StatusCode, JsonElement Body)> InvokeAsync(DefaultHttpContext context, RequestDelegate next)
    {
        var middleware = new ExceptionHandlingMiddleware(next, NullLogger<ExceptionHandlingMiddleware>.Instance);
        await middleware.InvokeAsync(context);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();
        return (context.Response.StatusCode, JsonDocument.Parse(body).RootElement.Clone());
    }

    [Fact]
    public async Task UnhandledException_Returns500_WithASafeMessage_NeverTheRawExceptionDetail()
    {
        var context = CreateContext();

        var (statusCode, body) = await InvokeAsync(context, _ => throw new InvalidOperationException("raw internal detail - file path, connection string, whatever"));

        statusCode.Should().Be(500);
        body.GetProperty("error").GetString().Should().Be("An unexpected error occurred.");
        body.ToString().Should().NotContain("raw internal detail");
        body.ToString().Should().NotContain("InvalidOperationException");
    }

    [Fact]
    public async Task UnhandledException_IncludesARealTraceId_MatchingTheRequestsOwnTraceIdentifier()
    {
        var context = CreateContext();
        context.TraceIdentifier = "0HN2K3L4M5:00000001";

        var (_, body) = await InvokeAsync(context, _ => throw new Exception("boom"));

        body.GetProperty("traceId").GetString().Should().Be("0HN2K3L4M5:00000001");
    }

    [Fact]
    public async Task ValidationException_Returns400_WithFieldErrors_AndARealTraceId()
    {
        var context = CreateContext();
        context.TraceIdentifier = "test-trace-id";
        var failures = new List<ValidationFailure> { new("Email", "Email is required.") };

        var (statusCode, body) = await InvokeAsync(context, _ => throw new FluentValidation.ValidationException(failures));

        statusCode.Should().Be(400);
        body.GetProperty("error").GetString().Should().Be("Validation failed");
        body.GetProperty("traceId").GetString().Should().Be("test-trace-id");
        var details = body.GetProperty("details");
        details.GetArrayLength().Should().Be(1);
        details[0].GetProperty("field").GetString().Should().Be("Email");
        details[0].GetProperty("message").GetString().Should().Be("Email is required.");
    }

    [Fact]
    public async Task NoException_PassesThroughUntouched()
    {
        var context = CreateContext();
        var nextCalled = false;

        var middleware = new ExceptionHandlingMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(200); // DefaultHttpContext's default, never touched
    }
}
