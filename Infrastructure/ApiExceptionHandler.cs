using AIIntegration.Api.Services;
using Google.GenAI;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AIIntegration.Api.Infrastructure;

/// <summary>
/// Converts domain, validation, and upstream Gemini errors into RFC 7807 ProblemDetails responses.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title) = exception switch
        {
            GeminiNotConfiguredException => (StatusCodes.Status503ServiceUnavailable, "Gemini API Not Configured"),
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid Request"),
            GeminiUpstreamException => (StatusCodes.Status502BadGateway, "Gemini Interactions API Error"),
            ClientError => (StatusCodes.Status502BadGateway, "Gemini API Error"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected Server Error")
        };

        if (statusCode >= 500)
        {
            logger.LogError(exception, "Unhandled error processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning(exception, "Request error processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }

        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Instance = httpContext.Request.Path
        }, cancellationToken);

        return true;
    }
}
