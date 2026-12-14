namespace OpenFindBearings.Application.Services
{
    /// <summary>
    /// 账号合并服务：把第三方静默建的「空号」业务数据迁移到手机号账号。
    /// 只在账号被吸收（openid 转移到手机号账号）后调用，迁移范围＝低价值个人数据
    /// （收藏、关注、浏览历史、通知、偏好）＋娱乐与使用数据（积分账户、积分流水、个人成就）。
    /// 主业务数据（寻货、评价、订单）有手机号门控，空号上不可能产生，无需迁移。
    /// </summary>
    public interface IUserAccountMergeService
    {
        /// <summary>
        /// 把来源账号的个人数据迁移到目标账号，冲突项按「保留目标」处理。
        /// </summary>
        /// <param name="fromUserId">被吸收的空号业务用户 ID</param>
        /// <param name="toUserId">接收数据的手机号业务用户 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>迁移的记录数，用于日志与回执</returns>
        Task<int> MergeAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken = default);
    }
}