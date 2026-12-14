using MediatR;
using OpenFindBearings.Application.Shared.Interfaces;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Application.Commands.UserData;
using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Commands.Corrections.Commands;
using OpenFindBearings.Application.Commands.Corrections.SubmitMerchantCorrection;
using OpenFindBearings.Application.Commands.Favorites.FavoriteBearing;
using OpenFindBearings.Application.Commands.Favorites.UnfavoriteBearing;
using OpenFindBearings.Application.Commands.Follows.FollowMerchant;
using OpenFindBearings.Application.Commands.Follows.UnfollowMerchant;
using OpenFindBearings.Application.Commands.History.ClearHistory;
using OpenFindBearings.Application.Commands.History.DeleteBearingHistory;
using OpenFindBearings.Application.Commands.History.DeleteMerchantHistory;
using OpenFindBearings.Application.Commands.History.RecordBearingView;
using OpenFindBearings.Application.Commands.History.RecordMerchantView;
using OpenFindBearings.Application.Commands.Feedback.SubmitFeedback;
using OpenFindBearings.Application.Commands.Users.UpdateUserProfile;
using OpenFindBearings.Application.Commands.Users.SetDefaultMerchant;
using OpenFindBearings.Application.Commands.Users.SetMyGridKeys;
using OpenFindBearings.Application.Commands.Users.DeactivateUser;
using OpenFindBearings.Application.Commands.Users.MergeUserAccounts;
using OpenFindBearings.Application.Queries.Corrections.GetCorrectableFields;
using OpenFindBearings.Application.Queries.Corrections.Queries;
using OpenFindBearings.Application.Queries.Favorites.CheckBearingFavorite;
using OpenFindBearings.Application.Queries.Favorites.GetMyFavoriteBearings;
using OpenFindBearings.Application.Queries.Feedback.GetMyFeedbacks;
using OpenFindBearings.Application.Queries.Follows.CheckMerchantFollow;
using OpenFindBearings.Application.Queries.Follows.GetMyFollowedMerchants;
using OpenFindBearings.Application.Queries.History.GetMyMerchantHistory;
using OpenFindBearings.Application.Queries.History.GetMyBearingHistory;
using OpenFindBearings.Application.Queries.Queries;
using OpenFindBearings.Application.Queries.Users.GetUserPermissions;
using OpenFindBearings.Application.Queries.Users.GetUserRoles;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 用户接口（需登录）
    /// </summary>
    public static class UserEndpoints
    {
        public static void MapUserEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/me")
                .WithTags("当前用户接口")
                .RequireAuthorization("Authenticated");

            // ============ 1.1 用户基础 ============

            #region 用户基础
            /// <summary>
            /// 获取当前用户资料
            /// </summary>
            group.MapGet("/profile", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetUserProfileQuery { UserId = currentUser.UserId.Value };
                var result = await mediator.Send(query);

                return result == null
                    ? ApiResponseHelper.NotFound("用户不存在", httpContext)
                    : ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetUserProfile")
            .WithSummary("获取当前用户资料")
            .WithDescription("获取当前登录用户的昵称、头像、地址、职业、公司、行业等信息");

            /// <summary>
            /// 更新当前用户资料
            /// </summary>
            group.MapPut("/profile", async (
                UpdateUserProfileCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var updateCommand = command with { UserId = currentUser.UserId.Value };
                await mediator.Send(updateCommand);

                return ApiResponseHelper.Ok("更新成功", httpContext);
            })
            .WithName("UpdateUserProfile")
            .WithSummary("更新当前用户资料")
            .WithDescription("更新当前登录用户的昵称、头像、地址、职业、公司、行业等信息");

            /// <summary>
            /// 上传当前用户头像图片，返回可访问的相对 URL（由前端/BFF 拼接主机名成绝对地址）。
            /// 改动说明：移动端个人信息页需要真实换头像能力，照商家执照上传范式实现；
            /// 文件名用 UtcNow 时间戳（遵守全项目 UTC 规则，执照端点的 DateTime.Now 为存量不改动）。
            /// 注意：uploads 目录在容器文件系统内，Pod 重启丢失，持久化（PVC/OSS）列入待办。
            /// </summary>
            group.MapPost("/avatar", async (
                IFormFile file,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IObjectStorageService storage,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                if (file == null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请上传文件", httpContext: httpContext);

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                // 改动说明（v1.7.1）：扩展名缺失时按 MIME 推断（RN 客户端 multipart 文件名无扩展名）
                var fileExtension = FileUploadHelper.GetSafeExtension(file);
                if (!allowedExtensions.Contains(fileExtension))
                    return ApiResponseHelper.BadRequest("只支持 JPG、PNG、WEBP 格式", httpContext: httpContext);

                if (file.Length > 2 * 1024 * 1024)
                    return ApiResponseHelper.BadRequest("头像文件不能超过2MB", httpContext: httpContext);

                // 改动说明（v1.5.0）：落盘改走 IObjectStorageService（生产 MinIO / 开发本地盘），key/URL 形态不变
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer);
                var fileName = $"{currentUser.UserId.Value:N}_{DateTime.UtcNow:yyyyMMddHHmmss}{fileExtension}";
                var fileUrl = await storage.UploadAsync(
                    $"uploads/avatars/{fileName}", buffer.ToArray(),
                    FileUploadHelper.ContentTypeFromExtension(fileExtension));
                return ApiResponseHelper.Ok(new { url = fileUrl }, httpContext: httpContext);
            })
            .WithName("UploadUserAvatar")
            .WithSummary("上传用户头像")
            .WithDescription("上传当前用户头像图片（jpg/png/webp，≤2MB），返回相对访问 URL");

            /// <summary>
            /// 获取当前用户角色列表
            /// </summary>
            group.MapGet("/roles", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetUserRolesQuery { UserId = currentUser.UserId.Value };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetMyRoles")
            .WithSummary("获取当前用户角色")
            .WithDescription("获取当前登录用户拥有的所有角色列表");

            /// <summary>
            /// 注销当前账户（v2.12.0）：守卫式注销——唯一管理员的商户拦截、其余成员关系清理、
            /// 待确认邀请作废、通知清空、Identity 禁用吊销；30 天冷静期后匿名化
            /// </summary>
            group.MapPost("/deactivate", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new DeactivateUserCommand
                {
                    UserId = currentUser.UserId.Value,
                    AuthUserId = currentUser.AuthUserId ?? string.Empty,
                    Phone = currentUser.Phone,
                    Email = currentUser.Email
                };
                await mediator.Send(command, httpContext.RequestAborted);

                return ApiResponseHelper.Ok(new { message = "账户已注销" }, httpContext: httpContext);
            })
            .WithName("DeactivateUser")
            .WithSummary("注销当前账户")
            .WithDescription("注销账户：需先转让或删除所任唯一管理员的商户；进入 30 天冷静期，期满数据匿名化");
            /// <summary>
            /// 设置默认商户（v1.59.17）
            /// 决定移动端商户 Tab 直达与冷启动优先进入的商户；只能设置自己为在职成员的商户。
            /// </summary>
            group.MapPut("/default-merchant", async (
                SetDefaultMerchantRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                try
                {
                    await mediator.Send(new SetDefaultMerchantCommand(currentUser.UserId.Value, request.MerchantId));
                    return ApiResponseHelper.Ok(new { defaultMerchantId = request.MerchantId }, httpContext: httpContext);
                }
                catch (InvalidOperationException ex)
                {
                    return ApiResponseHelper.BadRequest(ex.Message, httpContext: httpContext);
                }
            })
            .WithName("SetDefaultMerchant")
            .WithSummary("设置默认商户")
            .WithDescription("只能设置自己为在职成员的商户；结果通过 GET /api/me/profile 的 defaultMerchantId 下发");

            /// <summary>
            /// 保存我的页快捷卡片（v1.59.33）
            /// 最多 7 个功能键，空列表表示清空（我的页只保留「全部功能」）；结果通过 GET /api/me/profile 的 myGridKeys 下发。
            /// </summary>
            group.MapPut("/my-grid-keys", async (
                SetMyGridKeysRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                try
                {
                    var saved = await mediator.Send(new SetMyGridKeysCommand(
                        currentUser.UserId.Value, request.Keys ?? new List<string>()));
                    return ApiResponseHelper.Ok(new { myGridKeys = saved }, httpContext: httpContext);
                }
                catch (InvalidOperationException ex)
                {
                    return ApiResponseHelper.BadRequest(ex.Message, httpContext: httpContext);
                }
            })
            .WithName("SetMyGridKeys")
            .WithSummary("保存我的页快捷卡片")
            .WithDescription("最多 7 个功能键，空列表表示清空；未知功能键由前端过滤，服务端只校验格式与数量");
            #endregion

            #region 隐私同意（v1.0.0 合规留痕）
            /// <summary>
            /// 查询隐私同意状态：当前政策版本、已同意版本与时间；needsConsent=true 表示需要重新弹窗
            /// </summary>
            group.MapGet("/privacy-consent", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IUserRepository users,
                [FromServices] ISystemConfigRepository systemConfigs,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var policyVersion = await systemConfigs.GetValueAsync("Privacy.PolicyVersion", "1.0.0",
                    httpContext.RequestAborted);
                var user = await users.GetByIdAsync(currentUser.UserId.Value, httpContext.RequestAborted);

                return ApiResponseHelper.Ok(new
                {
                    policyVersion,
                    consentedVersion = user?.PrivacyPolicyVersion,
                    consentedAt = user?.PrivacyConsentedAt,
                    needsConsent = user?.PrivacyPolicyVersion != policyVersion
                }, httpContext: httpContext);
            })
            .WithName("GetPrivacyConsent")
            .WithSummary("查询隐私同意状态")
            .WithDescription("返回当前政策版本、已同意版本与时间；needsConsent=true 表示需要重新征得同意");

            /// <summary>
            /// 记录隐私政策同意（PIPL 留痕）：写入版本号与 UTC 时间，重复同意按最新覆盖
            /// </summary>
            group.MapPost("/privacy-consent", async (
                PrivacyConsentRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IUserRepository users,
                [FromServices] IUnitOfWork unitOfWork,
                [FromServices] ISystemConfigRepository systemConfigs,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var user = await users.GetByIdAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                if (user == null)
                    return ApiResponseHelper.NotFound("用户不存在", httpContext);

                // 版本号以服务端当前配置为准，客户端上报仅作参考，避免伪造历史版本
                var policyVersion = await systemConfigs.GetValueAsync("Privacy.PolicyVersion", "1.0.0",
                    httpContext.RequestAborted);
                user.ConsentPrivacy(policyVersion);
                await users.UpdateAsync(user, httpContext.RequestAborted);
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);

                return ApiResponseHelper.Ok(new
                {
                    policyVersion,
                    consentedAt = user.PrivacyConsentedAt
                }, httpContext: httpContext);
            })
            .WithName("ConsentPrivacy")
            .WithSummary("记录隐私政策同意")
            .WithDescription("写入用户已同意的政策版本与 UTC 时间；版本号以服务端配置 Privacy.PolicyVersion 为准");
            #endregion

            #region 应用偏好（v1.0.0：首页模式与推送订阅跨设备同步）
            /// <summary>
            /// 查询应用偏好：首页模式与推送订阅（未设置返回 null，客户端按本地或默认值处理）
            /// </summary>
            group.MapGet("/preferences", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IUserPreferenceRepository preferences,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var pref = await preferences.GetByUserIdAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new
                {
                    homeMode = pref?.HomeMode,
                    pushEnabled = pref?.PushEnabled
                }, httpContext: httpContext);
            })
            .WithName("GetAppPreferences")
            .WithSummary("查询应用偏好")
            .WithDescription("homeMode=normal/simple/smart；pushEnabled=是否接收消息推送；未设置返回 null");

            /// <summary>
            /// 保存应用偏好（首页模式与推送订阅）：只更新传入字段，未登录 401。
            /// </summary>
            group.MapPut("/preferences", async (
                AppPreferencesRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IUserPreferenceRepository preferences,
                [FromServices] IUnitOfWork unitOfWork,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var homeMode = request.HomeMode?.Trim().ToLowerInvariant();
                if (homeMode is not null && homeMode is not ("normal" or "simple" or "smart"))
                    return ApiResponseHelper.BadRequest("首页模式取值不合法", httpContext: httpContext);

                var pref = await preferences.GetByUserIdAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                if (pref == null)
                {
                    pref = new UserPreference(currentUser.UserId.Value);
                    await preferences.AddAsync(pref, httpContext.RequestAborted);
                }
                pref.UpdateAppPreferences(homeMode, request.PushEnabled);
                await preferences.UpdateAsync(pref, httpContext.RequestAborted);
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);

                return ApiResponseHelper.Ok(new
                {
                    homeMode = pref.HomeMode,
                    pushEnabled = pref.PushEnabled
                }, httpContext: httpContext);
            })
            .WithName("SaveAppPreferences")
            .WithSummary("保存应用偏好")
            .WithDescription("homeMode 仅接受 normal/simple/smart；pushEnabled 开关；只更新传入字段");
            #endregion

            #region 我的权益
            /// <summary>
            /// 我的权益（v3.1.0）：已购权益卡列表，1=生效中 / 3=已过期，按 EndAt 惰性判过期。
            /// </summary>
            group.MapGet("/benefits", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] OpenFindBearings.Domain.Repositories.IUserBenefitRepository benefits,
                [FromServices] OpenFindBearings.Domain.Repositories.IProductRepository products,
                [FromQuery] int? status,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var p = page is null or <= 0 ? 1 : page.Value;
                var ps = pageSize is null or <= 0 or > 50 ? 20 : pageSize.Value;
                var (items, total) = await benefits.GetByUserPagedAsync(currentUser.UserId.Value, status, p, ps,
                    httpContext.RequestAborted);

                var nameMap = (await products.GetByIdsAsync(
                        items.Select(b => b.ProductId).Distinct().ToList(), httpContext.RequestAborted))
                    .ToDictionary(x => x.Id, x => x.Name);

                var now = DateTime.UtcNow;
                return ApiResponseHelper.Paged(items.Select(b =>
                {
                    var expired = b.Status == OpenFindBearings.Domain.Enums.UserBenefitStatus.Expired
                        || (b.EndAt.HasValue && b.EndAt.Value <= now);
                    return new
                    {
                        id = b.Id,
                        productId = b.ProductId,
                        name = nameMap.TryGetValue(b.ProductId, out var n) ? n : "权益卡",
                        benefitType = b.BenefitType,
                        targetRef = b.TargetRef,
                        startAt = b.StartAt,
                        endAt = b.EndAt,
                        status = expired ? 3 : (int)b.Status,
                        remainingCount = b.RemainingCount
                    };
                }).ToList(), total, p, ps, httpContext);
            })
            .WithName("GetMyBenefits")
            .WithSummary("我的权益")
            .WithDescription("已购权益卡（置顶卡等），1=生效中 / 3=已过期，到期按 EndAt 惰性判定");

            /// <summary>
            /// 我的页角标汇总（v3.3.0）：生效中权益数。
            /// </summary>
            group.MapGet("/summary", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] OpenFindBearings.Domain.Repositories.IUserBenefitRepository benefits,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var userId = currentUser.UserId.Value;
                var (_, benefitCount) = await benefits.GetByUserPagedAsync(
                    userId, 1, 1, 1, httpContext.RequestAborted);

                return ApiResponseHelper.Ok(new { benefitCount }, httpContext: httpContext);
            })
            .WithName("GetMySummary")
            .WithSummary("我的页角标汇总")
            .WithDescription("benefitCount=生效中权益数");
            #endregion


            // ============ 1.2 轴承收藏 ============

            #region 轴承收藏
            /// <summary>
            /// 获取我的收藏轴承列表
            /// </summary>
            group.MapGet("/favorites/bearings", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetMyFavoriteBearingsQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMyFavoriteBearings")
            .WithSummary("获取收藏列表")
            .WithDescription("分页获取当前用户收藏的轴承列表");

            /// <summary>
            /// 收藏轴承
            /// </summary>
            group.MapPost("/favorites/bearings/{bearingId:guid}", async (
                Guid bearingId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new FavoriteBearingCommand
                {
                    UserId = currentUser.UserId.Value,
                    BearingId = bearingId
                };
                var result = await mediator.Send(command);

                return result
                    ? ApiResponseHelper.Ok("收藏成功", httpContext)
                    : ApiResponseHelper.BadRequest("已收藏过该轴承", httpContext: httpContext);
            })
            .WithName("FavoriteBearing")
            .WithSummary("收藏轴承")
            .WithDescription("收藏指定的轴承");

            /// <summary>
            /// 取消收藏轴承
            /// </summary>
            group.MapDelete("/favorites/bearings/{bearingId:guid}", async (
                Guid bearingId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new UnfavoriteBearingCommand
                {
                    UserId = currentUser.UserId.Value,
                    BearingId = bearingId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("取消收藏成功", httpContext);
            })
            .WithName("UnfavoriteBearing")
            .WithSummary("取消收藏轴承")
            .WithDescription("取消收藏指定的轴承");

            /// <summary>
            /// 检查轴承收藏状态
            /// </summary>
            group.MapGet("/favorites/bearings/{bearingId:guid}/check", async (
                Guid bearingId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new CheckBearingFavoriteQuery
                {
                    UserId = currentUser.UserId.Value,
                    BearingId = bearingId
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Ok(new { isFavorited = result }, httpContext: httpContext);
            })
            .WithName("CheckBearingFavorite")
            .WithSummary("检查收藏状态")
            .WithDescription("检查指定轴承是否已被当前用户收藏");
            #endregion

            // ============ 1.3 商家关注 ============

            #region 商家关注
            /// <summary>
            /// 获取我关注的商家列表
            /// </summary>
            group.MapGet("/follows/merchants", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetMyFollowedMerchantsQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMyFollowedMerchants")
            .WithSummary("获取关注列表")
            .WithDescription("分页获取当前用户关注的商家列表");

            /// <summary>
            /// 关注商家
            /// </summary>
            group.MapPost("/follows/merchants/{merchantId:guid}", async (
                Guid merchantId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new FollowMerchantCommand
                {
                    UserId = currentUser.UserId.Value,
                    MerchantId = merchantId
                };
                var result = await mediator.Send(command);

                return result
                    ? ApiResponseHelper.Ok("关注成功", httpContext)
                    : ApiResponseHelper.BadRequest("已关注过该商家", httpContext: httpContext);
            })
            .WithName("FollowMerchant")
            .WithSummary("关注商家")
            .WithDescription("关注指定的商家");

            /// <summary>
            /// 取消关注商家
            /// </summary>
            group.MapDelete("/follows/merchants/{merchantId:guid}", async (
                Guid merchantId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new UnfollowMerchantCommand
                {
                    UserId = currentUser.UserId.Value,
                    MerchantId = merchantId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("取消关注成功", httpContext);
            })
            .WithName("UnfollowMerchant")
            .WithSummary("取消关注商家")
            .WithDescription("取消关注指定的商家");

            /// <summary>
            /// 检查商家关注状态
            /// </summary>
            group.MapGet("/follows/merchants/{merchantId:guid}/check", async (
                Guid merchantId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new CheckMerchantFollowQuery
                {
                    UserId = currentUser.UserId.Value,
                    MerchantId = merchantId
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Ok(new { isFollowed = result }, httpContext: httpContext);
            })
            .WithName("CheckMerchantFollow")
            .WithSummary("检查关注状态")
            .WithDescription("检查指定商家是否已被当前用户关注");
            #endregion

            // ============ 1.4 浏览历史 ============

            #region 浏览历史
            /// <summary>
            /// 获取轴承浏览历史
            /// </summary>
            group.MapGet("/history/bearings", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetMyBearingHistoryQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMyBearingHistory")
            .WithSummary("获取轴承浏览历史")
            .WithDescription("分页获取当前用户的轴承浏览历史记录");

            /// <summary>
            /// 记录轴承浏览（前端自动调用）
            /// </summary>
            group.MapPost("/history/bearings/{bearingId:guid}", async (
                Guid bearingId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new RecordBearingViewCommand
                {
                    UserId = currentUser.UserId.Value,
                    BearingId = bearingId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok(httpContext: httpContext);
            })
            .WithName("RecordBearingView")
            .WithSummary("记录轴承浏览")
            .WithDescription("记录用户查看轴承的历史（前端自动调用）");

            /// <summary>
            /// 获取商家浏览历史
            /// </summary>
            group.MapGet("/history/merchants", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetMyMerchantHistoryQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMyMerchantHistory")
            .WithSummary("获取商家浏览历史")
            .WithDescription("分页获取当前用户的商家浏览历史记录");

            /// <summary>
            /// 记录商家浏览（前端自动调用）
            /// </summary>
            group.MapPost("/history/merchants/{merchantId:guid}", async (
                Guid merchantId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new RecordMerchantViewCommand
                {
                    UserId = currentUser.UserId.Value,
                    MerchantId = merchantId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok(httpContext: httpContext);
            })
            .WithName("RecordMerchantView")
            .WithSummary("记录商家浏览")
            .WithDescription("记录用户查看商家的历史（前端自动调用）");

            /// <summary>
            /// 删除单条轴承浏览历史（新增路由：历史页逐条删除用，按 userId+bearingId 收敛归属）
            /// </summary>
            group.MapDelete("/history/bearings/{bearingId:guid}", async (
                Guid bearingId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new DeleteBearingHistoryCommand
                {
                    UserId = currentUser.UserId.Value,
                    BearingId = bearingId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("删除成功", httpContext);
            })
            .WithName("DeleteBearingHistory")
            .WithSummary("删除单条轴承浏览历史");

            /// <summary>
            /// 删除单条商家浏览历史（新增路由：历史页逐条删除用，按 userId+merchantId 收敛归属）
            /// </summary>
            group.MapDelete("/history/merchants/{merchantId:guid}", async (
                Guid merchantId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new DeleteMerchantHistoryCommand
                {
                    UserId = currentUser.UserId.Value,
                    MerchantId = merchantId
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("删除成功", httpContext);
            })
            .WithName("DeleteMerchantHistory")
            .WithSummary("删除单条商家浏览历史");

            /// <summary>
            /// 批量取消收藏（v2.12.0 列表多选）：按轴承 ID 集删除当前用户收藏行，返回成功数
            /// </summary>
            group.MapPost("/favorites/bearings/batch-remove", async (
                BatchIdsRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new BatchRemoveFavoritesCommand { BearingIds = request.Ids, UserId = currentUser.UserId.Value }, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { affected = count }, httpContext: httpContext);
            })
            .RequireAuthorization()
            .WithName("BatchRemoveFavoriteBearings")
            .WithSummary("批量取消收藏");

            /// <summary>
            /// 批量取消关注（v2.12.0 列表多选）：按商家 ID 集删除当前用户关注行，返回成功数
            /// </summary>
            group.MapPost("/follows/merchants/batch-remove", async (
                BatchIdsRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new BatchRemoveFollowsCommand { MerchantIds = request.Ids, UserId = currentUser.UserId.Value }, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { affected = count }, httpContext: httpContext);
            })
            .RequireAuthorization()
            .WithName("BatchRemoveFollowedMerchants")
            .WithSummary("批量取消关注");

            /// <summary>
            /// 批量删除浏览历史（v2.12.0 列表多选）：bearingIds/merchantIds 两组各删两张表（归属以 userId+目标Id 收敛）
            /// </summary>
            group.MapPost("/history/batch-delete", async (
                BatchHistoryDeleteRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new BatchDeleteHistoryCommand
                {
                    BearingIds = request.BearingIds ?? new List<Guid>(),
                    MerchantIds = request.MerchantIds ?? new List<Guid>(),
                    UserId = currentUser.UserId.Value
                }, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { affected = count }, httpContext: httpContext);
            })
            .RequireAuthorization()
            .WithName("BatchDeleteHistory")
            .WithSummary("批量删除浏览历史");

            /// <summary>
            /// 清空浏览历史
            /// </summary>
            group.MapDelete("/history/clear", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new ClearHistoryCommand
                {
                    UserId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("历史记录已清空", httpContext);
            })
            .WithName("ClearHistory")
            .WithSummary("清空浏览历史")
            .WithDescription("清空当前用户的所有浏览历史记录");
            #endregion

            // ============ 1.5 纠错功能 ============

            #region 纠错功能
            /// <summary>
            /// 获取我的纠错列表
            /// </summary>
            group.MapGet("/corrections", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetMyCorrectionsQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMyCorrections")
            .WithSummary("获取我的纠错列表")
            .WithDescription("查看当前用户提交的所有纠错记录（包括审核中、已通过、已拒绝）");

            /// <summary>
            /// 可纠错字段清单（v2.14.0）：返回目标实体可纠错字段（键+中文名+当前值），
            /// 供前端纠错表单渲染"选字段→核对当前值→填应改为"的结构化提交
            /// </summary>
            group.MapGet("/corrections/fields/{targetType}/{targetId:guid}", async (
                string targetType,
                Guid targetId,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var result = await mediator.Send(new GetCorrectableFieldsQuery
                {
                    TargetType = targetType,
                    TargetId = targetId
                });
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetCorrectableFields")
            .WithSummary("可纠错字段清单")
            .WithDescription("返回轴承/商家可提交纠错的字段键、中文名与当前值（与审批可应用字段一致）");
            /// <summary>
            /// 提交轴承纠错
            /// </summary>
            group.MapPost("/bearings/{bearingId:guid}/corrections", async (
                Guid bearingId,
                SubmitBearingCorrectionCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var submitCommand = command with
                {
                    BearingId = bearingId,
                    SubmittedBy = currentUser.UserId.Value
                };

                var result = await mediator.Send(submitCommand);
                return ApiResponseHelper.Ok(new { id = result, message = "纠错已提交" }, httpContext: httpContext);
            })
            .WithName("SubmitBearingCorrection")
            .WithSummary("提交轴承纠错")
            .WithDescription("对轴承信息提交纠错请求");

            /// <summary>
            /// 提交商家纠错
            /// </summary>
            group.MapPost("/merchants/{merchantId:guid}/corrections", async (
                Guid merchantId,
                SubmitMerchantCorrectionCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var submitCommand = command with
                {
                    MerchantId = merchantId,
                    SubmittedBy = currentUser.UserId.Value
                };

                var result = await mediator.Send(submitCommand);
                return ApiResponseHelper.Ok(new { id = result, message = "纠错已提交" }, httpContext: httpContext);
            })
            .WithName("SubmitMerchantCorrection")
            .WithSummary("提交商家纠错")
            .WithDescription("对商家信息提交纠错请求");

            // ============ 意见反馈（v2.22.1） ============

            #region 意见反馈

            /// <summary>
            /// 上传反馈附件图片
            /// 先上传拿到相对媒体键，再随反馈一起提交；只允许图片格式，单张不超过 5MB
            /// </summary>
            group.MapPost("/feedback/images", async (
                IFormFile file,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IObjectStorageService storage,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                if (file == null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请上传文件", httpContext: httpContext);

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                var fileExtension = FileUploadHelper.GetSafeExtension(file);
                if (!allowedExtensions.Contains(fileExtension))
                    return ApiResponseHelper.BadRequest("只支持 JPG、PNG、WEBP 格式", httpContext: httpContext);

                if (file.Length > 5 * 1024 * 1024)
                    return ApiResponseHelper.BadRequest("图片大小不能超过 5MB", httpContext: httpContext);

                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer);
                // 改动说明（v2.22.1）：按用户分目录，路径前缀用于提交时校验图片确实来自本端点
                var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}{fileExtension}";
                var fileUrl = await storage.UploadAsync(
                    $"uploads/feedback/{currentUser.UserId.Value:N}/{fileName}", buffer.ToArray(),
                    FileUploadHelper.ContentTypeFromExtension(fileExtension));
                return ApiResponseHelper.Ok(new { url = fileUrl }, httpContext: httpContext);
            })
            .DisableAntiforgery()
            .WithName("UploadFeedbackImage")
            .WithSummary("上传反馈附件图片")
            .WithDescription("上传意见反馈附件（jpg/png/webp，≤5MB），返回相对访问 URL");

            /// <summary>
            /// 提交意见反馈
            /// 分类必选、内容 5 到 1000 字、图片最多 3 张；客户端信息取请求头，避免前端伪造
            /// </summary>
            group.MapPost("/feedback", async (
                SubmitFeedbackCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var submitCommand = command with
                {
                    UserId = currentUser.UserId.Value,
                    ClientInfo = httpContext.Request.Headers.UserAgent.ToString()
                };

                var id = await mediator.Send(submitCommand);
                return ApiResponseHelper.Ok(new { id, message = "感谢反馈，我们会尽快查看" }, httpContext: httpContext);
            })
            .WithName("SubmitFeedback")
            .WithSummary("提交意见反馈")
            .WithDescription("提交功能建议、问题反馈、内容举报或其他意见（每人每日有限额）");

            /// <summary>
            /// 我的意见反馈列表（含处理状态与管理员回复）
            /// </summary>
            group.MapGet("/feedback", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await mediator.Send(new GetMyFeedbacksQuery
                {
                    UserId = currentUser.UserId.Value,
                    Page = page,
                    PageSize = pageSize
                });

                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext);
            })
            .WithName("GetMyFeedbacks")
            .WithSummary("获取我的意见反馈")
            .WithDescription("查看本人提交的反馈及其处理状态与回复");

            #endregion

            /// <summary>
            /// 获取当前用户角色与权限清单（v1.31.0）
            /// </summary>
            group.MapGet("/permissions", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明（v1.31.0）：Admin 后台登录 gate/菜单渲染/30 分钟复核的统一数据源——
                //   角色与权限一律以 API RBAC 表为准（token 角色不可信原则的自助查询出口）
                var roles = await mediator.Send(new GetUserRolesQuery { UserId = currentUser.UserId.Value });
                var permissions = await mediator.Send(new GetUserPermissionsQuery { UserId = currentUser.UserId.Value });
                return ApiResponseHelper.Ok(new { roles, permissions }, httpContext: httpContext);
            })
            .WithName("GetMyPermissions")
            .WithSummary("当前用户角色与权限")
            .WithDescription("返回当前用户平台角色名与权限点清单，供 Admin 后台登录门禁与菜单渲染");

            /// <summary>
            /// 合并第三方空号到当前账号（2026-12-12 账号合并）。
            /// 由 BFF 在 bind-social 返回 mergedAuthUserId 后调用；
            /// 只允许合并无手机号的历史账号。
            /// 改动说明（2026-12-14 可重放补迁）：对「已合并到同一目标」的账号重放本端点会再执行
            /// 一次幂等补迁（用于修复漏迁，无需手写 SQL），moved 即本次实际迁移的行数；
            /// 已合并到其他账号则拒绝、不迁移。
            /// 改动说明（2026-12-14）：来源 sub 由客户端自报无法自证关联，改为仅允许服务内部调用
            /// （校验 X-Internal-Token）。BFF 的 bind-social 在吸收成功后带内部令牌调用，
            /// 客户端拿不到该令牌，也就无法把任意空号的娱乐数据搬进自己账号。
            /// </summary>
            group.MapPost("/merge-account", async (
                MergeAccountRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPointsService points,
                [FromServices] IConfiguration configuration,
                [FromServices] ILoggerFactory loggerFactory,
                HttpContext httpContext) =>
            {
                if (!InternalTokenValidator.IsValid(
                        configuration, httpContext.Request.Headers["X-Internal-Token"].FirstOrDefault()))
                {
                    return ApiResponseHelper.Forbidden("仅允许服务内部调用", httpContext);
                }

                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var moved = await mediator.Send(new MergeUserAccountsCommand(
                    currentUser.UserId.Value, request.FromAuthUserId ?? string.Empty));

                // 改动说明（2026-12-14 账号合并）：积分账户合并后累计积分可能跨档，
                //   合并链路不走 Grant 结算，这里补一次升档礼。
                // 改动说明（2026-12-14 可重放补迁）：去掉原来的 moved > 0 条件——升档礼只随
                //   积分账户合并产生，而账户合并可能计入 moved=1 之外的组合（如首次合并已迁完、
                //   重放返回 0 却仍需结算），改为无条件调用。EnsureLevelUpBonusesAsync 读不到
                //   账户即返回、levelup:{userId}:{lv} 幂等键终身一次，重复调用零副作用。
                try
                {
                    await points.EnsureLevelUpBonusesAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                }
                catch (Exception ex)
                {
                    loggerFactory.CreateLogger("MergeAccount")
                        .LogWarning(ex, "合并后升档礼结算失败 UserId={UserId}", currentUser.UserId.Value);
                }

                return ApiResponseHelper.Ok(new { moved }, httpContext: httpContext);
            })
            .WithName("MergeUserAccount")
            .WithSummary("合并第三方空号到当前账号")
            .WithDescription("迁移收藏、关注、浏览历史、通知、偏好与积分资产；只允许合并未绑定手机号的历史账号；仅服务内部调用；对同一目标可重放补迁");
            #endregion
        }
    }


    /// <summary>批量删除历史请求（轴承/商家两组目标 ID，v2.12.0 列表多选）</summary>
    public record BatchHistoryDeleteRequest(List<Guid>? BearingIds, List<Guid>? MerchantIds);

    /// <summary>设置默认商户请求体（v1.59.17）：仅需商户 Id，用户身份取自令牌</summary>
    public record SetDefaultMerchantRequest(Guid MerchantId);

/// <summary>保存我的页快捷卡片请求（v1.59.33）；null 视同空列表</summary>
    public record SetMyGridKeysRequest(List<string>? Keys);

/// <summary>
/// 隐私同意请求：PolicyVersion 仅作参考，服务端以 Privacy.PolicyVersion 配置为准
/// </summary>
public record PrivacyConsentRequest(string? PolicyVersion);

/// <summary>应用偏好请求体（首页模式与推送订阅，只更新传入字段）</summary>
public record AppPreferencesRequest(string? HomeMode, bool? PushEnabled);

/// <summary>合并账号请求体（2026-12-12）：来源为空号的认证中心 sub</summary>
public record MergeAccountRequest(string? FromAuthUserId);
}
