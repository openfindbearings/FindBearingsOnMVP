using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;
using System.Text.Json;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 认证服务客户端实现
    /// 负责与 OpenIddict 认证服务通信
    /// </summary>
    public class IdentityService : IIdentityService
    {
        private readonly HttpClient _httpClient;
        private readonly IStaffInvitationRepository _invitationRepository;
        private readonly IConfiguration _configuration;
        private readonly ILogger<IdentityService> _logger;
        private readonly JsonSerializerOptions _jsonOptions;

        // 改动说明（2026-11-30 B）：/api/users 改为服务间鉴权，缓存 client_credentials 令牌避免每次请求换票
        private string? _serviceToken;
        private DateTimeOffset _serviceTokenExpiresAt = DateTimeOffset.MinValue;
        private readonly SemaphoreSlim _serviceTokenLock = new(1, 1);

        /// <summary>
        /// 服务间调用 Identity 的基础地址（改动说明 2026-11-30）：identity 的 ingress 已对 /api/* 返回 403，
        /// 服务间请求必须走集群内地址（Identity:BaseUrl，生产 http://findbearings-identity:80）；
        /// 未配置时回退 Authentication:Authority，兼容本地调试。
        /// </summary>
        private readonly string _identityBaseUrl;

        /// <summary>
        /// 对外可访问的认证中心地址（发给用户点开的邀请链接用，必须是公网地址，不能是集群内地址）
        /// </summary>
        private readonly string _publicAuthority;

        public IdentityService(
            HttpClient httpClient,
            IStaffInvitationRepository invitationRepository,
            IConfiguration configuration,
            ILogger<IdentityService> logger)
        {
            _httpClient = httpClient;
            _invitationRepository = invitationRepository;
            _configuration = configuration;
            _logger = logger;

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };

            // 改动说明（2026-11-30）：区分"服务间调用地址"与"对外链接地址"——旧 /api/users/* 走集群内 Identity:BaseUrl；
            // 改动说明（新认证服务迁移）：服务间用户接口改为租户级路径 /tenants/{tenantCode}/api/service/users/*，
            // 令牌端点同租户路径；配置的 Identity:BaseUrl 若未带租户路径则自动补齐，公开链接仍使用 Authority。
            _publicAuthority = (_configuration["Authentication:Authority"] ?? "https://localhost:7201").TrimEnd('/');
            var tenantCode = _configuration["Identity:TenantCode"];
            if (string.IsNullOrWhiteSpace(tenantCode))
            {
                const string tenantSegment = "/tenants/";
                var idx = _publicAuthority.IndexOf(tenantSegment, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var rest = _publicAuthority[(idx + tenantSegment.Length)..].Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    tenantCode = rest;
                }
            }
            tenantCode ??= "openfindbearings";
            var configuredBase = _configuration["Identity:BaseUrl"]?.TrimEnd('/');
            var baseUrl = string.IsNullOrWhiteSpace(configuredBase) ? _publicAuthority : configuredBase;
            if (!baseUrl.EndsWith($"/tenants/{tenantCode}", StringComparison.OrdinalIgnoreCase))
                baseUrl = $"{baseUrl}/tenants/{tenantCode}";
            _identityBaseUrl = baseUrl;
        }

        #region 服务间令牌（2026-11-30 B）

        /// <summary>
        /// 获取服务间访问令牌：client_credentials 换 identity:service-users 的短期令牌并缓存。
        /// 未配置 Identity:ClientSecret 时返回 null（调用方按未授权处理）。
        /// </summary>
        private async Task<string?> GetServiceTokenAsync(CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(_serviceToken) && DateTimeOffset.UtcNow < _serviceTokenExpiresAt)
                return _serviceToken;

            await _serviceTokenLock.WaitAsync(cancellationToken);
            try
            {
                if (!string.IsNullOrEmpty(_serviceToken) && DateTimeOffset.UtcNow < _serviceTokenExpiresAt)
                    return _serviceToken;

                var clientId = _configuration["Identity:ClientId"] ?? "business-api-client";
                var clientSecret = _configuration["Identity:ClientSecret"];
                if (string.IsNullOrWhiteSpace(clientSecret))
                {
                    _logger.LogWarning("未配置 Identity:ClientSecret，服务间用户接口调用将被拒绝");
                    return null;
                }

                var authority = _identityBaseUrl;
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{authority}/connect/token")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "client_credentials",
                        ["client_id"] = clientId,
                        ["client_secret"] = clientSecret,
                        ["scope"] = _configuration["Identity:ServiceScope"] ?? "identity:service-users"
                    })
                };

                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("服务间令牌获取失败: HTTP {Status}", (int)response.StatusCode);
                    return null;
                }

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("access_token", out var tokenElement))
                    return null;

                _serviceToken = tokenElement.GetString();
                var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 600;
                // 提前 60 秒过期，避免边界上拿到刚失效的票
                _serviceTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(30, expiresIn - 60));
                return _serviceToken;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "服务间令牌获取异常");
                return null;
            }
            finally
            {
                _serviceTokenLock.Release();
            }
        }

        /// <summary>带服务令牌的 GET 请求</summary>
        private async Task<HttpResponseMessage> GetWithAuthAsync(string url, CancellationToken cancellationToken)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            var token = await GetServiceTokenAsync(cancellationToken);
            if (!string.IsNullOrEmpty(token))
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using (request)
            {
                return await _httpClient.SendAsync(request, cancellationToken);
            }
        }

        #endregion

        #region 用户查询

        public async Task<OidcUserInfo?> GetUserByEmailAsync(string email, CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await GetWithAuthAsync(
                    $"{_identityBaseUrl}/api/service/users/by-email?email={Uri.EscapeDataString(email)}",
                    cancellationToken);

                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                return JsonSerializer.Deserialize<OidcUserInfo>(json, _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取认证用户失败: Email={Email}", email);
                return null;
            }
        }

        public async Task<OidcUserInfo?> GetUserByPhoneAsync(string phone, CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await GetWithAuthAsync(
                    $"{_identityBaseUrl}/api/service/users/by-phone?phone={Uri.EscapeDataString(phone)}",
                    cancellationToken);

                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                return JsonSerializer.Deserialize<OidcUserInfo>(json, _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取认证用户失败: Phone={Phone}", phone);
                return null;
            }
        }

        public async Task<OidcUserInfo?> GetUserByIdAsync(string sub, CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await GetWithAuthAsync(
                    $"{_identityBaseUrl}/api/service/users/{sub}",
                    cancellationToken);

                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                return JsonSerializer.Deserialize<OidcUserInfo>(json, _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取认证用户失败: Sub={Sub}", sub);
                return null;
            }
        }

        #endregion

        #region 邀请管理

        public async Task<Guid> RecordInvitationAsync(
            Guid merchantId,
            string? email,
            string? phone,
            string? role,
            string invitationCode,
            Guid operatorId,
            CancellationToken cancellationToken = default)
        {
            var invitation = new StaffInvitation(
                merchantId, email, phone, role,
                invitationCode,
                operatorId);

            await _invitationRepository.AddAsync(invitation, cancellationToken);
            return invitation.Id;
        }

        public async Task SendEmailInvitationAsync(
            string email,
            string merchantName,
            string invitationCode,
            CancellationToken cancellationToken = default)
        {
            var inviteUrl = $"{_publicAuthority}/register?code={invitationCode}&type=staff";
            _logger.LogInformation("发送邮件邀请: {Email}, 邀请链接: {InviteUrl}", email, inviteUrl);
            await Task.CompletedTask;
        }

        public async Task SendSmsInvitationAsync(
            string phone,
            string merchantName,
            string invitationCode,
            CancellationToken cancellationToken = default)
        {
            var inviteUrl = $"{_publicAuthority}/register?code={invitationCode}&type=staff";
            _logger.LogInformation("发送短信邀请: {Phone}, 邀请链接: {InviteUrl}", phone, inviteUrl);
            await Task.CompletedTask;
        }

        public async Task<InvitationResult> CompleteInvitationAsync(
            string invitationCode,
            string sub,
            CancellationToken cancellationToken = default)
        {
            var invitation = await _invitationRepository.GetByCodeAsync(invitationCode, cancellationToken);

            if (invitation == null)
                return InvitationResult.Failed("邀请码无效");
            if (invitation.IsCompleted)
                return InvitationResult.Failed("邀请已使用");
            if (invitation.IsExpired())
                return InvitationResult.Failed("邀请已过期");

            invitation.Complete(sub);
            await _invitationRepository.UpdateAsync(invitation, cancellationToken);

            return InvitationResult.Success(invitation.MerchantId);
        }

        #endregion

        #region 账户管理

        /// <summary>
        /// 注销认证账户（v2.12.0）：Identity 软删除 + 全设备刷新令牌吊销
        /// </summary>
        public async Task<bool> DeactivateUserAsync(string authUserId, CancellationToken cancellationToken = default)
        {
            return await PostToIdentityAsync("/api/service/users/deactivate", new { subject = authUserId },
                "注销认证账户", authUserId, cancellationToken);
        }

        /// <summary>
        /// 匿名化认证账户（v2.12.0，冷静期满）：清除手机号/邮箱/用户名 PII
        /// </summary>
        public async Task<bool> AnonymizeUserAsync(string authUserId, CancellationToken cancellationToken = default)
        {
            return await PostToIdentityAsync("/api/service/users/anonymize", new { subject = authUserId },
                "匿名化认证账户", authUserId, cancellationToken);
        }

        /// <summary>
        /// 向 Identity 用户 API POST JSON 的通用封装（注销/匿名化共用；失败仅记日志返回 false，
        /// 调用方决定补偿策略——注销链失败会整体回滚，匿名化 Job 下轮重试）
        /// </summary>
        private async Task<bool> PostToIdentityAsync(string path, object body, string action,
            string authUserId, CancellationToken cancellationToken)
        {
            try
            {
                var content = new StringContent(
                    JsonSerializer.Serialize(body, _jsonOptions),
                    System.Text.Encoding.UTF8,
                    "application/json");

                // 改动说明（2026-11-30 B）：/api/users/* 需服务令牌；对其他路径带上无副作用
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    $"{_identityBaseUrl}{path}")
                {
                    Content = content
                };
                var token = await GetServiceTokenAsync(cancellationToken);
                if (!string.IsNullOrEmpty(token))
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                var response = await _httpClient.SendAsync(request, cancellationToken);

                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Action}失败: AuthUserId={AuthUserId}", action, authUserId);
                return false;
            }
        }

        #endregion
    }
}