using FastEndpoints;
using OutfitOfferService.Extentions;
using Grpc.Core;
using Microsoft.Extensions.Options;
using OutfitOfferService.OutfitOfferService.Common.Enums;
using OutfitOfferService.src.OutfitOfferService.Common;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;

namespace OutfitOfferService.OutfitOfferService.Host.Features.GenerateOutfit;

public sealed record GenerateOutfitRequest
{
    /// <summary>Необов'язковий: userId береться з токена, а якщо тут він є, то мусить збігатися з токеном (адмін може інший).</summary>
    public Guid UserId { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public List<Guid> IncludeItemIds { get; init; } = [];
    public List<Guid> ExcludeItemIds { get; init; } = [];
    public bool OnlyFavorite { get; init; }
    public int? TopN { get; init; }
}

/// <remarks>ColorMain/ColorSecond/Pattern потрібні фронтенду для знімка «Спробую» (PersonalizationService).</remarks>
public sealed record OutfitItemResponse(
    Guid ItemId,
    string Name,
    string Slot,
    string? BigImage,
    bool IsVirtual,
    string ColorMain,
    string ColorSecond,
    int Pattern);

/// <remarks>
/// OutfitKey: хеш відсортованих itemId (див. <see cref="OutfitKey"/>); PersonalMultiplier уже врахований у FinalScore
/// (1.0 без профілю). ModelScore це сирий скор моделі до множника й бонусу еталонів (для моніторингу).
/// </remarks>
public sealed record OutfitResponse(
    List<OutfitItemResponse> Items,
    double FinalScore,
    double GraphLevelScore,
    double PenaltyMultiplier,
    IReadOnlyDictionary<string, double> AppliedPenalties,
    IReadOnlyList<PairwiseScore> PairwiseScores,
    string OutfitKey,
    double PersonalMultiplier,
    double ModelScore);

public sealed record WeatherResponse(Weather Condition, double TemperatureCelsius);

/// <remarks>GenerationId нікуди не зберігається: це лише мітка показаного набору для «Спробую».</remarks>
public sealed record GenerateOutfitResponse(
    List<OutfitResponse> Outfits,
    WeatherResponse? Weather,
    int SeasonPhase,
    IReadOnlyList<string> Warnings,
    long ElapsedMs,
    Guid GenerationId,
    string ScorerVersion);

public sealed class GenerateOutfitEndpoint(
    IOutfitOfferOrchestrator orchestrator,
    IOptions<OutfitGenerationOptions> options) : Endpoint<GenerateOutfitRequest, GenerateOutfitResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.GenerateOutfits); // потрібен токен
    }

    public override async Task HandleAsync(GenerateOutfitRequest req, CancellationToken ct)
    {
        if (!User.TryResolveUserId(req.UserId, out var userId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }
        if (req.Latitude.HasValue != req.Longitude.HasValue)
        {
            AddError("Latitude and Longitude must be provided together.");
        }
        ThrowIfAnyErrors();

        var startedAt = TimeProvider.System.GetTimestamp();
        OfferResult result;
        try
        {
            result = await orchestrator.GenerateAsync(new GenerateOfferCommand
            {
                UserId = userId,
                Latitude = req.Latitude,
                Longitude = req.Longitude,
                IncludeItemIds = req.IncludeItemIds,
                ExcludeItemIds = req.ExcludeItemIds,
                OnlyFavorite = req.OnlyFavorite,
                TopN = req.TopN,
            }, ct);
        }
        catch (RpcException ex)
        {
            Logger.LogError(ex, "Downstream gRPC call failed while generating outfits");
            await Send.ResultAsync(TypedResults.Problem(
                detail: $"Downstream service is unavailable: {ex.Status.Detail}",
                statusCode: StatusCodes.Status503ServiceUnavailable));
            return;
        }

        if (!result.IsSuccess)
        {
            foreach (var error in result.Errors)
            {
                AddError(error);
            }
            await Send.ErrorsAsync(cancellation: ct);
            return;
        }

        var elapsedMs = (long)TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds;
        await Send.OkAsync(new GenerateOutfitResponse(
            result.Outfits.Select(ToResponse).ToList(),
            result.Weather is { } w ? new WeatherResponse(w.Condition, w.TemperatureCelsius) : null,
            result.SeasonPhase,
            result.Warnings,
            elapsedMs,
            Guid.NewGuid(),
            options.Value.ScorerModelVersion), ct);
    }

    public static OutfitResponse ToResponse(ScoredOutfit outfit) => new(
        outfit.Items
            .Select(i => new OutfitItemResponse(
                i.Item.Id, i.Item.Name, i.Slot.ToString(), i.Item.BigImage, i.Item.IsVirtual,
                i.Item.ColorMain, i.Item.ColorSecond, i.Item.AttributePattern))
            .ToList(),
        outfit.Score.FinalScore,
        outfit.Score.GraphLevelScore,
        outfit.Score.PenaltyMultiplier,
        outfit.Score.AppliedPenalties,
        outfit.Score.PairwiseScores,
        OutfitKey.Compute(outfit.Items.Select(i => i.Item.Id)),
        outfit.Score.PersonalMultiplier,
        outfit.Score.RawModelScore);
}
