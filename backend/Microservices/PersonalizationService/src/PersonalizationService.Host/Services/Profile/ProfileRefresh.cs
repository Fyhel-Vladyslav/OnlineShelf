namespace PersonalizationService.src.PersonalizationService.Host.Services.Profile;

public static class ProfileRefresh
{
    /// <summary>Best-effort: подія чи відповідь уже збережені, тож збій профілю не має ламати відповідь користувачу.</summary>
    public static async Task TryAsync(ProfileService profiles, Guid userId, ILogger logger, CancellationToken ct)
    {
        try
        {
            await profiles.RefreshAsync(userId, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Profile refresh for user {UserId} failed; it will be applied on the next read", userId);
        }
    }
}
