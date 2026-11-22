using SmartWallet.Application.Abstractions.Services;

namespace SmartWallet.IntegrationTests;
public class FakeEmailSender : IEmailSender
{
    public string? LastMessage { get; private set; }
    public string? LastHtml { get; private set; }

    public Task SendAsync(string recipient, string subject, string textBody, string htmlBody,
        CancellationToken cancellationToken = default)
    {
        LastMessage = textBody;
        LastHtml = htmlBody;
        return Task.CompletedTask;
    }
}
