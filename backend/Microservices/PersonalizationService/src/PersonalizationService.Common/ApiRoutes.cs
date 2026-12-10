namespace PersonalizationService.src.PersonalizationService.Common;

public static class ApiRoutes
{
    public const string Personalization = "personalization";

    public const string Try = $"{Personalization}/try";
    public const string Tags = $"{Personalization}/tags";

    public const string Prompt = $"{Personalization}/prompt";
    public const string PromptShown = $"{Prompt}/{{PromptId}}/shown";
    public const string PromptAnswer = $"{Prompt}/{{PromptId}}/answer";
    public const string PromptDismiss = $"{Prompt}/{{PromptId}}/dismiss";

    public const string Reports = $"{Personalization}/reports";
    public const string ReportSummary = $"{Reports}/summary";
    public const string ReportReplay = $"{Reports}/replay";
}
