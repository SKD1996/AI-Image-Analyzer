using AIIntegration.Api.Models;
using AIIntegration.Api.Options;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Services;

/// <summary>
/// Generates images via <see cref="Client.Models"/> (<c>GenerateContentAsync</c>) using Gemini Nano Banana models.
/// </summary>
public sealed class GeminiImageService(
    IOptions<GeminiOptions> options,
    ILogger<GeminiImageService> logger,
    Client? genAiClient = null) : IGeminiImageService
{
    private static readonly HashSet<string> AllowedAspectRatios =
    [
        "1:1", "2:3", "3:2", "3:4", "4:3", "9:16", "16:9", "21:9"
    ];

    private static readonly HashSet<string> AllowedImageSizes = ["1K", "2K", "4K"];

    private readonly GeminiOptions _options = options.Value;

    public async Task<GenerateImageResponse> GenerateImageAsync(
        GenerateImageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (genAiClient is null)
        {
            throw new GeminiNotConfiguredException(
                "Gemini API key is not configured. Set the GEMINI_API_KEY environment variable, " +
                "or run: dotnet user-secrets set \"Gemini:ApiKey\" \"<YOUR_API_KEY>\".");
        }

        ValidateImageOptions(request);

        var model = string.IsNullOrWhiteSpace(request.Model)
            ? _options.DefaultImageModel
            : request.Model.Trim();

        var config = new GenerateContentConfig
        {
            ResponseModalities = ["TEXT", "IMAGE"],
            ImageConfig = BuildImageConfig(request)
        };

        logger.LogInformation("Generating image using model {Model}", model);

        var response = await genAiClient.Models.GenerateContentAsync(
            model: model,
            contents: request.Prompt,
            config: config,
            cancellationToken: cancellationToken);

        return MapResponse(response, model);
    }

    internal static GenerateImageResponse MapResponse(GenerateContentResponse response, string fallbackModel)
    {
        var images = new List<GeneratedImageDto>();
        var textParts = new List<string>();

        var parts = response.Parts ?? response.Candidates?.FirstOrDefault()?.Content?.Parts;
        if (parts is not null)
        {
            foreach (var part in parts)
            {
                if (!string.IsNullOrWhiteSpace(part.Text))
                {
                    textParts.Add(part.Text);
                }

                if (part.InlineData?.Data is { Length: > 0 } data)
                {
                    var mimeType = string.IsNullOrWhiteSpace(part.InlineData.MimeType)
                        ? "image/png"
                        : part.InlineData.MimeType;

                    images.Add(new GeneratedImageDto(mimeType, Convert.ToBase64String(data)));
                }
            }
        }

        TokenUsageDto? usage = response.UsageMetadata is { } meta
            ? new TokenUsageDto(meta.PromptTokenCount, meta.CandidatesTokenCount, meta.TotalTokenCount)
            : null;

        var combinedText = textParts.Count > 0 ? string.Join("\n", textParts) : null;

        return new GenerateImageResponse(
            response.ModelVersion ?? fallbackModel,
            combinedText,
            images,
            usage);
    }

    private static void ValidateImageOptions(GenerateImageRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.AspectRatio) &&
            !AllowedAspectRatios.Contains(request.AspectRatio.Trim()))
        {
            throw new ArgumentException(
                $"Unsupported aspectRatio '{request.AspectRatio}'. Supported values: {string.Join(", ", AllowedAspectRatios)}.",
                nameof(request.AspectRatio));
        }

        if (!string.IsNullOrWhiteSpace(request.ImageSize) &&
            !AllowedImageSizes.Contains(request.ImageSize.Trim().ToUpperInvariant()))
        {
            throw new ArgumentException(
                $"Unsupported imageSize '{request.ImageSize}'. Supported values: {string.Join(", ", AllowedImageSizes)}.",
                nameof(request.ImageSize));
        }
    }

    private static ImageConfig? BuildImageConfig(GenerateImageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.AspectRatio) && string.IsNullOrWhiteSpace(request.ImageSize))
        {
            return null;
        }

        return new ImageConfig
        {
            AspectRatio = string.IsNullOrWhiteSpace(request.AspectRatio) ? null : request.AspectRatio.Trim(),
            ImageSize = string.IsNullOrWhiteSpace(request.ImageSize) ? null : request.ImageSize.Trim().ToUpperInvariant()
        };
    }
}
