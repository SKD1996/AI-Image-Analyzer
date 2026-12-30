using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIIntegration.Api.Models;
using AIIntegration.Api.Options;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Services;

/// <summary>
/// REST client for the Google Gemini Interactions API (https://generativelanguage.googleapis.com/v1beta/interactions).
/// </summary>
public sealed class GeminiInteractionsService(
    HttpClient httpClient,
    IOptions<GeminiOptions> options,
    ILogger<GeminiInteractionsService> logger) : IGeminiInteractionsService
{
    private const string InteractionsPath = "v1beta/interactions";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly GeminiOptions _options = options.Value;

    public async Task<InteractionResponse> InteractAsync(
        InteractionRequest request,
        CancellationToken cancellationToken = default)
    {
        var apiKey = ResolveApiKey();
        var model = string.IsNullOrWhiteSpace(request.Model)
            ? _options.DefaultModel
            : request.Model.Trim();

        var systemInstruction = string.IsNullOrWhiteSpace(request.SystemInstruction)
            ? _options.DefaultSystemInstruction
            : request.SystemInstruction;

        var payload = new
        {
            model,
            input = request.Input,
            previous_interaction_id = string.IsNullOrWhiteSpace(request.PreviousInteractionId)
                ? null
                : request.PreviousInteractionId.Trim(),
            system_instruction = string.IsNullOrWhiteSpace(systemInstruction)
                ? null
                : systemInstruction,
            store = request.Store
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, InteractionsPath)
        {
            Content = JsonContent.Create(payload, options: JsonOptions)
        };
        httpRequest.Headers.Add("x-goog-api-key", apiKey);

        logger.LogInformation(
            "Calling Gemini Interactions API with model {Model} (previousInteractionId: {HasPrevious})",
            model,
            !string.IsNullOrWhiteSpace(request.PreviousInteractionId));

        using var httpResponse = await httpClient.SendAsync(httpRequest, cancellationToken);
        var responseJson = await httpResponse.Content.ReadAsStringAsync(cancellationToken);

        if (!httpResponse.IsSuccessStatusCode)
        {
            throw new GeminiUpstreamException(
                $"Gemini Interactions API returned {(int)httpResponse.StatusCode} ({httpResponse.ReasonPhrase}): {responseJson}",
                httpResponse.StatusCode);
        }

        using var doc = JsonDocument.Parse(responseJson);
        var root = doc.RootElement;

        var interactionId = GetStringProperty(root, "id") ?? string.Empty;
        var status = GetStringProperty(root, "status") ?? "completed";
        var text = ExtractModelOutputText(root);
        var usage = ExtractUsage(root);

        return new InteractionResponse(interactionId, status, text, model, usage);
    }

    private string ResolveApiKey()
    {
        var apiKey = !string.IsNullOrWhiteSpace(_options.ApiKey)
            ? _options.ApiKey
            : Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GeminiNotConfiguredException(
                "Gemini API key is not configured. Set the GEMINI_API_KEY environment variable, " +
                "or run: dotnet user-secrets set \"Gemini:ApiKey\" \"<YOUR_API_KEY>\".");
        }

        return apiKey;
    }

    private static string ExtractModelOutputText(JsonElement root)
    {
        var builder = new StringBuilder();

        if (root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
        {
            AppendTextFromItems(steps, filterModelOutput: true, builder);
        }

        if (builder.Length == 0 &&
            root.TryGetProperty("outputs", out var outputs) &&
            outputs.ValueKind == JsonValueKind.Array)
        {
            AppendTextFromItems(outputs, filterModelOutput: false, builder);
        }

        if (builder.Length == 0)
        {
            var topText = GetStringProperty(root, "output_text");
            if (!string.IsNullOrEmpty(topText))
            {
                builder.Append(topText);
            }
        }

        return builder.ToString();
    }

    private static void AppendTextFromItems(JsonElement items, bool filterModelOutput, StringBuilder builder)
    {
        foreach (var item in items.EnumerateArray())
        {
            if (filterModelOutput &&
                GetStringProperty(item, "type") is { } stepType &&
                !string.Equals(stepType, "model_output", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (GetStringProperty(item, "text") is { Length: > 0 } directText)
            {
                builder.Append(directText);
            }

            if (item.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            {
                foreach (var part in content.EnumerateArray())
                {
                    if (GetStringProperty(part, "text") is { Length: > 0 } partText)
                    {
                        builder.Append(partText);
                    }
                }
            }
        }
    }

    private static TokenUsageDto? ExtractUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new TokenUsageDto(
            GetLongProperty(usage, "total_input_tokens") ?? GetLongProperty(usage, "input_tokens"),
            GetLongProperty(usage, "total_output_tokens") ?? GetLongProperty(usage, "output_tokens"),
            GetLongProperty(usage, "total_tokens"));
    }

    private static string? GetStringProperty(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    private static long? GetLongProperty(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var prop) && prop.TryGetInt64(out var value)
            ? value
            : null;
    }
}

public sealed class GeminiUpstreamException(string message, System.Net.HttpStatusCode statusCode)
    : HttpRequestException(message, inner: null, statusCode);
