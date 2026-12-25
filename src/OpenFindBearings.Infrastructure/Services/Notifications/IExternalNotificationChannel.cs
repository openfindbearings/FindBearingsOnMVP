using Microsoft.Extensions.Configuration;

namespace OpenFindBearings.Infrastructure.Services.Notifications;

/// <summary>外部通知通道发送结果。</summary>
public sealed record ExternalChannelSendResult(bool Success, string? Error = null)
{
    public static ExternalChannelSendResult Ok() => new(true);
    public static ExternalChannelSendResult Fail(string error) => new(false, error);
}

/// <summary>平台级外部通知通道（单平台部署配置驱动，不走租户表）。</summary>
public interface IExternalNotificationChannel
{
    /// <summary>通道名：Sms/WeChat/Email。</summary>
    string Channel { get; }

    /// <summary>通道是否已配置并启用。</summary>
    bool IsReady { get; }

    /// <summary>发送通知。</summary>
    Task<ExternalChannelSendResult> SendAsync(Guid userId, string? contact, string title, string body, CancellationToken cancellationToken = default);
}

/// <summary>通道公共配置读取。</summary>
internal static class NotificationChannelConfig
{
    public static bool IsEnabled(Microsoft.Extensions.Configuration.IConfiguration configuration, string channel)
        => configuration.GetValue<bool?>($"Notifications:{channel}:Enabled")
           ?? configuration.GetValue<bool?>($"{channel}:Enabled")
           ?? false;

    public static string? Get(Microsoft.Extensions.Configuration.IConfiguration configuration, string channel, string key)
        => configuration[$"Notifications:{channel}:{key}"];
}
