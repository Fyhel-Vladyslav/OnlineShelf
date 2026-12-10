using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;
using PersonalizationService.Protos;
using PersonalizationClient = PersonalizationService.Protos.PersonalizationService.PersonalizationServiceClient;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Grpc;

/// <summary>Профіль користувача з PersonalizationService (gRPC GetProfile) із дедлайном ProfileTimeoutMs.</summary>
public sealed class GrpcPersonalizationProfileProvider(
    PersonalizationClient client,
    IOptions<PersonalizationOptions> options) : IPersonalizationProfileProvider
{
    public async Task<PersonalProfile> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var response = await client.GetProfileAsync(
            new GetProfileRequest { UserId = userId.ToString("D") },
            deadline: DateTime.UtcNow.Add(options.Value.ProfileTimeout),
            cancellationToken: cancellationToken);

        return new PersonalProfile(response.Multipliers.ToDictionary(kv => kv.Key, kv => kv.Value), response.TryEventsCount);
    }
}
