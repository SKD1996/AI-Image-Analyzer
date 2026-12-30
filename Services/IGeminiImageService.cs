using AIIntegration.Api.Models;

namespace AIIntegration.Api.Services;

/// <summary>
/// Generates images using Google Gemini multimodal image models (e.g. gemini-nano-banana-2.1).
/// </summary>
public interface IGeminiImageService
{
    Task<GenerateImageResponse> GenerateImageAsync(
        GenerateImageRequest request,
        CancellationToken cancellationToken = default);
}
