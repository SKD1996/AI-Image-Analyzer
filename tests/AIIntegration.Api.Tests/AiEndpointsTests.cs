using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using AIIntegration.Api.Models;
using AIIntegration.Api.Services;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIIntegration.Api.Tests;

public sealed class AiEndpointsTests
{
    [Fact]
    public async Task Health_ReturnsHealthy_AndNotConfigured_WhenNoApiKey()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("healthy", json.GetProperty("status").GetString());
        Assert.False(json.GetProperty("geminiConfigured").GetBoolean());
    }

    [Fact]
    public async Task Generate_Returns503ProblemDetails_WhenApiKeyMissing()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/generate", new GenerateTextRequest("Hello"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(503, problem.Status);
        Assert.Contains("GEMINI_API_KEY", problem.Detail);
    }

    [Fact]
    public async Task Generate_ReturnsAiResponse_WhenConfigured()
    {
        var fakeClient = new FakeChatClient
        {
            NextResponseText = "DI makes ASP.NET Core modular.",
            NextModelId = "gemini-3.5-flash-lite"
        };

        await using var factory = new FakeAiApiFactory(fakeClient);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/generate", new GenerateTextRequest(
            Prompt: "Explain DI",
            SystemInstruction: "Be concise."));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(body);
        Assert.Equal("DI makes ASP.NET Core modular.", body.Text);
        Assert.Equal("gemini-3.5-flash-lite", body.Model);
        Assert.NotNull(body.Usage);
        Assert.Equal(10, body.Usage.InputTokens);
        Assert.Equal(20, body.Usage.OutputTokens);
        Assert.Equal(2, fakeClient.LastMessages.Count);
        Assert.Equal(ChatRole.System, fakeClient.LastMessages[0].Role);
        Assert.Equal(ChatRole.User, fakeClient.LastMessages[1].Role);
    }

    [Fact]
    public async Task Chat_ReturnsBadRequest_WhenRoleUnsupported()
    {
        await using var factory = new FakeAiApiFactory(new FakeChatClient());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/chat", new ChatRequest(
            Messages: [new ChatMessageDto("invalid_role", "Hi")]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChatStream_StreamsServerSentEvents()
    {
        var fakeClient = new FakeChatClient
        {
            StreamChunks = ["Hello ", "from ", "Gemini!"]
        };

        await using var factory = new FakeAiApiFactory(fakeClient);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/chat/stream", new ChatRequest(
            Messages: [new ChatMessageDto("user", "Say hi")]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("Hello ", raw);
        Assert.Contains("from ", raw);
        Assert.Contains("Gemini!", raw);
        Assert.Contains("data: [DONE]", raw);
    }

    [Fact]
    public async Task Analyze_ReturnsStructuredAnalysis()
    {
        var expected = new TextAnalysisResult(
            Summary: "Overview of .NET 10 AI integration.",
            Sentiment: "Positive",
            KeyTopics: [".NET 10", "Gemini", "OpenAPI"],
            Language: "English");

        var fakeClient = new FakeChatClient
        {
            NextResponseText = JsonSerializer.Serialize(expected, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };

        await using var factory = new FakeAiApiFactory(fakeClient);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/analyze", new StructuredAnalysisRequest(
            Text: ".NET 10 integrates seamlessly with Google Gemini."));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<StructuredAnalysisResponse>();
        Assert.NotNull(body);
        Assert.Equal(expected.Summary, body.Analysis.Summary);
        Assert.Equal(expected.Sentiment, body.Analysis.Sentiment);
        Assert.Equal(expected.KeyTopics, body.Analysis.KeyTopics);
        Assert.Equal(expected.Language, body.Analysis.Language);
        Assert.IsType<ChatResponseFormatJson>(fakeClient.LastOptions?.ResponseFormat);
    }

    [Fact]
    public async Task OpenApi_Endpoint_ReturnsDocumentInDevelopment()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("/api/ai/generate", json);
        Assert.Contains("/api/ai/chat", json);
        Assert.Contains("/api/ai/interact", json);
        Assert.Contains("/api/ai/image", json);
        Assert.Contains("/api/ai/image/file", json);
        Assert.Contains("/api/ai/vision/scan", json);
        Assert.Contains("/api/ai/vision/scan-base64", json);
    }

    [Fact]
    public async Task VisionScan_Returns503ProblemDetails_WhenApiKeyMissing()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent([1, 2, 3, 4]);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");
        form.Add(fileContent, "image", "frame.jpg");

        var response = await client.PostAsync("/api/ai/vision/scan", form);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task VisionScan_MultipartUpload_DetectsObjects()
    {
        var expected = new ObjectScanResult(
            SceneSummary: "A desk with a coffee mug and laptop.",
            Objects:
            [
                new DetectedObjectDto("coffee mug", "drinkware", 0.96, "center-left", "ceramic white mug", [300, 120, 620, 350]),
                new DetectedObjectDto("laptop", "electronics", 0.99, "center", "open silver laptop", [150, 360, 780, 900])
            ],
            VisibleText: ["COFFEE"]);

        var fakeClient = new FakeChatClient
        {
            NextResponseText = JsonSerializer.Serialize(expected, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };

        await using var factory = new FakeAiApiFactory(fakeClient);
        using var client = factory.CreateClient();

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent([137, 80, 78, 71]);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(fileContent, "image", "camera.png");
        form.Add(new StringContent("What is on my desk?"), "prompt");

        var response = await client.PostAsync("/api/ai/vision/scan", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ObjectScanResponse>();
        Assert.NotNull(body);
        Assert.Equal(expected.SceneSummary, body.Scan.SceneSummary);
        Assert.Equal(2, body.Scan.Objects.Count);
        Assert.Equal("coffee mug", body.Scan.Objects[0].Name);
        Assert.Equal(["COFFEE"], body.Scan.VisibleText);

        var userMessage = Assert.Single(fakeClient.LastMessages, m => m.Role == ChatRole.User);
        var dataContent = Assert.Single(userMessage.Contents.OfType<DataContent>());
        Assert.Equal("image/png", dataContent.MediaType);
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, dataContent.Data.ToArray());
    }

    [Fact]
    public async Task VisionScanBase64_DataUrl_DecodesMimeAndDetectsObjects()
    {
        var expected = new ObjectScanResult(
            SceneSummary: "A water bottle on a wooden table.",
            Objects:
            [
                new DetectedObjectDto("water bottle", "drinkware", 0.94, "center", "clear plastic bottle", [100, 400, 800, 600])
            ],
            VisibleText: []);

        var fakeClient = new FakeChatClient
        {
            NextResponseText = JsonSerializer.Serialize(expected, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };

        await using var factory = new FakeAiApiFactory(fakeClient);
        using var client = factory.CreateClient();

        var base64 = Convert.ToBase64String([255, 216, 255, 224]);
        var response = await client.PostAsJsonAsync("/api/ai/vision/scan-base64", new ScanBase64ImageRequest(
            ImageBase64: $"data:image/jpeg;base64,{base64}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ObjectScanResponse>();
        Assert.NotNull(body);
        Assert.Single(body.Scan.Objects);
        Assert.Equal("water bottle", body.Scan.Objects[0].Name);

        var userMessage = Assert.Single(fakeClient.LastMessages, m => m.Role == ChatRole.User);
        var dataContent = Assert.Single(userMessage.Contents.OfType<DataContent>());
        Assert.Equal("image/jpeg", dataContent.MediaType);
    }

    [Fact]
    public async Task VisionScanBase64_ReturnsBadRequest_WhenBase64Invalid()
    {
        await using var factory = new FakeAiApiFactory(new FakeChatClient());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/vision/scan-base64", new ScanBase64ImageRequest(
            ImageBase64: "not-valid-base64!!!"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GenerateImage_Returns503ProblemDetails_WhenApiKeyMissing()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/image", new GenerateImageRequest("A cute robot"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(503, problem.Status);
    }

    [Fact]
    public async Task GenerateImage_ReturnsBase64Json_WhenConfigured()
    {
        var fakeImageService = new FakeImageService();
        await using var factory = new FakeAiApiFactory(new FakeChatClient(), imageService: fakeImageService);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/image", new GenerateImageRequest(
            Prompt: "A glowing server cube",
            AspectRatio: "16:9",
            ImageSize: "1K"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<GenerateImageResponse>();
        Assert.NotNull(body);
        Assert.Equal("gemini-nano-banana-2.1", body.Model);
        Assert.Single(body.Images);
        Assert.Equal("image/png", body.Images[0].MimeType);
        Assert.Equal(Convert.ToBase64String([1, 2, 3, 4]), body.Images[0].Base64Data);
    }

    [Fact]
    public async Task GenerateImageFile_ReturnsBinaryImage()
    {
        var fakeImageService = new FakeImageService();
        await using var factory = new FakeAiApiFactory(new FakeChatClient(), imageService: fakeImageService);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/image/file", new GenerateImageRequest("A cute cat"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, bytes);
    }

    [Fact]
    public async Task GenerateImage_ReturnsBadRequest_WhenAspectRatioInvalid()
    {
        var service = new GeminiImageService(
            Microsoft.Extensions.Options.Options.Create(new Options.GeminiOptions()),
            NullLogger<GeminiImageService>.Instance,
            new Client(apiKey: "dummy-key"));

        await using var factory = new FakeAiApiFactory(new FakeChatClient(), imageService: service);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/image", new GenerateImageRequest(
            Prompt: "Test",
            AspectRatio: "99:99"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void GeminiImageService_MapResponse_ExtractsInlineImageAndUsage()
    {
        var raw = new GenerateContentResponse
        {
            ModelVersion = "gemini-nano-banana-2.1",
            Candidates =
            [
                new Candidate
                {
                    Content = new Content
                    {
                        Parts =
                        [
                            new Part { Text = "Here is your image." },
                            new Part
                            {
                                InlineData = new Blob
                                {
                                    MimeType = "image/png",
                                    Data = [10, 20, 30]
                                }
                            }
                        ]
                    }
                }
            ],
            UsageMetadata = new GenerateContentResponseUsageMetadata
            {
                PromptTokenCount = 15,
                CandidatesTokenCount = 258,
                TotalTokenCount = 273
            }
        };

        var mapped = GeminiImageService.MapResponse(raw, "gemini-nano-banana-2.1");

        Assert.Equal("gemini-nano-banana-2.1", mapped.Model);
        Assert.Equal("Here is your image.", mapped.Text);
        Assert.Single(mapped.Images);
        Assert.Equal("image/png", mapped.Images[0].MimeType);
        Assert.Equal(Convert.ToBase64String([10, 20, 30]), mapped.Images[0].Base64Data);
        Assert.NotNull(mapped.Usage);
        Assert.Equal(15, mapped.Usage.InputTokens);
        Assert.Equal(258, mapped.Usage.OutputTokens);
        Assert.Equal(273, mapped.Usage.TotalTokens);
    }

    [Fact]
    public async Task Interact_Returns503ProblemDetails_WhenApiKeyMissing()
    {
        await using var factory = new UnconfiguredApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/interact", new InteractionRequest("Hello"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(503, problem.Status);
    }

    [Fact]
    public async Task Interact_CallsInteractionsEndpoint_AndParsesStepsAndUsage()
    {
        const string upstreamJson = """
            {
              "object": "interaction",
              "id": "int_123",
              "status": "completed",
              "steps": [
                {
                  "type": "model_output",
                  "content": [
                    { "type": "text", "text": "Interactions API response!" }
                  ]
                }
              ],
              "usage": {
                "total_input_tokens": 12,
                "total_output_tokens": 8,
                "total_tokens": 20
              }
            }
            """;

        var handler = new StubHttpMessageHandler(upstreamJson);
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://generativelanguage.googleapis.com/")
        };

        var options = Microsoft.Extensions.Options.Options.Create(new Options.GeminiOptions
        {
            ApiKey = "test-key",
            DefaultModel = "gemini-3.5-flash-lite"
        });

        var service = new GeminiInteractionsService(
            httpClient,
            options,
            NullLogger<GeminiInteractionsService>.Instance);

        await using var factory = new FakeAiApiFactory(new FakeChatClient(), service);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/ai/interact", new InteractionRequest(
            Input: "Hello Interactions",
            PreviousInteractionId: "int_prev"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<InteractionResponse>();
        Assert.NotNull(body);
        Assert.Equal("int_123", body.InteractionId);
        Assert.Equal("completed", body.Status);
        Assert.Equal("Interactions API response!", body.Text);
        Assert.Equal("gemini-3.5-flash-lite", body.Model);
        Assert.NotNull(body.Usage);
        Assert.Equal(12, body.Usage.InputTokens);
        Assert.Equal(8, body.Usage.OutputTokens);
        Assert.Equal(20, body.Usage.TotalTokens);
        Assert.Contains("int_prev", handler.LastRequestBody);
        Assert.Contains("gemini-3.5-flash-lite", handler.LastRequestBody);
    }

    private sealed class UnconfiguredApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Gemini:ApiKey"] = string.Empty
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.RemoveAll<Client>();
            });
        }
    }

    private sealed class FakeAiApiFactory(
        IChatClient chatClient,
        IGeminiInteractionsService? interactionsService = null,
        IGeminiImageService? imageService = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.AddSingleton(chatClient);

                if (interactionsService is not null)
                {
                    services.RemoveAll<IGeminiInteractionsService>();
                    services.AddSingleton(interactionsService);
                }

                if (imageService is not null)
                {
                    services.RemoveAll<IGeminiImageService>();
                    services.AddSingleton(imageService);
                }
            });
        }
    }

    private sealed class FakeImageService : IGeminiImageService
    {
        public Task<GenerateImageResponse> GenerateImageAsync(
            GenerateImageRequest request,
            CancellationToken cancellationToken = default)
        {
            var result = new GenerateImageResponse(
                Model: request.Model ?? "gemini-nano-banana-2.1",
                Text: "Generated successfully.",
                Images: [new GeneratedImageDto("image/png", Convert.ToBase64String([1, 2, 3, 4]))],
                Usage: new TokenUsageDto(10, 258, 268));

            return Task.FromResult(result);
        }
    }

    private sealed class StubHttpMessageHandler(string responseBody) : HttpMessageHandler
    {
        public string LastRequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class FakeChatClient : IChatClient
    {
        public string NextResponseText { get; set; } = "ok";
        public string NextModelId { get; set; } = "gemini-3.5-flash-lite";
        public IReadOnlyList<string> StreamChunks { get; set; } = ["ok"];
        public List<ChatMessage> LastMessages { get; private set; } = [];
        public ChatOptions? LastOptions { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            LastOptions = options;

            var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, NextResponseText))
            {
                ModelId = options?.ModelId ?? NextModelId,
                Usage = new UsageDetails
                {
                    InputTokenCount = 10,
                    OutputTokenCount = 20,
                    TotalTokenCount = 30
                }
            };

            return Task.FromResult(chatResponse);
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            LastOptions = options;

            foreach (var chunk in StreamChunks)
            {
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, chunk);
            }
        }

        public object? GetService(System.Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
