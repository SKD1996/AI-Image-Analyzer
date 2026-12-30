# AIIntegration.Api (.NET 10 + Google Gemini)

ASP.NET Core Web API (.NET 10) starter project integrated with **Google Gemini** via the official `Google.GenAI` SDK and `Microsoft.Extensions.AI` (`IChatClient`).

## Features

- **Default text model**: `gemini-3.5-flash-lite` (configurable under `Gemini:DefaultModel`)
- **Default image model**: `gemini-nano-banana-2.1` (configurable under `Gemini:DefaultImageModel`)
- **Single-turn generation**: `POST /api/ai/generate`
- **Multi-turn chat**: `POST /api/ai/chat`
- **Streaming chat (SSE)**: `POST /api/ai/chat/stream`
- **Structured JSON output**: `POST /api/ai/analyze` (returns typed summary, sentiment, key topics, and language)
- **Interactions API (stateful)**: `POST /api/ai/interact` (calls `/v1beta/interactions` with `previousInteractionId` chaining)
- **Camera / Vision Object Scanning**: `POST /api/ai/vision/scan` (`multipart/form-data` image upload) & `POST /api/ai/vision/scan-base64` (base64 / `data:` URL camera frame) using `gemini-3.5-flash-lite`
- **Image generation**: `POST /api/ai/image` (base64 JSON) & `POST /api/ai/image/file` (raw image file) using Gemini Nano Banana (`gemini-nano-banana-2.1`, requires a billed Google Cloud project)
- **Health check**: `GET /api/health`
- **OpenAPI + Scalar UI** in Development: `/scalar/v1` and `/openapi/v1.json`

## Setup

### 1. Configure your Gemini API Key

Get an API key from [Google AI Studio](https://aistudio.google.com/), then configure it using **one** of these methods:

**Option A: User Secrets (Recommended for local dev)**
```powershell
dotnet user-secrets init
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY"
```

**Option B: Environment Variable**
```powershell
$env:GEMINI_API_KEY = "YOUR_GEMINI_API_KEY"
```

### 2. Run the API

```powershell
dotnet run
```

Open Scalar API Explorer in your browser at:
- `http://localhost:5241/scalar/v1`

Or run requests directly from [`AIIntegration.Api.http`](./AIIntegration.Api.http).
