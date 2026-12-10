using Microsoft.EntityFrameworkCore;
using ShelfsService.src.ShelfsService.Repository.EfCore.Entities;

namespace ShelfsService.src.ShelfsService.Repository.EfCore;

public static class DatabaseSeeder
{
    private static readonly Guid DemoUserId = Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580");
    private static readonly Guid MainShelfId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SecondaryShelfId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    // Ключі атрибутів (AttributeName.AttributeKey): за ними ParseImageService і фронт знаходять довідник.
    private const int ColorMainKey = 1;
    private const int ColorSecondKey = 2;
    private const int TypeKey = 3;
    private const int SeasonKey = 4;
    private const int PatternKey = 5;
    private const int MaterialKey = 6;
    private const int FavouriteKey = 7;

    private static readonly (int Key, string Name)[] AttributeNames =
    [
        (ColorMainKey, "Color 1"),
        (ColorSecondKey, "Color 2"),
        (TypeKey, "Type"),
        (SeasonKey, "Season"),
        (PatternKey, "Pattern"),
        (MaterialKey, "Material"),
        (FavouriteKey, "Favourite"),
    ];

    // Значення довідників. Key — це те, що лежить в Item.Attribute* (1-based, 0 = «не задано»).
    private static readonly Dictionary<int, string[]> AttributeValues = new()
    {
        // Значення збігаються з класами детектора в ParseImageService/classes.json (без "bag, wallet": такого типу в довіднику немає)
        [TypeKey] =
        [
            "shirt", "top, t-shirt, sweatshirt", "sweater", "cardigan", "jacket", "vest", "pants", "shorts", "skirt",
            "coat", "dress", "jumpsuit", "cape", "glasses", "hat", "headband, head covering, hair accessory", "tie",
            "glove", "watch", "belt", "tights, stockings", "sock", "shoe", "hood", "scarf", "bow", "flower", "ruffle",
        ],
        [SeasonKey] =
        [
            "Early winter", "Midle winter", "Late winter",
            "Early spring", "Midle spring", "Late spring",
            "Early summer", "Midle summer", "Late summer",
            "Early autumn", "Midle autumn", "Late autumn",
        ],
        [PatternKey] =
        [
            "Solid (No Pattern)", "Stripes", "Floral", "Camouflage", "Dots", "Logo Print", "Glitter", "Distressed",
        ],
        [MaterialKey] =
        [
            "Cotton", "Polyester", "Wool", "Silk", "Linen", "Denim", "Leather", "Nylon", "Corduroy",
        ],
    };

    /// <summary>
    /// Початкове наповнення БД. Довідники атрибутів потрібні в будь-якому середовищі (без них ParseImageService
    /// не стартує, а фронт не має випадаючих списків), тому сідяться завжди. Демо-дані — лише коли їх явно просять.
    /// Метод ідемпотентний: можна викликати при кожному старті.
    /// </summary>
    public static async Task SeedAsync(ShelfsDataContext db, bool includeDemoData, CancellationToken ct = default)
    {
        await SeedReferenceDataAsync(db, ct);

        if (includeDemoData)
        {
            await SeedDemoDataAsync(db, ct);
        }
    }

    // -------------------------
    // Довідники (Attributes + AttributesValues)
    // -------------------------
    private static async Task SeedReferenceDataAsync(ShelfsDataContext db, CancellationToken ct)
    {
        // 1. Типи атрибутів. Id генерує БД, тому зберігаємо окремо й далі працюємо з реальними Id.
        var existingNames = await db.Attributes.Select(a => a.AttributeKey).ToListAsync(ct);
        db.Attributes.AddRange(AttributeNames
            .Where(a => !existingNames.Contains(a.Key))
            .Select(a => new AttributeName { AttributeKey = a.Key, Name = a.Name }));
        await db.SaveChangesAsync(ct);

        var idByKey = await db.Attributes.ToDictionaryAsync(a => a.AttributeKey, a => a.Id, ct);

        // 2. Значення. Додаємо лише ті, яких ще немає: так довідник, заповнений міграцією
        // (AddCorduroyMaterial) або вручну, не дублюється і не блокує решту значень.
        var existingValues = (await db.AttributesValues
                .Select(v => new { v.AttributeId, v.AttributeKey })
                .ToListAsync(ct))
            .Select(v => (v.AttributeId, v.AttributeKey))
            .ToHashSet();

        foreach (var (attributeKey, values) in AttributeValues)
        {
            var attributeId = idByKey[attributeKey];
            for (var i = 0; i < values.Length; i++)
            {
                var valueKey = i + 1;
                if (existingValues.Contains((attributeId, valueKey)))
                    continue;

                db.AttributesValues.Add(new AttributesValue
                {
                    AttributeId = attributeId,
                    AttributeKey = valueKey,
                    AttributeValue = values[i],
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }

    // -------------------------
    // Демо-дані (лише Development)
    // -------------------------
    private static async Task SeedDemoDataAsync(ShelfsDataContext db, CancellationToken ct)
    {
        if (!await db.Shelfs.AnyAsync(ct))
        {
            db.Shelfs.AddRange(
                new Shelf { Id = MainShelfId, UserId = DemoUserId, Name = "Main Shelf" },
                new Shelf { Id = SecondaryShelfId, UserId = DemoUserId, Name = "Secondary Shelf" });
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Items.AnyAsync(ct) && await db.Shelfs.AnyAsync(s => s.Id == MainShelfId, ct))
        {
            db.Items.AddRange(
                new Item
                {
                    Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    Name = "Notebook",
                    UserId = DemoUserId,
                    ShelfId = MainShelfId,
                    AttributeColorMain = "#656",
                    AttributeColorSecond = "#656",
                    AttributeType = 3,
                    AttributeSeason = 4,
                    AttributePattern = 5,
                    AttributeMatterial = 6,
                    isFavorite = true,
                },
                new Item
                {
                    Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                    Name = "Pen",
                    UserId = DemoUserId,
                    ShelfId = MainShelfId,
                    AttributeColorMain = "#656",
                    AttributeColorSecond = "#656",
                    AttributeType = 2,
                    AttributeSeason = 1,
                    AttributePattern = 3,
                    AttributeMatterial = 7,
                    isFavorite = false,
                });
            await db.SaveChangesAsync(ct);
        }
    }
}
