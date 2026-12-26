using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Shared.Interfaces;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Services.Notifications;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 通知服务实现：站内信落库（Notifications 表）+ 外部通道扇出（短信/微信/邮件）。
    /// 站内信必落库；外部通道按用户偏好与平台部署配置 best-effort 扇出，失败不影响业务链路。
    /// </summary>
    public class NotificationService : INotificationService
    {
        private readonly ILogger<NotificationService> _logger;
        private readonly INotificationRepository _notificationRepository;
        private readonly IUserPreferenceRepository _preferenceRepository;
        private readonly IUserRepository _userRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IReadOnlyDictionary<string, IExternalNotificationChannel> _channels;

        public NotificationService(
            ILogger<NotificationService> logger,
            INotificationRepository notificationRepository,
            IUserPreferenceRepository preferenceRepository,
            IUserRepository userRepository,
            IUnitOfWork unitOfWork,
            IServiceScopeFactory scopeFactory,
            IEnumerable<IExternalNotificationChannel> channels)
        {
            _logger = logger;
            _notificationRepository = notificationRepository;
            _preferenceRepository = preferenceRepository;
            _userRepository = userRepository;
            _unitOfWork = unitOfWork;
            _scopeFactory = scopeFactory;
            _channels = channels.ToDictionary(c => c.Channel, StringComparer.OrdinalIgnoreCase);
        }

        public async Task SendToAdminsAsync(string title, string message, CancellationToken cancellationToken = default)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var adminIds = await db.Set<UserRole>()
                    .Where(ur => ur.Role != null && (ur.Role.Name == "Admin" || ur.Role.Name == "SuperAdmin"))
                    .Select(ur => ur.UserId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

                if (adminIds.Count == 0)
                {
                    _logger.LogWarning("管理员通知未发送：未找到 Admin/SuperAdmin 角色用户。Title={Title}", title);
                    return;
                }

                var notifications = adminIds
                    .Select(adminId => new Notification(adminId, Notification.TypeSystem, title, message))
                    .ToList();
                db.Set<Notification>().AddRange(notifications);
                await db.SaveChangesAsync(cancellationToken);

                _logger.LogInformation("管理员通知已发送: {Title} -> {Count} 人", title, adminIds.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "管理员通知发送失败: {Title}", title);
            }
        }

        public async Task SendToUserAsync(Guid userId, string title, string message, CancellationToken cancellationToken = default)
        {
            await AddInAppAsync(userId, Notification.TypeSystem, title, message, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 写一条站内信并立即提交（订阅者时序在业务事务提交后，需独立 SaveChanges）
        /// </summary>
        public async Task AddInAppAsync(Guid userId, string type, string title, string body,
            string? bizType = null, Guid? bizId = null, CancellationToken cancellationToken = default)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var notificationRepository = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                await notificationRepository.AddAsync(
                    new Notification(userId, type, title, body, bizType, bizId), cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("站内信已送达: UserId={UserId}, Type={Type}, Title={Title}", userId, type, title);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "站内信写入失败: UserId={UserId}, Type={Type}", userId, type);
            }
        }

        /// <summary>
        /// 多渠道外发：按用户偏好把同一内容扇出到启用的外部通道；未配置网关的通道只记日志。
        /// </summary>
        public async Task AddExternalAsync(Guid userId, string title, string body, CancellationToken cancellationToken = default)
        {
            try
            {
                var pref = await _preferenceRepository.GetByUserIdAsync(userId, cancellationToken);
                var smsEnabled = pref?.SmsNotificationEnabled ?? false;
                var weChatEnabled = pref?.WeChatNotificationEnabled ?? true;
                var emailEnabled = pref?.EmailNotificationEnabled ?? true;

                if (!smsEnabled && !weChatEnabled && !emailEnabled)
                    return;

                var user = await _userRepository.GetByIdAsync(userId, cancellationToken);

                await TrySendAsync("Sms", smsEnabled, userId, user?.Mobile, title, body, cancellationToken);
                // 微信订阅消息/客服消息的接收标识（openid）不在 API 用户表内，当前按 userId 占位交由通道/网关侧解析
                await TrySendAsync("WeChat", weChatEnabled, userId, userId.ToString(), title, body, cancellationToken);
                // API 用户档案当前无邮箱字段；邮件通道保留平台级配置能力，待用户档案补邮箱或接入身份目录后再传入真实收件地址
                await TrySendAsync("Email", emailEnabled, userId, null, title, body, cancellationToken);

                if (!_channels.Values.Any(c => c.IsReady))
                {
                    _logger.LogInformation("[外发-预留] 网关未就绪，多方式提醒暂仅站内信: UserId={UserId}, Title={Title}", userId, title);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "外部通道外发失败: UserId={UserId}", userId);
            }
        }

        private async Task TrySendAsync(string channel, bool userEnabled, Guid userId, string? contact, string title, string body, CancellationToken cancellationToken)
        {
            if (!userEnabled) return;
            if (!_channels.TryGetValue(channel, out var sender) || !sender.IsReady)
            {
                _logger.LogInformation("[外发-{Channel}] 通道未启用或未配置，跳过: UserId={UserId}, Title={Title}", channel, userId, title);
                return;
            }

            var result = await sender.SendAsync(userId, contact, title, body, cancellationToken);
            if (!result.Success)
                _logger.LogWarning("[外发-{Channel}] 发送失败: UserId={UserId}, Error={Error}", channel, userId, result.Error);
        }
    }
}
