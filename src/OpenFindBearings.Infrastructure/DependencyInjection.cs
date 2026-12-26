using Microsoft.EntityFrameworkCore;
using Amazon.S3;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Shared.Interfaces;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Infrastructure.Persistence;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Persistence.Repositories;
using OpenFindBearings.Infrastructure.Services;
using OpenFindBearings.Infrastructure.Services.ObjectStorage;
using StackExchange.Redis;

namespace OpenFindBearings.Infrastructure
{
    /// <summary>
    /// 基础设施层依赖注入配置
    /// </summary>
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            // ============ 1. 添加DbContext ============
            // 连接串 Timezone=UTC 确保 Npgsql 读写均为 UTC，无需自定义拦截器
            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"),
                    b => b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName));
            });

            // 注册 UnitOfWork
            services.AddScoped<IUnitOfWork, UnitOfWork>();

            // ============ 2. 注册所有仓储 ============

            // 核心业务仓储
            services.AddScoped<IBearingRepository, BearingRepository>();
            services.AddScoped<IMerchantRepository, MerchantRepository>();
            services.AddScoped<IMerchantBearingRepository, MerchantBearingRepository>();
            services.AddScoped<IBearingInterchangeRepository, BearingInterchangeRepository>();
            // v2.21.0 型号线索：记录型号库未收录型号，供管理员判断是否建档
            services.AddScoped<IBearingLeadRepository, BearingLeadRepository>();
            services.AddScoped<ICorrectionRequestRepository, CorrectionRequestRepository>();
            // v2.22.1 意见反馈：用户提交 + 管理端分诊与一次性回复
            services.AddScoped<IUserFeedbackRepository, UserFeedbackRepository>();
            services.AddScoped<IMerchantDocumentRepository, MerchantDocumentRepository>();

            // 品牌和类型字典仓储
            services.AddScoped<IBrandRepository, BrandRepository>();
            services.AddScoped<IBearingTypeRepository, BearingTypeRepository>();

            // 用户相关仓储
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IUserPreferenceRepository, UserPreferenceRepository>();

            // 用户收藏与历史仓储
            services.AddScoped<IUserBearingFavoriteRepository, UserBearingFavoriteRepository>();
            services.AddScoped<IUserMerchantFollowRepository, UserMerchantFollowRepository>();
            services.AddScoped<IUserBearingHistoryRepository, UserBearingHistoryRepository>();
            services.AddScoped<IUserMerchantHistoryRepository, UserMerchantHistoryRepository>();

            // 改动说明（2026-12-12 账号合并）：第三方空号个人数据迁移到手机号账号
            services.AddScoped<IUserAccountMergeService, UserAccountMergeService>();

            // 权限相关仓储
            services.AddScoped<IRoleRepository, RoleRepository>();
            services.AddScoped<IPermissionRepository, PermissionRepository>();
            services.AddScoped<IUserRoleRepository, UserRoleRepository>();
            services.AddScoped<IRolePermissionRepository, RolePermissionRepository>();

            // 审核日志和系统配置仓储
            services.AddScoped<IAuditLogRepository, AuditLogRepository>();
            services.AddScoped<ISystemConfigRepository, SystemConfigRepository>();

            // 邀请仓储
            services.AddScoped<IStaffInvitationRepository, StaffInvitationRepository>();

            // 商户成员仓储（一人多商户的唯一事实源）
            services.AddScoped<IMerchantMemberRepository, MerchantMemberRepository>();

        // 改动说明：站内信仓储（通知事件订阅者与消息中心端点共用）
        services.AddScoped<INotificationRepository, NotificationRepository>();

        // v1.32.0 积分底座：账户/流水/规则仓储
        services.AddScoped<IPointAccountRepository, PointAccountRepository>();
        services.AddScoped<IPointTransactionRepository, PointTransactionRepository>();
        services.AddScoped<IPointGrantRuleRepository, PointGrantRuleRepository>();
        // v1.34.0：一次性奖励认领台账（号/照维度防刷，永不随注销删除）
        services.AddScoped<IPointRewardClaimRepository, PointRewardClaimRepository>();
        // v2.7.0 G7：用户积分等级阈值仓储
        services.AddScoped<IPointLevelRepository, PointLevelRepository>();
        // v1.35.0 寻货：需求/应答仓储
        services.AddScoped<ISourcingDemandRepository, SourcingDemandRepository>();
        // v1.0.0 评价系统：评价、举报、敏感词词库
        services.AddScoped<OpenFindBearings.Domain.Repositories.ITradeReviewRepository, TradeReviewRepository>();
        services.AddScoped<OpenFindBearings.Domain.Repositories.IReviewReportRepository, ReviewReportRepository>();
        services.AddScoped<OpenFindBearings.Domain.Repositories.ISensitiveWordRepository, SensitiveWordRepository>();
        // v1.0.1 评价系统：L1 高危词命中留痕（累计违规暂停评价能力）
        services.AddScoped<OpenFindBearings.Domain.Repositories.IReviewViolationRepository, ReviewViolationRepository>();
        services.AddScoped<ISourcingResponseRepository, SourcingResponseRepository>();
        // 改动说明（v2.18.0 T1 会话）：撮合会话仓储（会话容器 + 消息，未读按已读水位实时推算）
        services.AddScoped<ISourcingConversationRepository, SourcingConversationRepository>();
        // v2.1.0 成就子系统：定义目录 + 一表双轨解锁进度仓储
        services.AddScoped<IAchievementRepository, AchievementRepository>();

            // ============ 3. 注册缓存服务 ============

            // 读取缓存配置
            var cacheSettings = configuration.GetSection("CacheSettings").Get<CacheSettings>()
                ?? new CacheSettings();

            // 添加内存缓存
            services.AddMemoryCache(options =>
            {
                options.SizeLimit = cacheSettings.MemoryCacheSizeLimit * 1024 * 1024;
                options.ExpirationScanFrequency = TimeSpan.FromMinutes(1);
            });

            // 如果启用Redis，注册Redis连接
            if (cacheSettings.EnableRedis && !string.IsNullOrEmpty(cacheSettings.RedisConnectionString))
            {
                services.AddSingleton<IConnectionMultiplexer>(sp =>
                {
                    var config = ConfigurationOptions.Parse(cacheSettings.RedisConnectionString);
                    config.AbortOnConnectFail = false;
                    config.ConnectTimeout = 5000;

                    var logger = sp.GetRequiredService<ILogger<IConnectionMultiplexer>>();

                    try
                    {
                        var connection = ConnectionMultiplexer.Connect(config);
                        connection.ConnectionFailed += (sender, e) =>
                        {
                            logger.LogWarning(e.Exception, "Redis连接失败: {EndPoint}", e.EndPoint);
                        };
                        connection.ConnectionRestored += (sender, e) =>
                        {
                            logger.LogInformation("Redis连接恢复: {EndPoint}", e.EndPoint);
                        };

                        logger.LogInformation("Redis连接成功");
                        return connection;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Redis连接失败，将降级为内存缓存");
                        return null!;
                    }
                });
            }

            // 注册缓存服务
            services.AddSingleton<ICacheService, CacheService>();

            // ============ 4. 注册认证服务客户端 ============
            // 改动说明（2026-11-30）：服务间调用 Identity 走 Identity:BaseUrl（生产为集群内地址），
            // 因为 identity ingress 已对 /api/* 返回 403；未配置时回退公网 Authority 兼容本地调试
            var identityBaseUrl = configuration["Identity:BaseUrl"]
                ?? configuration["Authentication:Authority"]
                ?? "https://localhost:7201";

            services.AddHttpClient<IIdentityService, IdentityService>(client =>
            {
                client.BaseAddress = new Uri(identityBaseUrl);
                client.DefaultRequestHeaders.Add("Accept", "application/json");
                client.Timeout = TimeSpan.FromSeconds(30);
            });

            // ============ 5. 注册其他基础设施服务 ============

            // 通知服务（站内信 + 平台级外部通道，单平台部署配置驱动）
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<OpenFindBearings.Infrastructure.Services.Notifications.IExternalNotificationChannel, OpenFindBearings.Infrastructure.Services.Notifications.EmailNotificationChannel>();
            services.AddScoped<OpenFindBearings.Infrastructure.Services.Notifications.IExternalNotificationChannel, OpenFindBearings.Infrastructure.Services.Notifications.SmsNotificationChannel>();
            services.AddScoped<OpenFindBearings.Infrastructure.Services.Notifications.IExternalNotificationChannel, OpenFindBearings.Infrastructure.Services.Notifications.WeChatNotificationChannel>();
            services.AddHttpClient(OpenFindBearings.Infrastructure.Services.Notifications.SmsNotificationChannel.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
            services.AddHttpClient(OpenFindBearings.Infrastructure.Services.Notifications.WeChatNotificationChannel.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));

        // v1.32.0 积分底座：唯一写入口服务
        services.AddScoped<IPointsService, PointsService>();

        // v2.1.0 成就子系统：事件驱动解锁 + 墙/徽章排查询服务
        services.AddScoped<IAchievementService, AchievementService>();

        // v2.3.0 商城虚拟权益：目录/订单仓储 + 兑换履约服务（扣分与履约同事务）
        // v3.0.0 商品域：商品目录/商品订单/权益持有/货架投影仓储与服务
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductOrderRepository, ProductOrderRepository>();
        services.AddScoped<IUserBenefitRepository, UserBenefitRepository>();
        // v3.3.0 买家收货地址簿
        services.AddScoped<IOfferRepository, OfferRepository>();
        services.AddScoped<OfferProjectionService>();
        services.AddScoped<IMallService, MallService>();

        // v2.10.1 游戏中心（方案 A 进程内插件）：每游戏一条注册，端点按 IGameProvider.Key 路由；
        // 将来拆微服务时整组平移，此列表即"可平移单元"清单
        services.AddScoped<IGameProvider, LinkupGameProvider>();

        // v2.5.0 商家经济：等级重算与最佳商家解析（buff 唯一输入）
        services.AddScoped<IMerchantGradeService, MerchantGradeService>();

            // 轴承统计服务
            services.AddScoped<IBearingViewStatsService, BearingViewStatsService>();

            // 改动说明：新增价格配置提供器，供商品创建与搜索排序处理器消费 Price.* 系统配置项
            // 注册为 Singleton 以启用进程内 5 分钟缓存，内部通过 IServiceScopeFactory 解析 Scoped 仓储
            services.AddSingleton<IPriceConfigProvider, PriceConfigProvider>();

            // ========== 对象存储 ==========
            // 改动说明（v1.5.0）：用户上传（头像/Logo/证照材料）从端点直写本地盘改为走 IObjectStorageService
            // 抽象；生产 Provider=Minio（S3 协议对接 MinIO，ForcePathStyle 为自建 MinIO 必需），
            // 开发默认 LocalFile（写 wwwroot，media 同源直出）。原 IFileService/LocalFileService 死代码删除。
            var storageProvider = configuration["FileStorage:Provider"] ?? "LocalFile";
            switch (storageProvider)
            {
                case "Minio":
                    services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(
                        configuration["FileStorage:AccessKey"] ?? "minioadmin",
                        configuration["FileStorage:SecretKey"] ?? "minioadmin",
                        new Amazon.S3.AmazonS3Config
                        {
                            ServiceURL = configuration["FileStorage:Endpoint"] ?? "http://minio:9000",
                            ForcePathStyle = true,
                            AuthenticationRegion = "us-east-1"
                        }));
                    services.AddScoped<IObjectStorageService, MinioStorage>();
                    break;
                case "LocalFile":
                    services.AddScoped<IObjectStorageService, LocalFileStorage>();
                    break;
                default:
                    throw new NotSupportedException($"不支持的对象存储类型: {storageProvider}");
            }

            // 添加后台任务队列服务
            services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
            services.AddHostedService<QueuedHostedService>();
        // v2.12.0：注销冷静期到期匿名化 Job（每小时扫描，注销满 30 天清 PII）
        services.AddHostedService<UserDeactivationJob>();
        // v2.19.0 有效期制：商家牌级每日巡检（到期续期/降档、在售不足落普通）
        services.AddHostedService<MerchantGradeSweepJob>();

        // v3.0.0 货架投影：业务日 04:00 全量重建 Offers，兜底增量同步遗漏
        services.AddHostedService<OfferProjectionJob>();

            return services;
        }
    }
}
