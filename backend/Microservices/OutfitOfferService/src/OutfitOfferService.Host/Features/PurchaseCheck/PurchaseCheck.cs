using FastEndpoints;
using Grpc.Core;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using OutfitOfferService.Extentions;
using OutfitOfferService.OutfitOfferService.Host.Features.GenerateOutfit;
using OutfitOfferService.src.OutfitOfferService.Common;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Reference;

namespace OutfitOfferService.src.OutfitOfferService.Host.Features.PurchaseCheck;

public sealed class PurchaseCheckRequest
{
    /// <summary>Необов'язковий: userId береться з токена, а якщо тут він є, то мусить збігатися з токеном (адмін може інший).</summary>
    public Guid UserId { get; set; }

    public IFormFile? Photo { get; set; }

    /// <summary>Виправлення типу користувачем: пропускає тип із Parse.</summary>
    public int? AttributeType { get; set; }

    /// <summary>Для калібрування: прибрати з гардероба речі, що перевіряються (leave-one-out). У UI не показується; лише Admin.</summary>
    public List<Guid> ExcludeItemIds { get; set; } = [];
}

public sealed record DetectedCandidate(
    int AttributeType,
    string Slot,
    string ColorMain,
    string ColorSecond,
    int Pattern,
    int Material,
    int Season,
    float Confidence,
    string EmbeddingModel);

public sealed record SimilarItemResponse(Guid ItemId, string Name, string? BigImage, double Similarity);

public sealed record ClosedGapResponse(
    Guid OutfitId, string BigImage, int? ImageWidth, int? ImageHeight, string Slot, PhotoBox Box, double Similarity);

public sealed record CandidateOutfitResponse(
    List<OutfitItemResponse> Items, int Rank, string OutfitKey, double PersonalMultiplier);

public sealed record PurchaseStatsResponse(int EnteringTop, int TopK, int SameSlotItems, IReadOnlyList<string> PartnerSlots);

/// <remarks>ModelScore і FinalScore навмисно відсутні: абсолютні скори не порівнювані (зсув доменів), лише факти.</remarks>
public sealed record PurchaseCheckResponse(
    string Status,
    Guid CandidateItemId,
    DetectedCandidate? Detected,
    IReadOnlyList<SimilarItemResponse> Duplicates,
    IReadOnlyList<ClosedGapResponse> ClosesGaps,
    IReadOnlyList<CandidateOutfitResponse> Outfits,
    PurchaseStatsResponse Stats,
    IReadOnlyList<string> Warnings,
    long ElapsedMs,
    string ScorerVersion);

/// <summary>Перевірка потенційної покупки (FR-6): фото речі, яку збираються купити. Лише PremiumUser і Admin.</summary>
public sealed class PurchaseCheckEndpoint(
    PurchaseCheckService service,
    IOptions<PurchaseCheckOptions> options,
    IOptions<OutfitGenerationOptions> generationOptions) : Endpoint<PurchaseCheckRequest, PurchaseCheckResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.PurchaseCheck);
        Policies(JwtAuthorizationExtension.PremiumPolicy);
        AllowFileUploads();
        Options(b => b.RequireRateLimiting(PurchaseCheckRateLimit.PolicyName));
    }

    public override async Task HandleAsync(PurchaseCheckRequest req, CancellationToken ct)
    {
        if (!User.TryResolveUserId(req.UserId, out var userId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        // Калібрувальний параметр не для звичайного користувача: він міг би виключити речі й перевіряти «вигаданий» гардероб
        if (req.ExcludeItemIds.Count > 0 && !User.IsAdmin())
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        if (req.Photo is null || req.Photo.Length == 0)
        {
            AddError(r => r.Photo!, "Photo is required.");
        }
        else if (req.Photo.Length > options.Value.MaxPhotoBytes)
        {
            AddError(r => r.Photo!, $"Photo is too large (max {options.Value.MaxPhotoBytes / (1024 * 1024)} MB).");
        }
        ThrowIfAnyErrors();

        // Розмір уже перевірено проти MaxPhotoBytes, тож читаємо рівно стільки в один буфер без проміжних копій
        var bytes = new byte[req.Photo!.Length];
        await using (var stream = req.Photo.OpenReadStream())
        {
            await stream.ReadExactlyAsync(bytes, ct);
        }

        if (!UploadedImageFormat.IsSupported(bytes))
        {
            AddError(r => r.Photo!, "Unsupported format: only JPEG, PNG and WebP are accepted (HEIC must be converted).");
        }
        ThrowIfAnyErrors();

        var startedAt = TimeProvider.System.GetTimestamp();
        PurchaseCheckResult result;
        try
        {
            result = await service.CheckAsync(new PurchaseCheckCommand
            {
                UserId = userId,
                Photo = bytes,
                AttributeTypeOverride = req.AttributeType,
                ExcludeItemIds = req.ExcludeItemIds,
            }, ct);
        }
        catch (RpcException ex)
        {
            Logger.LogError(ex, "Downstream gRPC call failed during purchase check");
            await Send.ResultAsync(TypedResults.Problem(
                detail: $"Downstream service is unavailable: {ex.Status.Detail}",
                statusCode: StatusCodes.Status503ServiceUnavailable));
            return;
        }

        var elapsedMs = (long)TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds;
        await Send.OkAsync(ToResponse(result, elapsedMs, generationOptions.Value.ScorerModelVersion), ct);
    }

    public static PurchaseCheckResponse ToResponse(PurchaseCheckResult r, long elapsedMs, string scorerVersion) => new(
        r.Status.ToString(),
        r.CandidateItemId,
        r.Candidate is null
            ? null
            : new DetectedCandidate(
                r.Candidate.AttributeType, r.Slot.ToString(), r.Candidate.ColorMain, r.Candidate.ColorSecond,
                r.Candidate.AttributePattern, r.Candidate.AttributeMaterial, r.Candidate.AttributeSeason,
                r.Confidence, r.Candidate.EmbeddingModel ?? string.Empty),
        r.Duplicates.Select(d => new SimilarItemResponse(d.Item.Id, d.Item.Name, d.Item.BigImage, d.Similarity)).ToList(),
        r.ClosesGaps.Select(g => new ClosedGapResponse(
            g.Reference.OutfitId, g.Reference.BigImage, g.Reference.ImageWidth, g.Reference.ImageHeight,
            g.Missing.Slot.ToString(), g.Missing.Box, g.Similarity)).ToList(),
        r.Outfits.Select(o => new CandidateOutfitResponse(
            GenerateOutfitEndpoint.ToResponse(o.Outfit).Items,
            o.Rank,
            OutfitKey.Compute(o.Outfit.Items.Select(i => i.Item.Id)),
            o.Outfit.Score.PersonalMultiplier)).ToList(),
        new PurchaseStatsResponse(
            r.Stats.EnteringTop, r.Stats.TopK, r.Stats.SameSlotItems, r.Stats.PartnerSlots.Select(s => s.ToString()).ToList()),
        r.Warnings,
        elapsedMs,
        scorerVersion);
}
