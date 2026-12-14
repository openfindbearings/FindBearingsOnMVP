using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Users.MergeUserAccounts
{
    /// <summary>
    /// 合并账号命令处理器。
    /// 安全边界：只允许合并「无手机号」的空号，有手机号的账号之间绝不互相合并，
    /// 避免通过绑定第三方身份吞并他人账号。
    /// 改动说明（2026-12-14 可重放补迁）：已合并账号不再整体早退，对同一目标重放时
    /// 继续执行一次幂等补迁，让「合并执行过但漏迁」可以自愈（缘由见 Handle 内注释）。
    /// </summary>
    public class MergeUserAccountsCommandHandler : IRequestHandler<MergeUserAccountsCommand, int>
    {
        private readonly IUserRepository _userRepository;
        private readonly IUserAccountMergeService _mergeService;
        private readonly ILogger<MergeUserAccountsCommandHandler> _logger;

        /// <summary>注入用户仓储、合并服务与日志</summary>
        public MergeUserAccountsCommandHandler(
            IUserRepository userRepository,
            IUserAccountMergeService mergeService,
            ILogger<MergeUserAccountsCommandHandler> logger)
        {
            _userRepository = userRepository;
            _mergeService = mergeService;
            _logger = logger;
        }

        /// <summary>执行合并：校验来源为空号后迁移个人数据并标记已合并；已合并账号按同一目标补迁重放</summary>
        public async Task<int> Handle(MergeUserAccountsCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.FromAuthUserId) || request.ToUserId == Guid.Empty)
            {
                return 0;
            }

            var fromUser = await _userRepository.GetByAuthUserIdAsync(request.FromAuthUserId, cancellationToken);
            if (fromUser == null)
            {
                // 空号从未调用过业务接口时不会存在业务用户，没有数据可迁
                _logger.LogDebug("合并账号: 来源业务用户不存在 AuthUserId={AuthUserId}", request.FromAuthUserId);
                return 0;
            }

            if (fromUser.Id == request.ToUserId)
            {
                _logger.LogDebug("合并账号: 来源与目标为同一账号 From={FromUserId}", fromUser.Id);
                return 0;
            }

            // 改动说明（2026-12-14 可重放补迁）：原实现在此处用「已合并」整体早退，使合并成为
            //   一次性动作。线上实测踩坑：发版期间请求仍打到旧镜像，旧代码只迁基础表、积分三表
            //   没动，而 IsMerged 已置位——重放永远返回 0，漏迁的数据只能靠手写 SQL 补，
            //   SQL 还要跟着这里的逻辑一起腐化。改为对同一目标照常补迁，使合并可自愈。
            //   安全性依据：MergeAsync 每个子步骤天然幂等——迁完来源侧即无残留行
            //   （积分账户源行已删，重放读不到来源账户故不会重复累加；流水与成就同理；
            //   粉丝数按本次删除的重复行数扣减，重放时无行可删即扣 0）。
            //   红线保留：已合并却指向别的账号时拒绝，避免把空号改道到他人名下。
            var isReplay = fromUser.IsMerged;
            if (isReplay && fromUser.MergedToUserId != request.ToUserId)
            {
                _logger.LogWarning("合并账号: 来源已合并至其他账号，拒绝改道 From={FromUserId}, 已指向={ExistingTo}, 请求={Requested}",
                    fromUser.Id, fromUser.MergedToUserId, request.ToUserId);
                return 0;
            }

            // 只允许吸收无手机号空号；有手机号的账号之间合并必须走人工处理
            if (!string.IsNullOrWhiteSpace(fromUser.Mobile))
            {
                _logger.LogWarning("合并账号: 来源账号已绑定手机号，拒绝自动合并 From={FromUserId}", fromUser.Id);
                throw new InvalidOperationException("只能合并未绑定手机号的历史账号");
            }

            var moved = await _mergeService.MergeAsync(fromUser.Id, request.ToUserId, cancellationToken);

            // 补迁路径不再重复写合并标记（已是同一目标），首次合并才置位
            if (!isReplay)
            {
                fromUser.MarkAsMerged(request.ToUserId);
                await _userRepository.UpdateAsync(fromUser, cancellationToken);
            }

            if (isReplay)
            {
                _logger.LogInformation("已合并账号补迁完成: From={FromUserId}, To={ToUserId}, Moved={Moved}",
                    fromUser.Id, request.ToUserId, moved);
            }
            else
            {
                _logger.LogInformation("合并账号完成: From={FromUserId}, To={ToUserId}, Moved={Moved}",
                    fromUser.Id, request.ToUserId, moved);
            }
            return moved;
        }
    }
}