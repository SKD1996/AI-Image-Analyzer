using System.Text.Json;
using AIIntegration.Api.Models;
using AIIntegration.Api.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Services;

/// <summary>
/// Multimodal vision service built on <see cref="IChatClient"/> (<c>Google.GenAI</c>) for camera object scanning.
/// </summary>
public sealed class GeminiVisionService(
    IOptions<GeminiOptions> options,
    ILogger<GeminiVisionService> logger,
    IChatClient? chatClient = null) : IGeminiVisionService
{
    public const int MaxImageBytes = 10 * 1024 * 1024; // 10 MB

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif",
        "image/heic",
        "image/heif"
    };

    private const string SystemPrompt = """
        You are a real-time camera object detection assistant.
        Identify all clearly visible objects in the image.
        For each object return:
        - name: short, specific object name (e.g. "coffee mug", "laptop", "water bottle")
        - category: broad category (e.g. "electronics", "furniture", "drinkware", "person", "plant", "document")
        - confidence: estimated confidence from 0.0 to 1.0
        - position: spatial location in frame (e.g. "center", "top-left", "bottom-right", "foreground")
        - description: brief visual detail (color, state, material)
        - box2d: approximate bounding box [ymin, xmin, ymax, xmax] normalized on a 0 to 1000 scale
        Also provide a concise sceneSummary and any readable visibleText (labels, signs, screens).
        """;

    private readonly GeminiOptions _options = options.Value;

    public async Task<ObjectScanResponse> ScanObjectsAsync(
        ReadOnlyMemory<byte> imageBytes,
        string mimeType,
        string? prompt = null,
        string? model = null,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();

        if (imageBytes.IsEmpty)
        {
            throw new ArgumentException("Image payload cannot be empty.", nameof(imageBytes));
        }

        if (imageBytes.Length > MaxImageBytes)
        {
            throw new ArgumentException(
                $"Image exceeds maximum allowed size of {MaxImageBytes / (1024 * 1024)} MB.",
                nameof(imageBytes));
        }

        var normalizedMime = NormalizeMimeType(mimeType);
        var modelId = string.IsNullOrWhiteSpace(model)
            ? _options.DefaultModel
            : model.Trim();

        var userPrompt = string.IsNullOrWhiteSpace(prompt)
            ? "Scan this camera image and list every visible object and readable text."
            : prompt.Trim();

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User,
            [
                new TextContent(userPrompt),
                new DataContent(imageBytes, normalizedMime)
            ])
        };

        var chatOptions = new ChatOptions
        {
            ModelId = modelId,
            Temperature = 0.2f,
            ResponseFormat = ChatResponseFormat.ForJsonSchema<ObjectScanResult>(
                JsonOptions,
                schemaName: nameof(ObjectScanResult),
                schemaDescription: "Detected objects, bounding boxes, scene summary, and visible text from an image.")
        };

        logger.LogInformation(
            "Scanning image ({Bytes} bytes, {MimeType}) using model {Model}",
            imageBytes.Length, normalizedMime, modelId);

        var response = await client.GetResponseAsync(messages, chatOptions, cancellationToken);

        var scan = JsonSerializer.Deserialize<ObjectScanResult>(response.Text, JsonOptions)
            ?? throw new InvalidOperationException("Gemini returned an empty or invalid object scan JSON payload.");

        TokenUsageDto? usage = response.Usage is { } u
            ? new TokenUsageDto(u.InputTokenCount, u.OutputTokenCount, u.TotalTokenCount)
            : null;

        return new ObjectScanResponse(scan, response.ModelId ?? modelId, usage);
    }

    public Task<ObjectScanResponse> ScanBase64ObjectsAsync(
        ScanBase64ImageRequest request,
        CancellationToken cancellationToken = default)
    {
        var (bytes, detectedMime) = DecodeBase64Image(request.ImageBase64, request.MimeType);
        return ScanObjectsAsync(bytes, detectedMime, request.Prompt, request.Model, cancellationToken);
    }

    internal static (byte[] Bytes, string MimeType) DecodeBase64Image(string input, string? explicitMimeType)
    {
        var trimmed = input.Trim();
        var mimeType = explicitMimeType;

        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIndex = trimmed.IndexOf(',');
            if (commaIndex <= 5)
            {
                throw new ArgumentException("Invalid data URL format.", nameof(input));
            }

            var header = trimmed[5..commaIndex];
            var semiIndex = header.IndexOf(';');
            var dataUrlMime = semiIndex >= 0 ? header[..semiIndex] : header;
            if (string.IsNullOrWhiteSpace(mimeType) && !string.IsNullOrWhiteSpace(dataUrlMime))
            {
                mimeType = dataUrlMime;
            }

            trimmed = trimmed[(commaIndex + 1)..];
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(trimmed);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("ImageBase64 is not valid base64 data.", nameof(input), ex);
        }

        return (bytes, string.IsNullOrWhiteSpace(mimeType) ? "image/jpeg" : mimeType);
    }

    private static string NormalizeMimeType(string? mimeType)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            throw new ArgumentException("Image MIME type is required.", nameof(mimeType));
        }

        var normalized = mimeType.Trim().ToLowerInvariant();
        if (normalized == "image/jpg")
        {
            normalized = "image/jpeg";
        }

        if (!AllowedMimeTypes.Contains(normalized))
        {
            throw new ArgumentException(
                $"Unsupported image MIME type '{mimeType}'. Supported types: {string.Join(", ", AllowedMimeTypes)}.",
                nameof(mimeType));
        }

        return normalized;
    }

    private IChatClient RequireClient()
    {
        if (chatClient is not null)
        {
            return chatClient;
        }

        throw new GeminiNotConfiguredException(
            "Gemini API key is not configured. Set the GEMINI_API_KEY environment variable, " +
            "or run: dotnet user-secrets set \"Gemini:ApiKey\" \"<YOUR_API_KEY>\".");
    }
}
