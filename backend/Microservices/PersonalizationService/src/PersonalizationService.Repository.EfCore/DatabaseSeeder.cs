using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Repository.EfCore;

/// <summary>
/// Сідер довідника тегів. Довідник потрібен у будь-якому середовищі (answer приймає лише активні коди), тому
/// на відміну від демо-даних UserService працює завжди. Ідемпотентний: додає лише відсутні коди і не чіпає наявні
/// рядки, тож ручні зміни `is_active` і `sort_order` у БД переживають перезапуск.
/// </summary>
public static class DatabaseSeeder
{
    public static readonly IReadOnlyList<FeedbackTag> DefaultTags =
    [
        Tag("colors_clash", "Scorer", 1),          // кольори не поєднуються
        Tag("style_mismatch", "Scorer", 2),        // речі різних стилів
        Tag("proportions_off", "Scorer", 3),       // невдалі пропорції
        Tag("wrong_weather", "Filter", 4),         // не для такої погоди
        Tag("wrong_occasion", "Filter", 5),        // не для цього приводу
        Tag("item_misrecognized", "DataQuality", 6), // річ розпізнана неправильно
        Tag("too_boring", "Diversity", 7),         // нудно
        Tag("repeated_items", "Diversity", 8),     // одні й ті самі речі
        Tag("not_my_style", "Personal", 9),        // не мій стиль
        Tag("uncomfortable", "Personal", 10),      // незручно
        Tag("other", "Other", 11),                 // інше (без вільного тексту)
    ];

    public static async Task SeedAsync(DataContext db, CancellationToken ct = default)
    {
        var existing = (await db.FeedbackTags.Select(t => t.Code).ToListAsync(ct)).ToHashSet();

        var missing = DefaultTags
            .Where(t => !existing.Contains(t.Code))
            .Select(t => new FeedbackTag { Code = t.Code, Category = t.Category, SortOrder = t.SortOrder, IsActive = true })
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        db.FeedbackTags.AddRange(missing);
        await db.SaveChangesAsync(ct);
    }

    private static FeedbackTag Tag(string code, string category, int order) =>
        new() { Code = code, Category = category, SortOrder = order, IsActive = true };
}
