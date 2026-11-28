namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

/// <summary>Довідник кодів тегів відгуку. Тексти й переклад живуть на фронтенді, тут лише код і категорія.</summary>
public class FeedbackTag
{
    public string Code { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
