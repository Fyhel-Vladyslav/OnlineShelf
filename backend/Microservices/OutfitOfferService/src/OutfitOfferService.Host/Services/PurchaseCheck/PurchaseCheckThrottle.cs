using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

/// <summary>
/// Фіксоване вікно в одну хвилину на користувача. Вбудований Throttle FastEndpoints рахує за заголовком запиту, а не за
/// userId з токена, тож клієнт міг би його обійти; тут ключ береться з токена. Запит це два проходи Parse і дві генерації.
/// </summary>
public sealed class PurchaseCheckThrottle(TimeProvider time, IOptions<PurchaseCheckOptions> options)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Start, int Count)> _hits = new();

    /// <summary>true, якщо запит дозволено; false, якщо ліміт у поточному вікні вичерпано.</summary>
    public bool TryAcquire(Guid userId)
    {
        var now = time.GetUtcNow();
        var limit = options.Value.ThrottlePerMinute;
        var allowed = false;

        _hits.AddOrUpdate(
            userId,
            _ =>
            {
                allowed = true;
                return (now, 1);
            },
            (_, current) =>
            {
                if (now - current.Start >= Window)
                {
                    allowed = true;
                    return (now, 1);
                }

                allowed = current.Count < limit;
                return allowed ? (current.Start, current.Count + 1) : current;
            });

        if (_hits.Count > 10_000)
        {
            // Старі вікна нікому не потрібні; без прибирання словник ріс би разом із кількістю користувачів
            foreach (var (key, value) in _hits)
            {
                if (now - value.Start >= Window)
                {
                    _hits.TryRemove(key, out _);
                }
            }
        }

        return allowed;
    }
}
