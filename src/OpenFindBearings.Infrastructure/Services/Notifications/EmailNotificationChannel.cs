using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace OpenFindBearings.Infrastructure.Services.Notifications;

/// <summary>平台级邮件通知通道（SMTP，配置来自 Notifications:Email:*）。</summary>
public sealed class EmailNotificationChannel : IExternalNotificationChannel
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailNotificationChannel> _logger;

    public EmailNotificationChannel(IConfiguration configuration, ILogger<EmailNotificationChannel> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public string Channel => "Email";
    public bool IsReady => NotificationChannelConfig.IsEnabled(_configuration, Channel)
        && !string.IsNullOrWhiteSpace(NotificationChannelConfig.Get(_configuration, Channel, "Smtp:Host"))
        && !string.IsNullOrWhiteSpace(NotificationChannelConfig.Get(_configuration, Channel, "Smtp:From"));

    public async Task<ExternalChannelSendResult> SendAsync(Guid userId, string? contact, string title, string body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(contact))
            return ExternalChannelSendResult.Fail("收件人邮箱为空");

        var host = NotificationChannelConfig.Get(_configuration, Channel, "Smtp:Host");
        var from = NotificationChannelConfig.Get(_configuration, Channel, "Smtp:From");
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            return ExternalChannelSendResult.Fail("邮件通道未配置");

        var port = int.TryParse(NotificationChannelConfig.Get(_configuration, Channel, "Smtp:Port"), out var p) ? p : 587;
        var enableSsl = !string.Equals(NotificationChannelConfig.Get(_configuration, Channel, "Smtp:EnableSsl"), "false", StringComparison.OrdinalIgnoreCase);
        var userName = NotificationChannelConfig.Get(_configuration, Channel, "Smtp:UserName");
        var password = NotificationChannelConfig.Get(_configuration, Channel, "Smtp:Password");

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            Credentials = string.IsNullOrWhiteSpace(userName) ? CredentialCache.DefaultNetworkCredentials : new NetworkCredential(userName, password)
        };
        using var message = new MailMessage(from, contact, title, body);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMailAsync(message);
            _logger.LogInformation("[外发-邮件] 发送成功: UserId={UserId}", userId);
            return ExternalChannelSendResult.Ok();
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException)
        {
            _logger.LogWarning(ex, "[外发-邮件] 发送失败: UserId={UserId}", userId);
            return ExternalChannelSendResult.Fail("邮件发送失败");
        }
    }
}
