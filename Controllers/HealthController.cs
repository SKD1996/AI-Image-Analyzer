using AIIntegration.Api.Options;
using AIIntegration.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Controllers;

[ApiController]
[Route("api/health")]
public sealed class HealthController(
    IGeminiService geminiService,
    IOptions<GeminiOptions> geminiOptions) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new
        {
            status = "healthy",
            provider = "Google Gemini",
            defaultModel = geminiOptions.Value.DefaultModel,
            defaultImageModel = geminiOptions.Value.DefaultImageModel,
            geminiConfigured = geminiService.IsConfigured,
            timestampUtc = DateTimeOffset.UtcNow
        });
    }
}
