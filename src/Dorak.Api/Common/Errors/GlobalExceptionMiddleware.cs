using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dorak.Api.Common.Errors;

public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger)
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
        catch (ApiException ex)
        {
            _logger.LogInformation("Handled API exception {Code} ({StatusCode}): {Message}", ex.Code, ex.StatusCode, ex.Message);
            await WriteErrorAsync(context, ex.StatusCode, new ApiErrorResponse(ex.Message, ex.Code, ex.Errors));
        }
        catch (BadHttpRequestException ex)
        {
            _logger.LogWarning(ex, "Bad HTTP request");
            await WriteErrorAsync(
                context,
                StatusCodes.Status400BadRequest,
                new ApiErrorResponse("Invalid request payload.", "INVALID_REQUEST"));
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            _logger.LogWarning(ex, "Database unique constraint violation");
            await WriteErrorAsync(
                context,
                StatusCodes.Status409Conflict,
                new ApiErrorResponse(
                    "A conflicting record already exists.",
                    "CONFLICT",
                    new Dictionary<string, string[]>
                    {
                        ["identifier"] = ["Email or phone is already registered."]
                    }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception while processing {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteErrorAsync(
                context,
                StatusCodes.Status500InternalServerError,
                new ApiErrorResponse("An unexpected error occurred.", "INTERNAL_SERVER_ERROR"));
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            return pgEx.SqlState == PostgresErrorCodes.UniqueViolation;
        }

        // Supports SQLite unique constraint errors during integration tests
        return ex.InnerException?.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        ApiErrorResponse error)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        await JsonSerializer.SerializeAsync(context.Response.Body, error, ApiJsonOptions.Default, context.RequestAborted);
    }
}
