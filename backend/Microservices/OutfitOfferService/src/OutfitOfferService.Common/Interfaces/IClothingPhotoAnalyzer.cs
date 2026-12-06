namespace OutfitOfferService.src.OutfitOfferService.Common.Interfaces;

/// <summary>Атрибути й ембединг однієї речі на фото (без gRPC-типів).</summary>
public sealed record ClothingPhotoAnalysis(
    bool Success,
    string? Error,
    int AttributeType,
    int AttributeSeason,
    int AttributePattern,
    int AttributeMaterial,
    string ColorMain,
    string ColorSecond,
    float Confidence,
    float[] Embedding,
    string EmbeddingModel);

/// <summary>Розбір фото однієї речі: ParseImageService.AnalyzeClothing ∥ EmbedClothing.</summary>
public interface IClothingPhotoAnalyzer
{
    /// <summary>
    /// RpcException(Unavailable, DeadlineExceeded) означає тимчасову несправність і прокидається далі.
    /// Відмову Parse (success = false) повертаємо як результат із Success = false.
    /// </summary>
    Task<ClothingPhotoAnalysis> AnalyzeAsync(byte[] imageBytes, CancellationToken ct);
}
