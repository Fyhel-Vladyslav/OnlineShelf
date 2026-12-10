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
    string EmbeddingModel)
{
    /// <summary>Відмова Parse: фото не розібрано, решта полів порожня.</summary>
    public static ClothingPhotoAnalysis Failure(string? error) =>
        new(false, string.IsNullOrEmpty(error) ? "Parse could not analyze the photo." : error,
            0, 0, 0, 0, string.Empty, string.Empty, 0, [], string.Empty);
}

/// <summary>Розбір фото однієї речі: ParseImageService.AnalyzeClothing ∥ EmbedClothing.</summary>
public interface IClothingPhotoAnalyzer
{
    /// <summary>
    /// Будь-яка RpcException (Unavailable, DeadlineExceeded тощо) прокидається далі: ендпоінт відповідає 503.
    /// Відмову Parse (success = false) повертаємо як результат із Success = false.
    /// </summary>
    Task<ClothingPhotoAnalysis> AnalyzeAsync(byte[] imageBytes, CancellationToken ct);
}
