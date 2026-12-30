using AIIntegration.Api.Models;

namespace AIIntegration.Api.Services;

/// <summary>
/// Calls the Google Gemini Interactions API (/v1beta/interactions) for stateful, turn-based AI interactions.
/// </summary>
public interface IGeminiInteractionsService
{
    Task<InteractionResponse> InteractAsync(
        InteractionRequest request,
        CancellationToken cancellationToken = default);
}
