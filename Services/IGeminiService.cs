using AIIntegration.Api.Models;

namespace AIIntegration.Api.Services;

/// <summary>
/// Provides text generation, multi-turn chat, streaming, and structured JSON analysis powered by Google Gemini.
/// </summary>
public interface IGeminiService
{
    bool IsConfigured { get; }

    Task<AiResponse> GenerateAsync(GenerateTextRequest request, CancellationToken cancellationToken = default);

    Task<AiResponse> ChatAsync(ChatRequest request, CancellationToken cancellationToken = default);

    IAsyncEnumerable<string> StreamChatAsync(ChatRequest request, CancellationToken cancellationToken = default);

    Task<StructuredAnalysisResponse> AnalyzeStructuredAsync(
        StructuredAnalysisRequest request,
        CancellationToken cancellationToken = default);
}
