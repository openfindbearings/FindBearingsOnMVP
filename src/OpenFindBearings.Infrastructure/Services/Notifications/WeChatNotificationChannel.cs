using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace OpenFindBearings.Infrastructure.Services.Notifications;

/// <summary>平台级微信通知通道（配置驱动：log/http_json，webhook/订阅消息网关由部署方提供）。</summary>
public sealed class WeChatNotificationChannel : IExternalNotificationChannel
{
    public const string HttpClientName = "platform-wechat-gateway";
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WeChatNotificationChannel> _logger;

    public WeChatNotificationChannel(IConfiguration configuration, IHttpClientFactory httpClientFactory, ILogger<WeChatNotificationChannel> logger)
    {
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public string Channel => "WeChat";
    public bool IsReady => NotificationChannelConfig.IsEnabled(_configuration, Channel)
        && !string.IsNullOrWhiteSpace(NotificationChannelConfig.Get(_configuration, Channel, "ProviderType"));

    public async Task<ExternalChannelSendResult> SendAsync(Guid userId, string? contact, string title, string body, CancellationToken cancellationToken = default)
    {
        var providerType = (NotificationChannelConfig.Get(_configuration, Channel, "ProviderType") ?? string.Empty).Trim().ToLowerInvariant();
        switch (providerType)
        {
            case "log":
                _logger.LogInformation("[外发-微信][log] UserId={UserId}, Title={Title}", userId, title);
                return ExternalChannelSendResult.Ok();
            case "http_json":
                return await SendHttpJsonAsync(userId, contact, title, body, cancellationToken);
            default:
                return ExternalChannelSendResult.Fail($"微信通道 ProviderType 无效: {providerType}");
        }
    }

    private async Task<ExternalChannelSendResult> SendHttpJsonAsync(Guid userId, string? contact, string title, string body, CancellationToken cancellationToken)
    {
        var url = NotificationChannelConfig.Get(_configuration, Channel, "HttpUrl");
        if (string.IsNullOrWhiteSpace(url)) return ExternalChannelSendResult.Fail("微信通道缺少 HttpUrl");

        var template = NotificationChannelConfig.Get(_configuration, Channel, "HttpBodyTemplate");
        var payload = string.IsNullOrWhiteSpace(template)
            ? JsonSerializer.Serialize(new { userId, contact, title, body })
            : template.Replace("{{userId}}", userId.ToString()).Replace("{{contact}}", contact ?? string.Empty).Replace("{{title}}", title).Replace("{{body}}", body);

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        var auth = NotificationChannelConfig.Get(_configuration, Channel, "HttpAuthHeader");
        if (!string.IsNullOrWhiteSpace(auth)) request.Headers.TryAddWithoutValidation("Authorization", auth);

        try
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("[外发-微信] 网关失败: UserId={UserId}, Status={Status}", userId, (int)response.StatusCode);
                return ExternalChannelSendResult.Fail($"微信网关返回 {(int)response.StatusCode}");
            }
            _logger.LogInformation("[外发-微信] 发送成功: UserId={UserId}", userId);
            return ExternalChannelSendResult.Ok();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "[外发-微信] 网关调用异常: UserId={UserId}", userId);
            return ExternalChannelSendResult.Fail("微信网关调用失败");
        }
    }
}
