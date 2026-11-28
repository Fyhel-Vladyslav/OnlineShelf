using FastEndpoints;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.src.OutfitOfferService.Host.Features.Suggestions;

public sealed class GetSuggestionsRequest
{
    /// <summary>Тимчасово з query: коли додамо JWT, userId братиметься з токена.</summary>
    public Guid UserId { get; set; }
    public int? TopN { get; set; }
}

/// <remarks>ColorMain/ColorSecond/Pattern потрібні для знімка «Спробую» (PersonalizationService).</remarks>
public sealed record SuggestionMatchedItem(
    Guid ItemId, string Name, string? BigImage, string Slot, double Similarity,
    string ColorMain, string ColorSecond, int Pattern);

/// <remarks>ItemId це Id речі еталону: віртуальна річ у «Спробую» отримує його як itemId (ключа item: для неї немає).</remarks>
public sealed record SuggestionMissingItem(
    Guid ItemId, string Slot, int AttributeType, string ColorMain, string ColorSecond, int Pattern, PhotoBox Box);

/// <remarks>OutfitKey: хеш відсортованих itemId речей гардероба і віртуальних речей (див. <see cref="OutfitKey"/>).</remarks>
public sealed record SuggestionResponseItem(
    Guid OutfitId,
    Guid PhotoId,
    string BigImage,
    int? ImageWidth,
    int? ImageHeight,
    double ModelScore,
    IReadOnlyList<SuggestionMatchedItem> Matched,
    IReadOnlyList<SuggestionMissingItem> Missing,
    string OutfitKey);

/// <remarks>GenerationId нікуди не зберігається: мітка показаного набору порад для «Спробую».</remarks>
public sealed record GetSuggestionsResponse(
    IReadOnlyList<SuggestionResponseItem> Suggestions,
    IReadOnlyList<string> Warnings,
    Guid GenerationId,
    string ScorerVersion);

/// <summary>Поради «чого бракує» для гардероба користувача за схваленими еталонами.</summary>
public sealed class GetSuggestionsEndpoint(
    GapSuggestionService service,
    IOptions<GapAnalysisOptions> options,
    IOptions<OutfitGenerationOptions> generationOptions)
    : Endpoint<GetSuggestionsRequest, GetSuggestionsResponse>
{
    public override void Configure()
    {
        Get(ApiRoutes.Suggestions);
        AllowAnonymous(); // авторизацію додамо разом для всіх сервісів
    }

    public override async Task HandleAsync(GetSuggestionsRequest req, CancellationToken ct)
    {
        if (req.UserId == Guid.Empty)
        {
            AddError(r => r.UserId, "UserId is required.");
        }
        ThrowIfAnyErrors();

        var result = await service.SuggestAsync(req.UserId, req.TopN ?? options.Value.DefaultTopN, ct);

        var response = new GetSuggestionsResponse(
            result.Suggestions.Select(ToResponse).ToList(),
            result.Warnings,
            Guid.NewGuid(),
            generationOptions.Value.ScorerModelVersion);

        await Send.OkAsync(response, ct);
    }

    public static SuggestionResponseItem ToResponse(GapSuggestion s) => new(
        s.Reference.OutfitId,
        s.Reference.PhotoId,
        s.Reference.BigImage,
        s.Reference.ImageWidth,
        s.Reference.ImageHeight,
        s.ModelScore,
        s.Matched.Select(m => new SuggestionMatchedItem(
            m.Item.Id, m.Item.Name, m.Item.BigImage, m.Reference.Slot.ToString(), m.Similarity,
            m.Item.ColorMain, m.Item.ColorSecond, m.Item.AttributePattern)).ToList(),
        s.Missing.Select(m => new SuggestionMissingItem(
            m.Id, m.Slot.ToString(), m.AttributeType, m.ColorMain, m.ColorSecond, m.AttributePattern, m.Box)).ToList(),
        OutfitKey.Compute(s.Matched.Select(m => m.Item.Id).Concat(s.Missing.Select(m => m.Id))));
}
