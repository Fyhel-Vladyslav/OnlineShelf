namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

public enum PromptStatus
{
    /// <summary>Створений, ще не показаний.</summary>
    Pending,
    /// <summary>Показаний; без відповіді стане Dismissed (неявне закриття) або Expired.</summary>
    Shown,
    /// <summary>Закритий без відповіді; можна спитати ще раз, доки не вичерпано MaxAsksPerPrompt.</summary>
    Dismissed,
    Answered,
    /// <summary>Застарів (PromptTtlDays) або вичерпав MaxAsksPerPrompt.</summary>
    Expired,
}

/// <summary>Питання «як вийшло» про образ із події «Спробую»: один prompt на одну подію.</summary>
public class FeedbackPrompt
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TryEventId { get; set; }

    /// <summary>Копія ключа вибраного образу: правило «один prompt на образ у вікні TTL» працює без читання знімків.</summary>
    public string OutfitKey { get; set; } = string.Empty;

    public PromptStatus Status { get; set; }
    public int AskedCount { get; set; }

    /// <summary>Час події «Спробую», а не час створення рядка: від нього рахуються MinDelayAfterTry і TTL.</summary>
    public DateTime CreatedAt { get; set; }
    public DateTime? ShownAt { get; set; }
    public DateTime? AnsweredAt { get; set; }
}

/// <summary>Стан графіка показу поп-апу користувача.</summary>
public class PromptSchedule
{
    public Guid UserId { get; set; }

    /// <summary>До цього моменту поп-ап не показуємо; null, доки жодного разу не показували.</summary>
    public DateTime? NextAllowedAt { get; set; }

    /// <summary>Скільки показів поспіль закрито без відповіді; вибирає інтервал 3 → 7 → 14 днів.</summary>
    public int DismissStreak { get; set; }
}

public class FeedbackResponse
{
    public Guid Id { get; set; }
    public Guid PromptId { get; set; }
    public Guid UserId { get; set; }
    public int Rating { get; set; }
    public DateTime AnsweredAt { get; set; }

    /// <summary>Оцінку враховано в лічильниках профілю.</summary>
    public bool ProfileApplied { get; set; }

    public List<FeedbackResponseTag> Tags { get; set; } = [];
}

public class FeedbackResponseTag
{
    public Guid ResponseId { get; set; }
    public string TagCode { get; set; } = string.Empty;
}
