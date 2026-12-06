using Clothing;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Reference;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Grpc;

/// <summary>Розбір фото однієї речі: AnalyzeClothing (атрибути) і EmbedClothing (ембединг) паралельно.</summary>
public sealed class GrpcClothingPhotoAnalyzer(
    ClothingAnalyzer.ClothingAnalyzerClient client,
    IOptions<ReferenceProcessingOptions> options,
    TimeProvider time) : IClothingPhotoAnalyzer
{
    public async Task<ClothingPhotoAnalysis> AnalyzeAsync(byte[] imageBytes, CancellationToken ct)
    {
        // Перший виклик після рестарту Parse довгий (завантаження ваг), тому дедлайн щедрий, як в AnalyzeOutfit
        var deadline = time.GetUtcNow().UtcDateTime.AddSeconds(options.Value.AnalyzeDeadlineSeconds);
        var data = ByteString.CopyFrom(imageBytes);

        var attributesTask = client.AnalyzeClothingAsync(
            new AnalyzeClothingRequest { ImageData = data }, deadline: deadline, cancellationToken: ct).ResponseAsync;
        var embeddingTask = client.EmbedClothingAsync(
            new EmbedClothingRequest { ImageData = data }, deadline: deadline, cancellationToken: ct).ResponseAsync;
        await Task.WhenAll(attributesTask, embeddingTask);

        var attributes = attributesTask.Result;
        var embedding = embeddingTask.Result;

        if (!attributes.Success)
        {
            return Failed(attributes.ErrorMessage);
        }

        var a = attributes.Attributes ?? new ClothingAttributes();
        // Без ембединга перевірка не має сенсу (скорер працює лише за атрибутами, дублікати не знайти), тож це відмова
        if (!embedding.Success || embedding.Embedding.Count == 0)
        {
            return Failed(embedding.ErrorMessage);
        }

        return new ClothingPhotoAnalysis(
            true, null,
            a.AttributeType, a.AttributeSeason, a.AttributePattern, a.AttributeMaterial,
            a.AttributeColorMain, a.AttributeColorSecond, a.Confidence,
            embedding.Embedding.ToArray(), embedding.EmbeddingModel);

        static ClothingPhotoAnalysis Failed(string? error) =>
            new(false, string.IsNullOrEmpty(error) ? "Parse could not analyze the photo." : error,
                0, 0, 0, 0, string.Empty, string.Empty, 0, [], string.Empty);
    }
}
