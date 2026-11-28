namespace OutfitOfferService.src.OutfitOfferService.Common.Models;

/// <summary>
/// Персональні множники користувача від PersonalizationService: ключ ознаки → множник.
/// Ключі: item:{guid}, color:{назва малими літерами}, pattern:{int}, slot:{Top|Bottom|FullBody|Shoes|Outerwear|Accessory}.
/// Відсутній ключ означає 1.0.
/// </summary>
public sealed record PersonalProfile(IReadOnlyDictionary<string, double> Multipliers, int TryEventsCount)
{
    public static PersonalProfile Neutral { get; } = new(new Dictionary<string, double>(), 0);

    /// <summary>Без жодного множника скор не змінюється, тож його можна не рахувати.</summary>
    public bool IsNeutral => Multipliers.Count == 0;
}
