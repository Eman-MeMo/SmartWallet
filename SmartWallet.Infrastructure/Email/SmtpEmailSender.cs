using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Microsoft.Extensions.Options;
using SmartWallet.Application.Abstractions.Services;

namespace SmartWallet.Infrastructure.Email;

public class SmtpEmailSender : IEmailSender
{
    private readonly EmailSettings _settings;

    public SmtpEmailSender(IOptions<EmailSettings> settings)
    {
        _settings = settings.Value;
    }

    public async Task SendAsync(string recipient, string subject, string textBody, string htmlBody,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SenderEmail) ||
            string.IsNullOrWhiteSpace(_settings.AppPassword) ||
            string.IsNullOrWhiteSpace(_settings.Host) ||
            _settings.Port < 1 || _settings.Port > 65535)
        {
            throw new InvalidOperationException("Email settings are missing or invalid.");
        }

        using var mailMessage = new MailMessage
        {
            From = new MailAddress(_settings.SenderEmail, "Smart Wallet"),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8
        };
        mailMessage.To.Add(recipient);
        mailMessage.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(textBody, Encoding.UTF8, MediaTypeNames.Text.Plain));
        mailMessage.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html));

        using var client = new SmtpClient(_settings.Host, _settings.Port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(_settings.SenderEmail, _settings.AppPassword),
            Timeout = 15000
        };

        await client.SendMailAsync(mailMessage, cancellationToken);
    }
}
