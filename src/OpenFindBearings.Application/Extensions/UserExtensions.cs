using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Application.Extensions
{
    public static class UserExtensions
    {
        public static UserDto ToDto(this User user, List<string>? roles = null, List<string>? permissions = null)
        {
            return new UserDto
            {
                Id = user.Id,
                AuthUserId = user.AuthUserId,
                Nickname = user.Nickname,
                Avatar = user.Avatar,
                Occupation = user.Occupation,
                CompanyName = user.CompanyName,
                Industry = user.Industry,
                Roles = roles ?? new List<string>(),
                Permissions = permissions ?? new List<string>(),
                FavoriteCount = user.FavoriteCount,
                FollowCount = user.FollowCount,
                CreatedAt = user.CreatedAt,
                LastLoginAt = user.LastLoginAt,
                // 改动说明（v2.12.0）：透传注销标记，中间件据此拦截存量 token 的已注销账户请求
                DeactivatedAt = user.DeactivatedAt,
                // 改动说明（2026-12-14 账号合并）：透传合并标记，中间件据此拦截被吸收空号的存量令牌
                IsMerged = user.IsMerged,
                MergedToUserId = user.MergedToUserId,
                CorrectionCount = 0
            };
        }

        public static FavoriteBearingDto ToDto(this UserBearingFavorite favorite)
        {
            return new FavoriteBearingDto
            {
                Id = favorite.Id,
                CreatedAt = favorite.CreatedAt,
                Bearing = favorite.Bearing?.ToDto() ?? new BearingDto()
            };
        }

        public static FollowedMerchantDto ToDto(this UserMerchantFollow follow)
        {
            return new FollowedMerchantDto
            {
                Id = follow.Id,
                CreatedAt = follow.CreatedAt,
                Merchant = follow.Merchant?.ToPublicDto() ?? new MerchantDto()
            };
        }

        public static BearingHistoryDto ToDto(this UserBearingHistory history)
        {
            return new BearingHistoryDto
            {
                Id = history.Id,
                BearingId = history.BearingId,
                BearingPartNumber = history.Bearing?.PartNumber ?? string.Empty,
                BrandName = history.Bearing?.Brand?.Name,
                ViewedAt = history.ViewedAt,
                ViewCount = history.User?.BearingHistory?.Count(h => h.BearingId == history.BearingId) ?? 1
            };
        }

        public static MerchantHistoryDto ToDto(this UserMerchantHistory history)
        {
            return new MerchantHistoryDto
            {
                Id = history.Id,
                MerchantId = history.MerchantId,
                MerchantName = history.Merchant?.Name ?? string.Empty,
                CompanyName = history.Merchant?.CompanyName,
                ViewedAt = history.ViewedAt,
                ViewCount = history.User?.MerchantHistory?.Count(m => m.MerchantId == history.MerchantId) ?? 1
            };
        }
    }
}
