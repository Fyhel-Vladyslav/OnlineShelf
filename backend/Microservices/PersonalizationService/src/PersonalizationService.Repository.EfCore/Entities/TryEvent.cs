namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

/// <summary>Подія «Спробую»: вибір одного образу з показаного набору. Знімок набору зберігається цілком (jsonb).</summary>
public class TryEvent
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid GenerationId { get; set; }
    public string ChosenOutfitKey { get; set; } = string.Empty;
    public int ChosenPosition { get; set; }
    public string ScorerVersion { get; set; } = string.Empty;

    /// <summary>JSON-масив ShownOutfit (camelCase), колонка jsonb.</summary>
    public string Shown { get; set; } = "[]";

    public DateTime CreatedAt { get; set; }

    /// <summary>Подію враховано в лічильниках профілю. Скидання прапора з очищенням profile_features перебудовує профіль.</summary>
    public bool ProfileApplied { get; set; }
}
