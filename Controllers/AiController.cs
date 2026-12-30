using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using AIIntegration.Api.Models;
using AIIntegration.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace AIIntegration.Api.Controllers;

[ApiController]
[Route("api/ai")]
[Produces("application/json")]
public sealed class AiController(
    IGeminiService geminiService,
    IGeminiInteractionsService interactionsService,
    IGeminiImageService imageService,
    IGeminiVisionService visionService) : ControllerBase
{
    /// <summary>
    /// Generates a single-turn completion from a prompt using Google Gemini.
    /// </summary>
    [HttpPost("generate")]
    [ProducesResponseType<AiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AiResponse>> Generate(
        [FromBody] GenerateTextRequest request,
        CancellationToken cancellationToken)
    {
        var result = await geminiService.GenerateAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Runs a multi-turn chat completion using conversation history.
    /// </summary>
    [HttpPost("chat")]
    [ProducesResponseType<AiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AiResponse>> Chat(
        [FromBody] ChatRequest request,
        CancellationToken cancellationToken)
    {
        var result = await geminiService.ChatAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Streams chat completion chunks over Server-Sent Events (SSE).
    /// </summary>
    [HttpPost("chat/stream")]
    [Produces("text/event-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task StreamChat(
        [FromBody] ChatRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";

        await foreach (var chunk in geminiService.StreamChatAsync(request, cancellationToken))
        {
            var payload = JsonSerializer.Serialize(new { text = chunk });
            await Response.WriteAsync($"data: {payload}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
        }

        await Response.WriteAsync("data: [DONE]\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Performs structured JSON analysis (summary, sentiment, key topics, language) using Gemini JSON Schema mode.
    /// </summary>
    [HttpPost("analyze")]
    [ProducesResponseType<StructuredAnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<StructuredAnalysisResponse>> Analyze(
        [FromBody] StructuredAnalysisRequest request,
        CancellationToken cancellationToken)
    {
        var result = await geminiService.AnalyzeStructuredAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Calls the Google Gemini Interactions API (/v1beta/interactions) with optional previousInteractionId chaining.
    /// </summary>
    [HttpPost("interact")]
    [ProducesResponseType<InteractionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<InteractionResponse>> Interact(
        [FromBody] InteractionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await interactionsService.InteractAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Generates an image using Google Gemini Nano Banana (gemini-nano-banana-2.1 by default) and returns base64 JSON.
    /// </summary>
    [HttpPost("image")]
    [ProducesResponseType<GenerateImageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<GenerateImageResponse>> GenerateImage(
        [FromBody] GenerateImageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await imageService.GenerateImageAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Generates an image using Google Gemini Nano Banana and returns the raw binary image file.
    /// </summary>
    [HttpPost("image/file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GenerateImageFile(
        [FromBody] GenerateImageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await imageService.GenerateImageAsync(request, cancellationToken);
        var first = result.Images.FirstOrDefault();
        if (first is null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "No Image Generated",
                Detail = result.Text ?? "The model returned no image content."
            });
        }

        var bytes = Convert.FromBase64String(first.Base64Data);
        return File(bytes, first.MimeType);
    }

    /// <summary>
    /// Scans an uploaded image (e.g. camera snapshot) and returns detected visible objects, positions, and text.
    /// </summary>
    [HttpPost("vision/scan")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<ObjectScanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ObjectScanResponse>> ScanImage(
        [FromForm] ScanImageFormRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Image is null || request.Image.Length == 0)
        {
            throw new ArgumentException("An image file is required.", nameof(request.Image));
        }

        if (request.Image.Length > GeminiVisionService.MaxImageBytes)
        {
            throw new ArgumentException(
                $"Image exceeds maximum allowed size of {GeminiVisionService.MaxImageBytes / (1024 * 1024)} MB.",
                nameof(request.Image));
        }

        await using var ms = new MemoryStream((int)request.Image.Length);
        await request.Image.CopyToAsync(ms, cancellationToken);

        var result = await visionService.ScanObjectsAsync(
            ms.ToArray(),
            request.Image.ContentType,
            request.Prompt,
            request.Model,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// Scans a base64 or data-URL camera frame (e.g. from browser canvas.toDataURL) and returns detected visible objects.
    /// </summary>
    [HttpPost("vision/scan-base64")]
    [ProducesResponseType<ObjectScanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ObjectScanResponse>> ScanBase64Image(
        [FromBody] ScanBase64ImageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await visionService.ScanBase64ObjectsAsync(request, cancellationToken);
        return Ok(result);
    }
}

public sealed class ScanImageFormRequest
{
    [Required]
    public IFormFile Image { get; set; } = default!;

    public string? Prompt { get; set; }

    public string? Model { get; set; }
}
