using Microsoft.AspNetCore.Components.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShelfsService.src.ShelfsService.Repository.EfCore.Entities;
using System;
using System.Data;
using System.IO;
using System.Net.Sockets;
using System.Net;
using System.Threading.Tasks;
using System.Xml.Linq;
using static System.Reflection.Metadata.BlobBuilder;
using Attribute = ShelfsService.src.ShelfsService.Repository.EfCore.Entities.AttributeName;

namespace ShelfsService.src.ShelfsService.Repository.EfCore;
public static class DatabaseSeeder
{
    public static async Task SeedAsync(ShelfsDataContext db)
    {
        // Ensure database and schema exist
        await db.Database.MigrateAsync();

        await SeedShelves(db);
        await SeedItems(db);
        await SeedAttributesValues(db);
        await SeedAttributes(db);

        await db.SaveChangesAsync();
    }

    // -------------------------
    // Shelves
    // -------------------------
    private static async Task SeedShelves(ShelfsDataContext db)
    {
        if (await db.Shelfs.AnyAsync())
            return;

        db.Shelfs.AddRange(
            new Shelf
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                UserId = Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580"),
                Name = "Main Shelf"
            },
            new Shelf
            {
                Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                UserId = Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580"),
                Name = "Secondary Shelf"
            }
        );
    }

    // -------------------------
    // Items
    // -------------------------
    private static async Task SeedItems(ShelfsDataContext db)
    {
        if (await db.Items.AnyAsync())
            return;

        db.Items.AddRange(
            new Item
            {
                Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                Name = "Notebook",
                UserId = Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580"),
                ShelfId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                BigImage = null,
                SmallImage = null,
                AttributeColorMain = "#656",
                AttributeColorSecond = "#656",
                AttributeType = 3,
                AttributeSeason = 4,
                AttributePattern = 5,
                AttributeMatterial = 6,
                isFavorite = true
            },
            new Item
            {
                Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                Name = "Pen",
                UserId = Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580"),
                ShelfId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                AttributeColorMain = "#656",
                AttributeColorSecond = "#656",
                AttributeType = 2,
                AttributeSeason = 1,
                AttributePattern = 3,
                AttributeMatterial = 7,
                isFavorite = false
            }
        );
    }


    // -------------------------
    // AttributesValues
    // -------------------------
    private static async Task SeedAttributesValues(ShelfsDataContext db)
    {
        if (await db.AttributesValues.AnyAsync())
            return;

        db.AttributesValues.AddRange(
        /// Types (значення збігаються з класами детектора в ParseImageService/classes.json і з довідником у БД)
            new AttributesValue
            {
                AttributeKey = 1,
                AttributeValue = "shirt",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 2,
                AttributeValue = "top, t-shirt, sweatshirt",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 3,
                AttributeValue = "sweater",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 4,
                AttributeValue = "cardigan",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 5,
                AttributeValue = "jacket",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 6,
                AttributeValue = "vest",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 7,
                AttributeValue = "pants",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 8,
                AttributeValue = "shorts",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 9,
                AttributeValue = "skirt",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 10,
                AttributeValue = "coat",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 11,
                AttributeValue = "dress",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 12,
                AttributeValue = "jumpsuit",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 13,
                AttributeValue = "cape",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 14,
                AttributeValue = "glasses",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 15,
                AttributeValue = "hat",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 16,
                AttributeValue = "headband, head covering, hair accessory",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 17,
                AttributeValue = "tie",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 18,
                AttributeValue = "glove",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 19,
                AttributeValue = "watch",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 20,
                AttributeValue = "belt",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 21,
                AttributeValue = "tights, stockings",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 22,
                AttributeValue = "sock",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 23,
                AttributeValue = "shoe",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 24,
                AttributeValue = "hood",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 25,
                AttributeValue = "scarf",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 26,
                AttributeValue = "bow",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 27,
                AttributeValue = "flower",
                AttributeId = 3
            },
            new AttributesValue
            {
                AttributeKey = 28,
                AttributeValue = "ruffle",
                AttributeId = 3
            },

            /// Seasons
            
            new AttributesValue
            {
                AttributeKey = 1,
                AttributeValue = "Early winter",
                AttributeId = 4
            }, 
            new AttributesValue
            {
                AttributeKey = 2,
                AttributeValue = "Midle winter",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 3,
                AttributeValue = "Late winter",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 4,
                AttributeValue = "Early spring",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 5,
                AttributeValue = "Midle spring",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 6,
                AttributeValue = "Late spring",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 7,
                AttributeValue = "Early summer",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 8,
                AttributeValue = "Midle summer",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 9,
                AttributeValue = "Late summer",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 10,
                AttributeValue = "Early autumn",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 11,
                AttributeValue = "Midle autumn",
                AttributeId = 4
            },
            new AttributesValue
            {
                AttributeKey = 12,
                AttributeValue = "Late autumn",
                AttributeId = 4
            },


            /// Petterns
            
            new AttributesValue
            {
                AttributeKey = 1,
                AttributeValue = "Solid (No Pattern)",
                AttributeId = 5
            }, 
            new AttributesValue
            {
                AttributeKey = 2,
                AttributeValue = "Stripes",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 3,
                AttributeValue = "Floral",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 4,
                AttributeValue = "Camouflage",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 5,
                AttributeValue = "Dots",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 6,
                AttributeValue = "Logo Print",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 7,
                AttributeValue = "Glitter",
                AttributeId = 5
            },
            new AttributesValue
            {
                AttributeKey = 8,
                AttributeValue = "Distressed",
                AttributeId = 5
            },

            /// Matterials

            new AttributesValue
            {
                AttributeKey = 1,
                AttributeValue = "Cotton",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 2,
                AttributeValue = "Polyester",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 3,
                AttributeValue = "Wool",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 4,
                AttributeValue = "Silk",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 5,
                AttributeValue = "Linen",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 6,
                AttributeValue = "Denim",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 7,
                AttributeValue = "Leather",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 8,
                AttributeValue = "Nylon",
                AttributeId = 6
            },
            new AttributesValue
            {
                AttributeKey = 9,
                AttributeValue = "Corduroy",
                AttributeId = 6
            }
        );
    }

    // -------------------------
    // Attributes
    // -------------------------
    private static async Task SeedAttributes(ShelfsDataContext db)
    {
        if (await db.Attributes.AnyAsync())
            return;

        db.Attributes.AddRange(
            new Attribute
            {
                AttributeKey = 1,
                Name = "Color 1"
            },
            new Attribute
            {
                AttributeKey = 2,
                Name = "Color 2"
            },
            new Attribute
            {
                AttributeKey = 3,
                Name = "Type"
            },
            new Attribute
            {
                AttributeKey = 4,
                Name = "Season"
            },
            new Attribute
            {
                AttributeKey = 5,
                Name = "Pattern"
            },
            new Attribute
            {
                AttributeKey = 6,
                Name = "Material"
            },
            new Attribute
            {
                AttributeKey = 7,
                Name = "Favourite"
            }
        );
    }
}
