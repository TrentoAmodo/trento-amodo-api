using System.Threading.Channels;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeKit;
using TrentoAmodo.Application.Accounts;

namespace TrentoAmodo.Infrastructure.Accounts;

/// <summary>Queues e-mails in memory, so the request does not wait for the SMTP server.</summary>
public class EmailQueue(ILogger<EmailQueue> logger) : IEmailSender
{
    private readonly Channel<(string Email, string Code)> _channel =
        Channel.CreateBounded<(string Email, string Code)>(100);

    public ChannelReader<(string Email, string Code)> Reader => _channel.Reader;

    public Task SendPasswordResetCodeAsync(string email, string code, CancellationToken ct)
    {
        if (!_channel.Writer.TryWrite((email, code)))
            logger.LogError("E-mail queue full: password reset e-mail dropped.");
        return Task.CompletedTask;
    }
}

public class EmailWorker(EmailQueue queue, SmtpEmailSender sender, ILogger<EmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (email, code) in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(email, code, stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Password reset e-mail not sent.");
            }
        }
    }
}

public class SmtpEmailSender(IConfiguration config, IHostEnvironment env, ILogger<SmtpEmailSender> logger)
{
    public async Task SendAsync(string email, string code, CancellationToken ct)
    {
        var smtp = config.GetSection("Smtp");
        if (string.IsNullOrEmpty(smtp["Host"]))
        {
            if (env.IsDevelopment()) logger.LogWarning("SMTP not configured. Reset code for {Email}: {Code}", email, code);
            else logger.LogError("SMTP not configured: password reset e-mail not sent.");
            return;
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(smtp["From"] ?? smtp["User"]!));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = "Your TrentoAModo reset code";
        message.Body = new TextPart("plain")
        {
            Text = $"Your code is {code}. It expires in 15 minutes. If you did not ask for it, ignore this e-mail."
        };

        using var client = new SmtpClient();
        await client.ConnectAsync(smtp["Host"]!, int.Parse(smtp["Port"] ?? "587"), SecureSocketOptions.StartTls, ct);
        if (!string.IsNullOrEmpty(smtp["User"]))
            await client.AuthenticateAsync(smtp["User"]!, smtp["Password"] ?? "", ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
