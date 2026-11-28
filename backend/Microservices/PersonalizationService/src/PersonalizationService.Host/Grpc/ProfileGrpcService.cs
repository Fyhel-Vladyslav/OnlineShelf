using Grpc.Core;
using PersonalizationService.Protos;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;

namespace PersonalizationService.src.PersonalizationService.Host.Grpc;

/// <summary>gRPC GetProfile для OutfitOfferService (окремий h2c-порт, як Wardrobe у ShelfsService).</summary>
public sealed class ProfileGrpcService(ProfileService profiles)
    : Protos.PersonalizationService.PersonalizationServiceBase
{
    public override async Task<GetProfileResponse> GetProfile(GetProfileRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "user_id must be a non-empty GUID."));
        }

        var snapshot = await profiles.GetProfileAsync(userId, context.CancellationToken);

        var response = new GetProfileResponse { TryEventsCount = snapshot.TryEventsCount };
        foreach (var (key, multiplier) in snapshot.Multipliers)
        {
            response.Multipliers[key] = multiplier;
        }

        return response;
    }
}
