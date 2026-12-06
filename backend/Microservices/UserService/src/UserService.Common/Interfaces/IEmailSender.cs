namespace UserService.src.UserService.Common.Interfaces;

/// <summary>Надсилання листів. Окремий інтерфейс, щоб тести й Development обходилися без поштового сервера.</summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default);
}
