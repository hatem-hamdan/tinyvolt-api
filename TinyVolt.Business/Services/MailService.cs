using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace TinyVolt.Business.Services;

public class MailService
{
    private readonly EmailSettings _email;
    private readonly ILogger<MailService> _log;

    public MailService(EmailSettings email, ILogger<MailService> log)
    {
        _email = email;
        _log = log;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_email.Host)
        && _email.Port > 0
        && !string.IsNullOrWhiteSpace(_email.User)
        && !string.IsNullOrWhiteSpace(_email.Password);

    public async Task SendAsync(string to, string subject, string body)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Email is not configured.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_email.FromName, _email.User.Trim()));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        await client.ConnectAsync(_email.Host, _email.Port, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(_email.User.Trim(), _email.Password.Replace(" ", ""));
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
        _log.LogInformation("Sent password reset email.");
    }
}
