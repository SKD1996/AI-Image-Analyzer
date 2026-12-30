using AIIntegration.Api.Models;

namespace AIIntegration.Api.Services;

/// <summary>
/// Scans uploaded or camera-captured images to identify visible objects and text using Gemini Vision.
/// </summary>
public interface IGeminiVisionService
{
    Task<ObjectScanResponse> ScanObjectsAsync(
        ReadOnlyMemory<byte> imageBytes,
        string mimeType,
        string? prompt = null,
        string? model = null,
        CancellationToken cancellationToken = default);

    Task<ObjectScanResponse> ScanBase64ObjectsAsync(
        ScanBase64ImageRequest request,
        CancellationToken cancellationToken = default);
}
