using FastEndpoints;
using OutfitOfferService.src.OutfitOfferService.Common;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.src.OutfitOfferService.Host.Features.Suggestions;

public sealed class GetSuggestionsRequest
{
    /// <summary>Тимчасово з query: коли додамо JWT, userId братиметься з токена.</summary>
    public Guid UserId { get; set; }
    public int? TopN { get; set; }
}

public sealed record SuggestionMatchedItem(Guid ItemId, string Name, string? BigImage, string Slot, double Similarity);

public sealed record SuggestionMissingItem(
    string Slot, int AttributeType, string ColorMain, string ColorSecond, PhotoBox Box);

public sealed record SuggestionResponseItem(
    Guid OutfitId,
    Guid PhotoId,
    string BigImage,
    int? ImageWidth,
    int? ImageHeight,
    double ModelScore,
    IReadOnlyList<SuggestionMatchedItem> Matched,
    IReadOnlyList<SuggestionMissingItem> Missing);

public sealed record GetSuggestionsResponse(IReadOnlyList<SuggestionResponseItem> Suggestions, IReadOnlyList<string> Warnings);

/// <summary>Поради «чого бракує» для гардероба користувача за схваленими еталонами.</summary>
public sealed class GetSuggestionsEndpoint(GapSuggestionService service, Microsoft.Extensions.Options.IOptions<GapAnalysisOptions> options)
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
            result.Suggestions.Select(s => new SuggestionResponseItem(
                s.Reference.OutfitId,
                s.Reference.PhotoId,
                s.Reference.BigImage,
                s.Reference.ImageWidth,
                s.Reference.ImageHeight,
                s.ModelScore,
                s.Matched.Select(m => new SuggestionMatchedItem(
                    m.Item.Id, m.Item.Name, m.Item.BigImage, m.Reference.Slot.ToString(), m.Similarity)).ToList(),
                s.Missing.Select(m => new SuggestionMissingItem(
                    m.Slot.ToString(), m.AttributeType, m.ColorMain, m.ColorSecond, m.Box)).ToList())).ToList(),
            result.Warnings);

        await Send.OkAsync(response, ct);
    }
}
