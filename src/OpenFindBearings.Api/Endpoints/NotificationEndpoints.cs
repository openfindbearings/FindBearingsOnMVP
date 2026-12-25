using MediatR;
using OpenFindBearings.Application.Commands.Notifications.BatchOperations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Commands.Notifications.ClearReadNotifications;
using OpenFindBearings.Application.Commands.Notifications.DeleteNotification;
using OpenFindBearings.Application.Commands.Notifications.MarkAllRead;
using OpenFindBearings.Application.Commands.Notifications.MarkNotificationRead;
using OpenFindBearings.Application.Commands.Users.UpdateUserPreference;
using OpenFindBearings.Application.Queries.Notifications.GetNotifications;
using OpenFindBearings.Application.Queries.Notifications.GetUnreadCount;
using OpenFindBearings.Application.Queries.Users.GetUserPreference;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 站内信端点：消息中心列表、未读数、单条已读、全部已读（均限当前登录用户收件箱）
    /// </summary>
    public static class NotificationEndpoints
    {
        public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/notifications")
                .WithTags("站内信")
                .RequireAuthorization("Authenticated");

            /// <summary>
            /// 收件箱分页列表
            /// </summary>
            group.MapGet("/", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] bool unreadOnly = false,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var query = new GetNotificationsQuery
                {
                    UserId = currentUser.UserId.Value,
                    UnreadOnly = unreadOnly,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(result.Items.ToList(), result.TotalCount, result.Page, result.PageSize, httpContext);
            })
            .WithName("GetNotifications")
            .WithSummary("站内信列表")
            .WithDescription("当前用户收件箱分页列表，支持仅未读筛选");

            /// <summary>
            /// 未读数（TabBar 角标轮询）
            /// </summary>
            group.MapGet("/unread-count", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new GetUnreadCountQuery { UserId = currentUser.UserId.Value });
                return ApiResponseHelper.Ok(new { count }, httpContext: httpContext);
            })
            .WithName("GetUnreadNotificationCount")
            .WithSummary("站内信未读数")
            .WithDescription("当前用户未读通知条数，供角标展示");

            /// <summary>
            /// 标记单条已读
            /// </summary>
            group.MapPost("/{id:guid}/read", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new MarkNotificationReadCommand { Id = id, UserId = currentUser.UserId.Value });
                return ApiResponseHelper.Ok("已标记已读", httpContext);
            })
            .WithName("MarkNotificationRead")
            .WithSummary("标记单条站内信已读")
            .WithDescription("仅能标记本人收件箱内的通知，否则 404");

            /// <summary>
            /// 批量标记通知已读（v2.12.0 列表多选）：收件人本人通知批量置已读，返回成功数
            /// </summary>
            group.MapPost("/batch-read", async (
                BatchIdsRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new BatchMarkReadCommand { Ids = request.Ids, UserId = currentUser.UserId.Value }, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { affected = count }, httpContext: httpContext);
            })
            .WithName("BatchMarkNotificationsRead")
            .WithSummary("批量标记已读");

            /// <summary>
            /// 批量删除通知（v2.12.0 列表多选）：收件人本人通知批量删除，返回成功数
            /// </summary>
            group.MapPost("/batch-delete", async (
                BatchIdsRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var count = await mediator.Send(new BatchDeleteNotificationsCommand { Ids = request.Ids, UserId = currentUser.UserId.Value }, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { affected = count }, httpContext: httpContext);
            })
            .WithName("BatchDeleteNotifications")
            .WithSummary("批量删除通知");

            /// <summary>
            /// 全部标记已读
            /// </summary>
            group.MapPost("/read-all", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var affected = await mediator.Send(new MarkAllNotificationsReadCommand { UserId = currentUser.UserId.Value });
                return ApiResponseHelper.Ok(new { affected }, "已全部标记已读", httpContext);
            })
            .WithName("MarkAllNotificationsRead")
            .WithSummary("全部站内信标记已读")
            .WithDescription("批量将当前用户未读通知置为已读，返回影响条数");

            /// <summary>
            /// 删除单条站内信（v2.12.0 消息中心左滑删除；硬删，仅本人）
            /// </summary>
            group.MapDelete("/{id:guid}", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var deleted = await mediator.Send(new DeleteNotificationCommand { Id = id, UserId = currentUser.UserId.Value });
                return deleted
                    ? ApiResponseHelper.Ok("已删除", httpContext)
                    : ApiResponseHelper.NotFound("消息不存在", httpContext: httpContext);
            })
            .WithName("DeleteNotification")
            .WithSummary("删除单条站内信")
            .WithDescription("硬删本人收件箱内的一条消息，不存在或非本人返回 404");

            /// <summary>
            /// 清空已读站内信（v2.12.0 消息中心"清空已读"；未读保留防误删漏看）
            /// </summary>
            group.MapDelete("/read", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var affected = await mediator.Send(new ClearReadNotificationsCommand { UserId = currentUser.UserId.Value });
                return ApiResponseHelper.Ok(new { affected }, $"已清空 {affected} 条已读消息", httpContext);
            })
            .WithName("ClearReadNotifications")
            .WithSummary("清空已读站内信")
            .WithDescription("批量删除当前用户所有已读消息，未读不受影响，返回删除条数");

            /// <summary>
            /// 读取通知偏好（v1.6.0 通知设置）：渠道开关 + 短信网关就绪标记
            /// </summary>
            group.MapGet("/preferences", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IConfiguration configuration,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var dto = await mediator.Send(new GetUserPreferenceQuery(currentUser.UserId.Value));
                return ApiResponseHelper.Ok(new
                {
                    dto.SmsNotificationEnabled,
                    dto.WeChatNotificationEnabled,
                    dto.EmailNotificationEnabled,
                    // 短信通道是否就绪（未接网关时前端隐藏短信开关，避免"勾了收不到"）
                    smsGatewayReady = (configuration.GetValue<bool?>("Notifications:Sms:Enabled")
                        ?? configuration.GetValue<bool?>("Sms:Enabled")
                        ?? false)
                }, httpContext: httpContext);
            })
            .WithName("GetNotificationPreferences")
            .WithSummary("读取通知偏好")
            .WithDescription("当前用户通知渠道开关 + 短信网关就绪标记");

            /// <summary>
            /// 更新通知偏好（v1.6.0 用户自勾选接收渠道；站内信恒开不在本接口范围）
            /// </summary>
            group.MapPut("/preferences", async (
                UpdateNotificationPreferenceRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new UpdateUserPreferenceCommand
                {
                    UserId = currentUser.UserId.Value,
                    SmsNotificationEnabled = request.SmsNotificationEnabled,
                    WeChatNotificationEnabled = request.WeChatNotificationEnabled,
                    EmailNotificationEnabled = request.EmailNotificationEnabled
                });
                return ApiResponseHelper.Ok("已保存", httpContext);
            })
            .WithName("UpdateNotificationPreferences")
            .WithSummary("更新通知偏好")
            .WithDescription("保存用户勾选的短信/微信/邮件通知渠道开关");
        }
    }


    /// <summary>批量 ID 请求（通知/收藏/关注/历史批量操作共用，v2.12.0 列表多选）</summary>
    public record BatchIdsRequest(List<Guid> Ids);

    /// <summary>更新通知偏好请求体（v1.6.0 通知设置；null=不改）</summary>
    public record UpdateNotificationPreferenceRequest(bool? SmsNotificationEnabled,
        bool? WeChatNotificationEnabled, bool? EmailNotificationEnabled);
}
