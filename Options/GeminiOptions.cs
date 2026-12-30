namespace AIIntegration.Api.Options;

/// <summary>
/// Configuration options for integrating with the Google Gemini API.
/// </summary>
public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";

    /// <summary>
    /// Google AI Studio (Gemini Developer API) key.
    /// Can also be supplied via the GEMINI_API_KEY environment variable or dotnet user-secrets.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Default Gemini model ID used when a text/chat request does not override it.
    /// </summary>
    public string DefaultModel { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>
    /// Default Gemini model ID used for image generation requests.
    /// </summary>
    public string DefaultImageModel { get; set; } = "gemini-nano-banana-2.1";

    /// <summary>
    /// Optional default system instruction applied when a request does not specify one.
    /// </summary>
    public string? DefaultSystemInstruction { get; set; }

    /// <summary>
    /// Default sampling temperature (0.0 to 2.0).
    /// </summary>
    public float? Temperature { get; set; } = 0.7f;

    /// <summary>
    /// Optional maximum number of output tokens per response.
    /// </summary>
    public int? MaxOutputTokens { get; set; }
}
