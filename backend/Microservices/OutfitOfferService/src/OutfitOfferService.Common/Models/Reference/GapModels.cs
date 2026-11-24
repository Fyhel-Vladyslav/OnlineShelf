using OutfitOfferService.src.OutfitOfferService.Common.Models;

namespace OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;

/// <summary>Рамка речі в пікселях фото еталону.</summary>
public readonly record struct PhotoBox(int X1, int Y1, int X2, int Y2);

/// <summary>Річ еталонного образу, як її бачить Gap Analysis: слот, атрибути і ембединг для порівняння.</summary>
public sealed record CatalogItem(
    Guid Id,
    OutfitSlot Slot,
    int AttributeType,
    int AttributeSeason,
    int AttributePattern,
    int AttributeMaterial,
    string ColorMain,
    string ColorSecond,
    PhotoBox Box,
    float[] Embedding);

/// <summary>Схвалений еталонний образ із фото людини (лише Approved, як у плані).</summary>
public sealed record CatalogOutfit(
    Guid OutfitId,
    Guid PhotoId,
    string BigImage,
    int? ImageWidth,
    int? ImageHeight,
    string EmbeddingModel,
    IReadOnlyList<CatalogItem> Items);
