using PersonalizationService.src.PersonalizationService.Common.Models;

namespace PersonalizationService.Tests;

/// <summary>Ключ мусить збігатися з OutfitOfferService.OutfitKey: той самий еталонний вектор лежить у тестах обох сервісів.</summary>
public class OutfitKeyTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid C = Guid.Parse("ffffffff-0000-0000-0000-000000000003");

    [Fact]
    public void Key_matches_the_reference_vector_shared_with_OutfitOfferService()
    {
        Assert.Equal("84f37d048012c21aab26eccffc59c9e7", OutfitKey.Compute([A, B]));
    }

    [Fact]
    public void Key_does_not_depend_on_item_order()
    {
        Assert.Equal(OutfitKey.Compute([A, B, C]), OutfitKey.Compute([C, A, B]));
    }
}
