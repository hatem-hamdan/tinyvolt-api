using System.Net.Http.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace TinyVolt.Business.Services;

public class MailService
{
    private readonly EmailSettings _email;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<MailService> _log;

    public MailService(EmailSettings email, IHttpClientFactory http, ILogger<MailService> log)
    {
        _email = email;
        _http = http;
        _log = log;
    }

    public bool IsConfigured =>
        HasRelay
        || (!string.IsNullOrWhiteSpace(_email.Host)
            && _email.Port > 0
            && !string.IsNullOrWhiteSpace(_email.User)
            && !string.IsNullOrWhiteSpace(_email.Password));

    private bool HasRelay =>
        !string.IsNullOrWhiteSpace(_email.RelayUrl) && !string.IsNullOrWhiteSpace(_email.RelaySecret);

    public async Task SendAsync(string to, string subject, string body, string? html = null)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Email is not configured.");
        }

        if (HasRelay)
        {
            await SendViaRelayAsync(to, subject, body, html);
            return;
        }

        await SendViaSmtpAsync(to, subject, body, html);
    }

    private async Task SendViaRelayAsync(string to, string subject, string body, string? html)
    {
        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(20);

        using var request = new HttpRequestMessage(HttpMethod.Post, _email.RelayUrl.Trim());
        request.Headers.TryAddWithoutValidation("X-Reset-Secret", _email.RelaySecret);
        request.Content = JsonContent.Create(new { to, subject, text = body, html });

        using var response = await client.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            _log.LogError("Password reset relay returned {Status}", (int)response.StatusCode);
            throw new InvalidOperationException("The email relay rejected the message.");
        }

        _log.LogInformation("Sent password reset email.");
    }

    private async Task SendViaSmtpAsync(string to, string subject, string body, string? html)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_email.FromName, _email.User.Trim()));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        var builder = new BodyBuilder { TextBody = body };
        if (!string.IsNullOrWhiteSpace(html))
        {
            builder.HtmlBody = html;
        }

        message.Body = builder.ToMessageBody();

        using var client = new SmtpClient
        {
            Timeout = 8000
        };

        await client.ConnectAsync(_email.Host, _email.Port, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(_email.User.Trim(), _email.Password.Replace(" ", ""));
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
        _log.LogInformation("Sent password reset email.");
    }
}
