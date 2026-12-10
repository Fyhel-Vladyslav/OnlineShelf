using System.Security.Cryptography;
using System.Text;

namespace PersonalizationService.src.PersonalizationService.Common.Models;

/// <summary>
/// Ключ образу. Це копія алгоритму з OutfitOfferService (спільної бібліотеки між сервісами немає), і вони мусять
/// збігатися байт у байт: знімок «Спробую» приймається, лише якщо перерахований тут ключ дорівнює клієнтському.
/// Контракт: itemId у форматі Guid "D" (малі літери), сортування Ordinal за рядком, склейка через '|',
/// SHA-256 від UTF-8, перші 16 байт у hex (малі літери). Той самий еталонний вектор лежить у тестах обох сервісів.
/// </summary>
public static class OutfitKey
{
    public static string Compute(IEnumerable<Guid> itemIds)
    {
        var canonical = string.Join('|', itemIds.Select(id => id.ToString("D")).Order(StringComparer.Ordinal));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }
}
