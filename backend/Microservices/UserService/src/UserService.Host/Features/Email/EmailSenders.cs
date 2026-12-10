using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using UserService.src.UserService.Common.Interfaces;

namespace UserService.src.UserService.Host.Features.Email;

/// <summary>Налаштування пошти (секція Email). Якщо Host порожній, листи не надсилаються, а пишуться в лог (див. <see cref="LoggingEmailSender"/>).</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    /// <summary>true: StartTLS (або SSL на порту 465); false: без шифрування (лише для локального тестового сервера).</summary>
    public bool UseTls { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "no-reply@onlineshelf.local";
    public string FromName { get; set; } = "OnlineShelf";

    /// <summary>Адреса сторінки фронтенду, куди веде посилання з листа; токен додається як ?token=.</summary>
    public string ConfirmUrlBase { get; set; } = "http://localhost:5173/confirm-email";
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(o.FromName, o.From));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        var security = !o.UseTls ? SecureSocketOptions.None
            : o.Port == 465 ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTls;
        await client.ConnectAsync(o.Host, o.Port, security, ct);
        if (!string.IsNullOrEmpty(o.User))
        {
            await client.AuthenticateAsync(o.User, o.Password, ct);
        }

        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}

/// <summary>Замість надсилання пише лист у лог: так Development працює без SMTP, а посилання підтвердження видно в консолі.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> log) : IEmailSender
{
    public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        log.LogWarning("Email is not configured (Email:Host is empty). Would send to {To}: {Subject}\n{Body}", toEmail, subject, htmlBody);
        return Task.CompletedTask;
    }
}
