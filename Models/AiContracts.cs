using System.ComponentModel.DataAnnotations;

namespace AIIntegration.Api.Models;

public sealed record GenerateTextRequest(
    [Required, MinLength(1)] string Prompt,
    string? SystemInstruction = null,
    string? Model = null,
    [Range(0.0, 2.0)] float? Temperature = null,
    [Range(1, 65536)] int? MaxOutputTokens = null);

public sealed record ChatMessageDto(
    [Required] string Role,
    [Required, MinLength(1)] string Content);

public sealed record ChatRequest(
    [Required, MinLength(1)] IReadOnlyList<ChatMessageDto> Messages,
    string? SystemInstruction = null,
    string? Model = null,
    [Range(0.0, 2.0)] float? Temperature = null,
    [Range(1, 65536)] int? MaxOutputTokens = null);

public sealed record StructuredAnalysisRequest(
    [Required, MinLength(1)] string Text,
    string? Model = null);

public sealed record TextAnalysisResult(
    string Summary,
    string Sentiment,
    IReadOnlyList<string> KeyTopics,
    string Language);

public sealed record TokenUsageDto(
    long? InputTokens,
    long? OutputTokens,
    long? TotalTokens);

public sealed record AiResponse(
    string Text,
    string Model,
    TokenUsageDto? Usage);

public sealed record StructuredAnalysisResponse(
    TextAnalysisResult Analysis,
    string Model,
    TokenUsageDto? Usage);

public sealed record InteractionRequest(
    [Required, MinLength(1)] string Input,
    string? PreviousInteractionId = null,
    string? SystemInstruction = null,
    string? Model = null,
    bool Store = true);

public sealed record InteractionResponse(
    string InteractionId,
    string Status,
    string Text,
    string Model,
    TokenUsageDto? Usage);

public sealed record GenerateImageRequest(
    [Required, MinLength(1)] string Prompt,
    string? Model = null,
    string? AspectRatio = null,
    string? ImageSize = null);

public sealed record GeneratedImageDto(
    string MimeType,
    string Base64Data);

public sealed record GenerateImageResponse(
    string Model,
    string? Text,
    IReadOnlyList<GeneratedImageDto> Images,
    TokenUsageDto? Usage);

public sealed record ScanBase64ImageRequest(
    [Required, MinLength(1)] string ImageBase64,
    string? MimeType = null,
    string? Prompt = null,
    string? Model = null);

public sealed record DetectedObjectDto(
    string Name,
    string Category,
    double Confidence,
    string Position,
    string? Description,
    IReadOnlyList<int>? Box2d);

public sealed record ObjectScanResult(
    string SceneSummary,
    IReadOnlyList<DetectedObjectDto> Objects,
    IReadOnlyList<string> VisibleText);

public sealed record ObjectScanResponse(
    ObjectScanResult Scan,
    string Model,
    TokenUsageDto? Usage);
