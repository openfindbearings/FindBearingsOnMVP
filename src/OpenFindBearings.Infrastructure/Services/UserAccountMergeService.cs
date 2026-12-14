using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Services;
using OpenFindBearings.Infrastructure.Persistence.Data;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 账号合并服务实现：把第三方空号在业务库的个人数据迁移到手机号账号。
    /// 迁移范围＝低价值个人数据（收藏、关注、浏览历史、通知、偏好）＋娱乐与使用数据
    /// （积分账户、积分流水、个人成就）；主业务数据（寻货、评价、订单）有手机号门控，
    /// 空号上不可能产生，无需迁移。
    /// 冲突项统一「保留目标、删除来源」，不覆盖目标已有记录。
    /// 实体只改跟踪状态，不做 SaveChanges，由命令管道的 UnitOfWork 统一提交。
    /// </summary>
    public class UserAccountMergeService : IUserAccountMergeService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<UserAccountMergeService> _logger;

        /// <summary>注入数据库上下文与日志</summary>
        public UserAccountMergeService(ApplicationDbContext context, ILogger<UserAccountMergeService> logger)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>执行个人数据迁移（收藏、关注、浏览历史、通知、偏好、积分与成就），返回迁移的记录数</summary>
        public async Task<int> MergeAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken = default)
        {
            if (fromUserId == toUserId)
            {
                return 0;
            }

            var moved = 0;

            moved += await MergeFavoritesAsync(fromUserId, toUserId, cancellationToken);

            // 改动说明（2026-12-14 账号合并）：关注迁移会删掉与目标重复的来源行，
            // 涉及商家的粉丝数冗余列需同步扣减，避免统计虚高（重启对账才会修正）
            var (followMoved, touchedMerchantIds) = await MergeFollowsAsync(fromUserId, toUserId, cancellationToken);
            moved += followMoved;

            moved += await MergeBearingHistoryAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergeMerchantHistoryAsync(fromUserId, toUserId, cancellationToken);
            moved += await MoveNotificationsAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergePreferenceAsync(fromUserId, toUserId, cancellationToken);

            // 改动说明（2026-12-14 账号合并扩展）：签到与积分属于可继续使用、可炫耀的用户资产，
            // 空号被吸收后一并迁入目标账号，避免用户在空号上攒的连签与积分归零
            moved += await MergePointAccountAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergePointTransactionsAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergeAchievementUnlocksAsync(fromUserId, toUserId, cancellationToken);

            // 改动说明（2026-12-14 账号合并）：重复关注被删后同步修正商家粉丝数
            await AdjustFollowerCountsAsync(touchedMerchantIds, cancellationToken);

            _logger.LogInformation("账号数据迁移完成: From={FromUserId}, To={ToUserId}, Moved={Moved}",
                fromUserId, toUserId, moved);
            return moved;
        }

        /// <summary>
        /// 修正关注迁移涉及的商家粉丝数（2026-12-14 账号合并）。
        /// 只有「目标已关注同一商家、来源行被删除」才会让粉丝数减少，每个商家至多一条来源行，
        /// 故统一按 -1 调整；AdjustFollowerCount 内部做了非负兜底。
        /// 不在此处重新统计，因为本事务内的删除尚未 SaveChanges，查库得到的仍是旧值。
        /// </summary>
        private async Task AdjustFollowerCountsAsync(IReadOnlyCollection<Guid> merchantIds, CancellationToken cancellationToken)
        {
            if (merchantIds.Count == 0)
            {
                return;
            }

            var merchants = await _context.Merchants
                .Where(m => merchantIds.Contains(m.Id))
                .ToListAsync(cancellationToken);

            foreach (var merchant in merchants)
            {
                merchant.AdjustFollowerCount(-1);
            }
        }

        /// <summary>迁移轴承收藏，目标已收藏同一轴承时删除来源记录</summary>
        private async Task<int> MergeFavoritesAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetBearingIds = await _context.UserFavorites.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.BearingId)
                .ToListAsync(cancellationToken);
            var targetSet = targetBearingIds.ToHashSet();

            var sourceItems = await _context.UserFavorites
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.BearingId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>
        /// 迁移商家关注，目标已关注同一商家时删除来源记录。
        /// 改动说明（2026-12-14 账号合并）：返回被删除来源行涉及的商家 Id，
        /// 供调用方同步扣减商家粉丝数冗余列。
        /// </summary>
        private async Task<(int Moved, List<Guid> TouchedMerchants)> MergeFollowsAsync(
            Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetMerchantIds = await _context.UserFollows.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.MerchantId)
                .ToListAsync(cancellationToken);
            var targetSet = targetMerchantIds.ToHashSet();

            var sourceItems = await _context.UserFollows
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            var touched = new List<Guid>();
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.MerchantId))
                {
                    RemoveEntity(item);
                    touched.Add(item.MerchantId);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return (moved, touched);
        }

        /// <summary>迁移轴承浏览历史，目标已浏览同一轴承时删除来源记录</summary>
        private async Task<int> MergeBearingHistoryAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetBearingIds = await _context.UserBearingHistories.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.BearingId)
                .ToListAsync(cancellationToken);
            var targetSet = targetBearingIds.ToHashSet();

            var sourceItems = await _context.UserBearingHistories
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.BearingId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>迁移商家浏览历史，目标已浏览同一商家时删除来源记录</summary>
        private async Task<int> MergeMerchantHistoryAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetMerchantIds = await _context.UserMerchantHistories.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.MerchantId)
                .ToListAsync(cancellationToken);
            var targetSet = targetMerchantIds.ToHashSet();

            var sourceItems = await _context.UserMerchantHistories
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.MerchantId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>站内通知整体改归属，属于用户可继续查看的历史消息</summary>
        private async Task<int> MoveNotificationsAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var items = await _context.Notifications
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            foreach (var item in items)
            {
                SetUserId(item, toUserId);
            }
            return items.Count;
        }

        /// <summary>用户偏好：目标已有则丢弃来源，否则整体改归属</summary>
        private async Task<int> MergePreferenceAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetExists = await _context.UserPreferences.AsNoTracking()
                .AnyAsync(x => x.UserId == toUserId, cancellationToken);
            var source = await _context.UserPreferences
                .FirstOrDefaultAsync(x => x.UserId == fromUserId, cancellationToken);

            if (source == null)
            {
                return 0;
            }

            if (targetExists)
            {
                RemoveEntity(source);
                return 0;
            }

            SetUserId(source, toUserId);
            return 1;
        }

        /// <summary>
        /// 迁移积分账户（2026-12-14 账号合并扩展）。
        /// 目标无账户时整户改归属；两边都有时余额与累计三项相加、
        /// 连续签到取较晚签到者（不叠加连签天数，避免合并当天被算成签了两次）。
        /// 段位按累计获得实时查档位表，合并后自然生效，无需额外处理。
        /// </summary>
        private async Task<int> MergePointAccountAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var source = await _context.PointAccounts
                .FirstOrDefaultAsync(x => x.UserId == fromUserId, cancellationToken);
            if (source == null)
            {
                return 0;
            }

            var target = await _context.PointAccounts
                .FirstOrDefaultAsync(x => x.UserId == toUserId, cancellationToken);
            if (target == null)
            {
                // 目标还没开过户：整户改归属，UserId 唯一索引不冲突
                SetProperty(source, nameof(PointAccount.UserId), toUserId);
                return 1;
            }

            SetProperty(target, nameof(PointAccount.Balance), target.Balance + source.Balance);
            SetProperty(target, nameof(PointAccount.TotalEarned), target.TotalEarned + source.TotalEarned);
            SetProperty(target, nameof(PointAccount.TotalSpent), target.TotalSpent + source.TotalSpent);

            // 连签阶梯按「最近一次签到」判定，取较晚的一边；同一天取目标侧
            if (source.LastCheckinDate.HasValue
                && (!target.LastCheckinDate.HasValue || source.LastCheckinDate > target.LastCheckinDate))
            {
                SetProperty(target, nameof(PointAccount.LastCheckinDate), source.LastCheckinDate);
                SetProperty(target, nameof(PointAccount.ConsecutiveCheckinDays), source.ConsecutiveCheckinDays);
            }

            RemoveEntity(source);
            return 1;
        }

        /// <summary>
        /// 迁移积分流水（2026-12-14 账号合并扩展）。历史流水整体改归属，
        /// 流水键含用户 ID，常规幂等判定不会互撞。
        /// 当日签到行例外：键形如 checkin:{userId:N}:{dateKey}，若原样易主，
        /// 目标账号当天还能再签一次白拿分，故重写为目标键；目标当天已签则删来源行。
        /// </summary>
        private async Task<int> MergePointTransactionsAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var items = await _context.PointTransactions
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);
            if (items.Count == 0)
            {
                return 0;
            }

            var todayKey = BusinessClock.DateKey;
            var sourceCheckinBizId = $"checkin:{fromUserId:N}:{todayKey}";
            var targetCheckinBizId = $"checkin:{toUserId:N}:{todayKey}";
            var targetHasTodayCheckin = await _context.PointTransactions.AsNoTracking()
                .AnyAsync(x => x.BizId == targetCheckinBizId, cancellationToken);

            foreach (var item in items)
            {
                if (item.BizId == sourceCheckinBizId)
                {
                    if (targetHasTodayCheckin)
                    {
                        RemoveEntity(item);
                        continue;
                    }

                    SetProperty(item, nameof(PointTransaction.BizId), targetCheckinBizId);
                    targetHasTodayCheckin = true;
                }

                SetProperty(item, nameof(PointTransaction.UserId), toUserId);
            }

            return items.Count;
        }

        /// <summary>
        /// 迁移个人成就进度（2026-12-14 账号合并）。
        /// 只处理个人轨（Scope=Personal），商户轨归属商家与用户无关。
        /// 改动说明（2026-12-14 补订）：同成就两边都有记录时按计量键语义合并——
        /// 累计型（签到总数/登录天数/纠错数/寻货应答数等）进度相加并封顶到目标值，
        /// 连续/仪表型（连签天数、在售商品数等）取较大值；达到目标值即补解锁。
        /// 原实现一律取 max，会让用户在空号上攒的累计进度凭空缩水。
        /// </summary>
        private async Task<int> MergeAchievementUnlocksAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var sourceItems = await _context.AchievementUnlocks
                .Where(x => x.Scope == AchievementScope.Personal && x.OwnerId == fromUserId)
                .ToListAsync(cancellationToken);
            if (sourceItems.Count == 0)
            {
                return 0;
            }

            var targetMap = await _context.AchievementUnlocks
                .Where(x => x.Scope == AchievementScope.Personal && x.OwnerId == toUserId)
                .ToDictionaryAsync(x => x.AchievementKey, cancellationToken);

            // 取本次可能涉及的成就定义，用于判定计量键类型与封顶值
            var keys = sourceItems.Select(x => x.AchievementKey)
                .Concat(targetMap.Keys)
                .Distinct()
                .ToList();
            var definitions = await _context.AchievementDefinitions.AsNoTracking()
                .Where(d => keys.Contains(d.Key))
                .Select(d => new AchievementMergeRule(d.Key, d.MetricKey, d.ProgressTarget))
                .ToDictionaryAsync(d => d.Key, cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (!targetMap.TryGetValue(item.AchievementKey, out var target))
                {
                    SetProperty(item, nameof(AchievementUnlock.OwnerId), toUserId);
                    targetMap[item.AchievementKey] = item;
                    moved++;

                    // 来源行本身已达标但未写解锁时间时补齐（历史数据容错）
                    TryMarkUnlocked(item, definitions);
                    continue;
                }

                var rule = definitions.TryGetValue(item.AchievementKey, out var r) ? r : null;
                var isCumulative = rule != null && CumulativeAchievementMetricKeys.Contains(rule.MetricKey);

                var mergedProgress = isCumulative
                    ? target.Progress + item.Progress
                    : Math.Max(target.Progress, item.Progress);

                // 封顶到成就目标值，避免进度条出现 12/10；没有定义时保持原值累计
                if (rule != null)
                {
                    mergedProgress = Math.Min(mergedProgress, rule.ProgressTarget);
                }

                if (mergedProgress != target.Progress)
                {
                    SetProperty(target, nameof(AchievementUnlock.Progress), mergedProgress);
                }

                // 解锁时间：来源已解锁则继承，否则合并后达标即补解锁
                if (!target.UnlockedAt.HasValue)
                {
                    var unlockedAt = item.UnlockedAt
                        ?? (rule != null && mergedProgress >= rule.ProgressTarget ? DateTime.UtcNow : (DateTime?)null);
                    if (unlockedAt.HasValue)
                    {
                        SetProperty(target, nameof(AchievementUnlock.UnlockedAt), unlockedAt.Value);
                    }
                }

                RemoveEntity(item);
            }

            return moved;
        }

        /// <summary>
        /// 无冲突迁移的成就行补齐解锁时间：进度已达目标但 UnlockedAt 为空时补写（历史数据容错）。
        /// </summary>
        private void TryMarkUnlocked(AchievementUnlock unlock, IReadOnlyDictionary<string, AchievementMergeRule> definitions)
        {
            if (unlock.UnlockedAt.HasValue)
            {
                return;
            }
            if (definitions.TryGetValue(unlock.AchievementKey, out var rule) && unlock.Progress >= rule.ProgressTarget)
            {
                SetProperty(unlock, nameof(AchievementUnlock.UnlockedAt), DateTime.UtcNow);
            }
        }

        /// <summary>
        /// 累计型计量键：合并时进度应相加。
        /// 其余键（连签天数、在售数量、认证状态、创站序号等）语义是「当前状态/最高水位」，合并取较大值。
        /// </summary>
        private static readonly HashSet<string> CumulativeAchievementMetricKeys = new(StringComparer.Ordinal)
        {
            AchievementMetricKeys.CorrectionAdopted,
            AchievementMetricKeys.CheckinTotal,
            AchievementMetricKeys.LoginTotal,
            AchievementMetricKeys.RegisterTotal,
            AchievementMetricKeys.SourcingSelected,
            AchievementMetricKeys.SourcingPublishTotal,
            AchievementMetricKeys.MerchantSelected,
        };

        /// <summary>成就合并所需的定义信息（避免把整个实体扯进内存）</summary>
        private sealed record AchievementMergeRule(string Key, string MetricKey, int ProgressTarget);

        /// <summary>
        /// 修改实体的 UserId 映射属性。
        /// 实体上的 UserId 为私有 setter，通过 EF 的属性入口赋值，不破坏领域封装。
        /// </summary>
        private void SetUserId(object entity, Guid userId)
        {
            SetProperty(entity, nameof(UserBearingFavorite.UserId), userId);
        }

        /// <summary>
        /// 修改实体任意私有 setter 属性（积分余额、成就进度、流水键等归属字段名各不相同）。
        /// 与 SetUserId 同途径走 EF 属性入口，不触碰领域封装的 setter。
        /// </summary>
        private void SetProperty(object entity, string propertyName, object? value)
        {
            var entry = _context.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                _context.Attach(entity);
                entry = _context.Entry(entity);
            }
            var property = entry.Property(propertyName);
            property.CurrentValue = value;
            property.IsModified = true;
        }

        /// <summary>删除来源记录，离线实体先挂载再删除</summary>
        private void RemoveEntity(object entity)
        {
            var entry = _context.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                _context.Attach(entity);
            }
            _context.Remove(entity);
        }
    }
}