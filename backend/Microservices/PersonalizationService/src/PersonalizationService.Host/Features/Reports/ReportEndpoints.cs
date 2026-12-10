using System.Globalization;
using FastEndpoints;
using PersonalizationService.Extentions;
using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Reports;

namespace PersonalizationService.src.PersonalizationService.Host.Features.Reports;

public sealed class SummaryReportRequest
{
    /// <summary>За скільки останніх днів рахувати звіт (1–365, за замовчуванням 30).</summary>
    public int? Days { get; set; }
}

/// <summary>
/// GET /personalization/reports/summary: моніторинг відгуку (кореляція скору моделі з оцінками, розподіл тегів, позиції,
/// ефект персоналізації). Лише адміністратор (AdminPolicy).
/// </summary>
public sealed class SummaryReportEndpoint(ReportService reports) : Endpoint<SummaryReportRequest, SummaryReport>
{
    public override void Configure()
    {
        Get(ApiRoutes.ReportSummary);
        Policies(JwtAuthorizationExtension.AdminPolicy);
    }

    public override async Task HandleAsync(SummaryReportRequest req, CancellationToken ct)
    {
        var days = Math.Clamp(req.Days ?? 30, 1, 365);
        await Send.OkAsync(await reports.GetSummaryAsync(days, ct), ct);
    }
}

public sealed class ReplayReportRequest
{
    public int? Days { get; set; }

    /// <summary>Списки значень через кому, напр. gammas=0.25,0.5,1. Без значення береться поточне з конфігурації.</summary>
    public string? Gammas { get; set; }
    public string? PriorKs { get; set; }
    public string? HalfLifeDays { get; set; }
}

public sealed record ReplayReportResponse(int Days, IReadOnlyList<ReplayResult> Results);

/// <summary>
/// GET /personalization/reports/replay: офлайн-підбір параметрів. Програє «Спробую» кожного користувача за часом і
/// порівнює ранг вибраного образу за базовим скором і з множниками для сітки gammas × priorKs × halfLifeDays.
/// </summary>
public sealed class ReplayReportEndpoint(ReportService reports, IOptions<PersonalizationOptions> options)
    : Endpoint<ReplayReportRequest, ReplayReportResponse>
{
    public override void Configure()
    {
        Get(ApiRoutes.ReportReplay);
        Policies(JwtAuthorizationExtension.AdminPolicy);
    }

    public override async Task HandleAsync(ReplayReportRequest req, CancellationToken ct)
    {
        var settings = options.Value;
        var gammas = ParseList(req.Gammas, settings.Gamma, "Gammas");
        var priorKs = ParseList(req.PriorKs, settings.PriorK, "PriorKs");
        var halfLives = ParseList(req.HalfLifeDays, settings.HalfLifeDays, "HalfLifeDays");

        if (gammas.Count * priorKs.Count * halfLives.Count > ReportService.MaxReplayCombinations)
        {
            AddError($"At most {ReportService.MaxReplayCombinations} parameter combinations are allowed.");
        }
        ThrowIfAnyErrors();

        var days = Math.Clamp(req.Days ?? 90, 1, 365);
        await Send.OkAsync(new ReplayReportResponse(days, await reports.ReplayAsync(days, gammas, priorKs, halfLives, ct)), ct);
    }

    private List<double> ParseList(string? raw, double fallback, string name)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [fallback];
        }

        var values = new List<double>();
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value >= 0)
            {
                values.Add(value);
            }
            else
            {
                AddError($"{name} must be a comma-separated list of non-negative numbers.");
                return [fallback];
            }
        }

        return values;
    }
}
