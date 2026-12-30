using System.Runtime.CompilerServices;
using System.Text.Json;
using AIIntegration.Api.Models;
using AIIntegration.Api.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Services;

/// <summary>
/// Gemini AI service built on top of <see cref="IChatClient"/> provided by <c>Google.GenAI</c>.
/// </summary>
public sealed class GeminiService : IGeminiService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IChatClient? _chatClient;
    private readonly GeminiOptions _options;
    private readonly ILogger<GeminiService> _logger;

    public GeminiService(
        IOptions<GeminiOptions> options,
        ILogger<GeminiService> logger,
        IChatClient? chatClient = null)
    {
        _options = options.Value;
        _logger = logger;
        _chatClient = chatClient;
    }

    public bool IsConfigured => _chatClient is not null;

    public async Task<AiResponse> GenerateAsync(
        GenerateTextRequest request,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var messages = BuildMessages(
            [new ChatMessageDto("user", request.Prompt)],
            request.SystemInstruction);

        var chatOptions = BuildChatOptions(
            request.Model,
            request.Temperature,
            request.MaxOutputTokens);

        _logger.LogInformation("Generating Gemini response using model {Model}", chatOptions.ModelId);
        var response = await client.GetResponseAsync(messages, chatOptions, cancellationToken);

        return ToAiResponse(response, chatOptions.ModelId!);
    }

    public async Task<AiResponse> ChatAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var messages = BuildMessages(request.Messages, request.SystemInstruction);
        var chatOptions = BuildChatOptions(
            request.Model,
            request.Temperature,
            request.MaxOutputTokens);

        _logger.LogInformation("Running Gemini chat with {Count} message(s) using model {Model}",
            request.Messages.Count, chatOptions.ModelId);

        var response = await client.GetResponseAsync(messages, chatOptions, cancellationToken);
        return ToAiResponse(response, chatOptions.ModelId!);
    }

    public async IAsyncEnumerable<string> StreamChatAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var messages = BuildMessages(request.Messages, request.SystemInstruction);
        var chatOptions = BuildChatOptions(
            request.Model,
            request.Temperature,
            request.MaxOutputTokens);

        _logger.LogInformation("Streaming Gemini chat using model {Model}", chatOptions.ModelId);

        await foreach (var update in client.GetStreamingResponseAsync(messages, chatOptions, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return update.Text;
            }
        }
    }

    public async Task<StructuredAnalysisResponse> AnalyzeStructuredAsync(
        StructuredAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        var client = RequireClient();
        var modelId = ResolveModel(request.Model);

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System,
                "Analyze the provided text and return a concise summary, overall sentiment (Positive, Negative, Neutral, or Mixed), key topics, and detected language."),
            new(ChatRole.User, request.Text)
        };

        var chatOptions = new ChatOptions
        {
            ModelId = modelId,
            Temperature = 0.2f,
            ResponseFormat = ChatResponseFormat.ForJsonSchema<TextAnalysisResult>(
                JsonOptions,
                schemaName: nameof(TextAnalysisResult),
                schemaDescription: "Structured summary, sentiment, key topics, and language of the analyzed text.")
        };

        _logger.LogInformation("Running structured analysis using model {Model}", modelId);
        var response = await client.GetResponseAsync(messages, chatOptions, cancellationToken);

        var parsed = JsonSerializer.Deserialize<TextAnalysisResult>(response.Text, JsonOptions)
            ?? throw new InvalidOperationException("Gemini returned an empty or invalid structured JSON payload.");

        return new StructuredAnalysisResponse(
            parsed,
            response.ModelId ?? modelId,
            ToUsageDto(response.Usage));
    }

    private IChatClient RequireClient()
    {
        if (_chatClient is not null)
        {
            return _chatClient;
        }

        throw new GeminiNotConfiguredException(
            "Gemini API key is not configured. Set the GEMINI_API_KEY environment variable, " +
            "or run: dotnet user-secrets set \"Gemini:ApiKey\" \"<YOUR_API_KEY>\".");
    }

    private List<ChatMessage> BuildMessages(
        IEnumerable<ChatMessageDto> incoming,
        string? systemInstruction)
    {
        var messages = new List<ChatMessage>();

        var effectiveSystem = string.IsNullOrWhiteSpace(systemInstruction)
            ? _options.DefaultSystemInstruction
            : systemInstruction;

        if (!string.IsNullOrWhiteSpace(effectiveSystem))
        {
            messages.Add(new ChatMessage(ChatRole.System, effectiveSystem));
        }

        foreach (var item in incoming)
        {
            messages.Add(new ChatMessage(ParseRole(item.Role), item.Content));
        }

        return messages;
    }

    private ChatOptions BuildChatOptions(string? model, float? temperature, int? maxOutputTokens)
    {
        return new ChatOptions
        {
            ModelId = ResolveModel(model),
            Temperature = temperature ?? _options.Temperature,
            MaxOutputTokens = maxOutputTokens ?? _options.MaxOutputTokens
        };
    }

    private string ResolveModel(string? requestedModel)
    {
        return string.IsNullOrWhiteSpace(requestedModel)
            ? _options.DefaultModel
            : requestedModel.Trim();
    }

    private static ChatRole ParseRole(string role)
    {
        return role.Trim().ToLowerInvariant() switch
        {
            "user" => ChatRole.User,
            "assistant" or "model" => ChatRole.Assistant,
            "system" => ChatRole.System,
            _ => throw new ArgumentException(
                $"Unsupported role '{role}'. Expected 'user', 'assistant', or 'system'.",
                nameof(role))
        };
    }

    private static AiResponse ToAiResponse(ChatResponse response, string fallbackModel)
    {
        return new AiResponse(
            response.Text,
            response.ModelId ?? fallbackModel,
            ToUsageDto(response.Usage));
    }

    private static TokenUsageDto? ToUsageDto(UsageDetails? usage)
    {
        if (usage is null)
        {
            return null;
        }

        return new TokenUsageDto(
            usage.InputTokenCount,
            usage.OutputTokenCount,
            usage.TotalTokenCount);
    }
}

public sealed class GeminiNotConfiguredException(string message) : InvalidOperationException(message);
