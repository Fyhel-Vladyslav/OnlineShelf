using System.Security.Cryptography;
using System.Text;

namespace OutfitOfferService.src.OutfitOfferService.Common.Models;

/// <summary>
/// Стабільний ключ образу: не залежить від порядку речей. PersonalizationService перераховує його з itemId
/// знімка «Спробую» й порівнює з клієнтським, тож алгоритм є контрактом між сервісами і не змінюється без версії.
/// </summary>
/// <remarks>
/// Контракт: кожен itemId у форматі Guid "D" (малі літери), сортування Ordinal за рядком (так ключ можна відтворити
/// в будь-якій реалізації, не покладаючись на Guid.CompareTo), склейка через '|', SHA-256 від UTF-8, перші 16 байт у hex
/// (малі літери). Еталонний вектор зафіксований у OutfitKeyTests.
/// </remarks>
public static class OutfitKey
{
    public static string Compute(IEnumerable<Guid> itemIds)
    {
        var canonical = string.Join('|', itemIds.Select(id => id.ToString("D")).Order(StringComparer.Ordinal));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }
}
