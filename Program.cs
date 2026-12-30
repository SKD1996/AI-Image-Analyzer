using AIIntegration.Api.Infrastructure;
using AIIntegration.Api.Options;
using AIIntegration.Api.Services;
using Google.GenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GeminiOptions>(
    builder.Configuration.GetSection(GeminiOptions.SectionName));

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<GeminiOptions>>().Value;
    var apiKey = !string.IsNullOrWhiteSpace(options.ApiKey)
        ? options.ApiKey
        : Environment.GetEnvironmentVariable("GEMINI_API_KEY");

    return string.IsNullOrWhiteSpace(apiKey)
        ? null!
        : new Client(apiKey: apiKey);
});

builder.Services.AddSingleton<IChatClient>(sp =>
{
    var client = sp.GetService<Client>();
    if (client is null)
    {
        return null!;
    }

    var options = sp.GetRequiredService<IOptions<GeminiOptions>>().Value;
    return client.AsIChatClient(options.DefaultModel);
});

builder.Services.AddScoped<IGeminiService>(sp =>
{
    var options = sp.GetRequiredService<IOptions<GeminiOptions>>();
    var logger = sp.GetRequiredService<ILogger<GeminiService>>();
    var chatClient = sp.GetService<IChatClient>();
    return new GeminiService(options, logger, chatClient);
});

builder.Services.AddScoped<IGeminiImageService>(sp =>
{
    var options = sp.GetRequiredService<IOptions<GeminiOptions>>();
    var logger = sp.GetRequiredService<ILogger<GeminiImageService>>();
    var client = sp.GetService<Client>();
    return new GeminiImageService(options, logger, client);
});

builder.Services.AddScoped<IGeminiVisionService>(sp =>
{
    var options = sp.GetRequiredService<IOptions<GeminiOptions>>();
    var logger = sp.GetRequiredService<ILogger<GeminiVisionService>>();
    var chatClient = sp.GetService<IChatClient>();
    return new GeminiVisionService(options, logger, chatClient);
});

builder.Services.AddHttpClient<IGeminiInteractionsService, GeminiInteractionsService>(client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("AIIntegration Gemini API");
    });
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
