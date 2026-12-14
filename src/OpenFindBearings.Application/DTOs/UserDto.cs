using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.DTOs
{
    /// <summary>
    /// 用户DTO
    /// 用于展示用户信息
    /// </summary>
    public class UserDto
    {
        /// <summary>
        /// 用户ID
        /// </summary>
        public Guid Id { get; set; }

        /// <summary>
        /// 认证系统用户ID
        /// </summary>
        public string AuthUserId { get; set; } = string.Empty;

        /// <summary>
        /// 用户昵称
        /// </summary>
        public string? Nickname { get; set; }

        /// <summary>
        /// 用户头像
        /// </summary>
        public string? Avatar { get; set; }

        /// <summary>
        /// 用户职业（采购员/销售员/工程师/其他）
        /// </summary>
        public UserOccupation? Occupation { get; init; }

        /// <summary>
        /// 用户身份类型（Guest / Admin / MerchantStaff / Individual），由个人中心按当前上下文推导
        /// </summary>
        public string UserType { get; set; } = string.Empty;

        /// <summary>
        /// 公司名称
        /// </summary>
        public string? CompanyName { get; init; }

        /// <summary>
        /// 所属行业
        /// </summary>
        public string? Industry { get; init; }

        /// <summary>
        /// 拥有的角色
        /// </summary>
        public List<string> Roles { get; set; } = new();

        /// <summary>
        /// 拥有的权限
        /// </summary>
        public List<string> Permissions { get; set; } = new();

        /// <summary>
        /// 收藏数量
        /// </summary>
        /// <summary>默认商户 Id（v1.59.17）：商户 Tab 直达与冷启动优先级使用，未设置为 null</summary>
    public Guid? DefaultMerchantId { get; set; }

    /// <summary>
    /// 我的页快捷卡片（v1.59.33）：null 表示从未设置（前端用默认组合），空数组表示用户清空
    /// </summary>
    public List<string>? MyGridKeys { get; set; }

    public int FavoriteCount { get; set; }

        /// <summary>
        /// 关注数量
        /// </summary>
        public int FollowCount { get; set; }

        /// <summary>
        /// 提交纠错数量
        /// </summary>
        public int CorrectionCount { get; set; }

        /// <summary>
        /// 注册时间
        /// </summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>
        /// 最后登录时间
        /// </summary>
        public DateTime? LastLoginAt { get; set; }

        /// <summary>
        /// 注销时间（v2.12.0）：非空即已注销（软删冷静期），中间件按此拦截请求
        /// </summary>
        public DateTime? DeactivatedAt { get; set; }

        /// <summary>
        /// 账号已并入其他账号（2026-12-14 账号合并）：第三方空号被吸收后置位，
        /// 中间件按此拦截其存量访问令牌；MergedToUserId 指向吸收后的目标业务用户
        /// </summary>
        public bool IsMerged { get; set; }

        /// <summary>
        /// 合并目标业务用户 Id（2026-12-14 账号合并）：IsMerged 为 true 时有效
        /// </summary>
        public Guid? MergedToUserId { get; set; }
    }
}
