using Clothing;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Grpc;

/// <summary>Розбір фото однієї речі: AnalyzeClothing (атрибути) і EmbedClothing (ембединг) паралельно.</summary>
public sealed class GrpcClothingPhotoAnalyzer(
    ClothingAnalyzer.ClothingAnalyzerClient client,
    IOptions<PurchaseCheckOptions> options,
    TimeProvider time) : IClothingPhotoAnalyzer
{
    public async Task<ClothingPhotoAnalysis> AnalyzeAsync(byte[] imageBytes, CancellationToken ct)
    {
        // Перший виклик після рестарту Parse довгий (завантаження ваг), але це запит користувача, а не фонова обробка:
        // власний дедлайн, коротший за таймаут шлюзу, щоб Gateway не обривав запит раніше за gRPC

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
            return ClothingPhotoAnalysis.Failure(attributes.ErrorMessage);
        }

        var a = attributes.Attributes ?? new ClothingAttributes();
        // Без ембединга перевірка не має сенсу (скорер працює лише за атрибутами, дублікати не знайти), тож це відмова
        if (!embedding.Success || embedding.Embedding.Count == 0)
        {
            return ClothingPhotoAnalysis.Failure(embedding.ErrorMessage);
        }

        return new ClothingPhotoAnalysis(
            true, null,
            a.AttributeType, a.AttributeSeason, a.AttributePattern, a.AttributeMaterial,
            a.AttributeColorMain, a.AttributeColorSecond, a.Confidence,
            embedding.Embedding.ToArray(), embedding.EmbeddingModel);
    }
}
