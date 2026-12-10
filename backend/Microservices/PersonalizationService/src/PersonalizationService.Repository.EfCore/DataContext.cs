using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Repository.EfCore;

public class DataContext(DbContextOptions<DataContext> options) : DbContext(options)
{
    /// <summary>Схема в спільній БД onlineShelf_db (як user_service і outfit_offer_service).</summary>
    public const string Schema = "personalization_service";

    public DbSet<TryEvent> TryEvents { get; set; }
    public DbSet<FeedbackTag> FeedbackTags { get; set; }
    public DbSet<FeedbackPrompt> FeedbackPrompts { get; set; }
    public DbSet<PromptSchedule> PromptSchedules { get; set; }
    public DbSet<FeedbackResponse> FeedbackResponses { get; set; }
    public DbSet<FeedbackResponseTag> FeedbackResponseTags { get; set; }
    public DbSet<ProfileFeature> ProfileFeatures { get; set; }
    public DbSet<UserProfile> UserProfiles { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<TryEvent>(e =>
        {
            e.ToTable("try_events");
            e.Property(x => x.ChosenOutfitKey).HasMaxLength(32);
            e.Property(x => x.ScorerVersion).HasMaxLength(100);
            e.Property(x => x.Shown).HasColumnType("jsonb");
            // Повторний клік по тому самому образу тієї самої генерації не створює нової події
            e.HasIndex(x => new { x.UserId, x.GenerationId, x.ChosenOutfitKey }).IsUnique();
            // Читання подій користувача за часом (профіль, поп-ап)
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // Пошук подій, ще не врахованих у профілі
            e.HasIndex(x => new { x.UserId, x.ProfileApplied });
        });

        modelBuilder.Entity<FeedbackTag>(t =>
        {
            t.ToTable("feedback_tags");
            t.HasKey(x => x.Code);
            t.Property(x => x.Code).HasMaxLength(50);
            t.Property(x => x.Category).HasMaxLength(30);
        });

        modelBuilder.Entity<FeedbackPrompt>(p =>
        {
            p.ToTable("feedback_prompts");
            p.Property(x => x.OutfitKey).HasMaxLength(32);
            p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            // Один prompt на одну подію «Спробую»: гонка двох GET не створить дубль
            p.HasIndex(x => x.TryEventId).IsUnique();
            p.HasOne<TryEvent>().WithMany().HasForeignKey(x => x.TryEventId).OnDelete(DeleteBehavior.Cascade);
            // Відкриті prompt'и користувача (вибір наступного) і правило «один prompt на образ у вікні TTL»
            p.HasIndex(x => new { x.UserId, x.Status });
            p.HasIndex(x => new { x.UserId, x.OutfitKey });
        });

        modelBuilder.Entity<PromptSchedule>(s =>
        {
            s.ToTable("prompt_schedule");
            s.HasKey(x => x.UserId);
        });

        modelBuilder.Entity<FeedbackResponse>(r =>
        {
            r.ToTable("feedback_responses");
            // Повторна відповідь на той самий prompt неможлива
            r.HasIndex(x => x.PromptId).IsUnique();
            r.HasOne<FeedbackPrompt>().WithMany().HasForeignKey(x => x.PromptId).OnDelete(DeleteBehavior.Cascade);
            r.HasIndex(x => new { x.UserId, x.AnsweredAt });
            r.HasIndex(x => new { x.UserId, x.ProfileApplied });
            r.HasMany(x => x.Tags).WithOne().HasForeignKey(x => x.ResponseId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FeedbackResponseTag>(t =>
        {
            t.ToTable("feedback_response_tags");
            t.HasKey(x => new { x.ResponseId, x.TagCode });
            t.Property(x => x.TagCode).HasMaxLength(50);
            // Тег із відповіді не можна видалити з довідника (його вимикають через is_active)
            t.HasOne<FeedbackTag>().WithMany().HasForeignKey(x => x.TagCode).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProfileFeature>(f =>
        {
            f.ToTable("profile_features");
            f.HasKey(x => new { x.UserId, x.FeatureKey });
            f.Property(x => x.FeatureKey).HasMaxLength(64);
        });

        modelBuilder.Entity<UserProfile>(u =>
        {
            u.ToTable("user_profiles");
            u.HasKey(x => x.UserId);
        });
    }
}
