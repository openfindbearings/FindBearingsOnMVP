# API 端点说明文档

**版本：** v1.59.43
**日期：** 2026-12-14
**上一版：** v1.59.42
**状态：** 与代码同步

> v1.59.43 变更（账号合并可重放，端点数量不变）：`POST /api/me/merge-account` 对「已合并到同一目标」的账号不再直接返回 0，而是继续执行一次幂等补迁并返回本次实际迁移行数，用于自愈「合并执行过但漏迁」的数据；已合并到其他账号仍拒绝（不改道）。合并后的升档礼结算改为无条件调用。

> v1.59.42 变更（账号合并安全闭环，端点数量不变）：
> 1. **`POST /api/me/merge-account` 改为仅服务内部调用**：必须携带 `X-Internal-Token`（`Internal:ApiToken(s)`），且仍需当前用户令牌；无内部令牌返回 403「仅允许服务内部调用」。来源 `fromAuthUserId` 无手机号才允许迁移，重复调用幂等返回 `moved=0`。
> 2. **被合并账号拦截**：`UserContextMiddleware` 发现业务用户 `IsMerged=true` 时返回 401 `ACCOUNT_MERGED`（访问令牌为自包含 JWT、无法在认证中心吊销，靠此拦截兜住 10 分钟存活期）；写完 401 立即终止管道，不再继续执行后续中间件与端点。
> 3. **合并资产口径**：积分账户余额/累计账面相加、当日签到键去重、累计型成就进度相加并封顶、重复关注删来源时同步扣减商家粉丝数；合并后补发段位升档礼。
> 4. **注册序号统计**排除 `IsMerged` 账号。
> 5. 说明：本版代码来自上游账号合并链路（Identity 账号体系设计 v1.1.3）。

> v1.59.40 变更（意见反馈关闭原因，端点数量不变）：`POST /api/admin/feedbacks/{id}/status` 请求体新增可选 `reason`；`status=Closed` 时 `reason` 必填（1–500 字），服务端把关闭原因复用回复字段写入并站内信通知提交人、状态置 `Closed`；其余状态仅分诊流转、忽略 `reason`。上一版 v1.59.39 预览体验计划保持不变。

> v1.59.18 变更（默认商户，+1 端点）：`Users` 偏好在 `UserPreferences` 新增可空 `DefaultMerchantId`（迁移 `AddDefaultMerchantPreference`）；新增 `PUT /api/me/default-merchant`，仅允许把「自己为在职成员」的商户设为默认，否则 400；`GET /api/me/profile` 的 `defaultMerchantId` 下发当前默认。

> v1.59.18 变更（商城商品详情，+1 端点）：新增匿名端点 `GET /api/mall/items/{id}`，返回商家 x 商品维度单品详情（商家摘要、型号/品牌描述、商家实拍图、价格/库存/起订量）；可见口径与货源流一致（审核通过 + 出售中 + 商家有效且已认证），否则 404。

> v1.59.18 变更（分享素材，+2 端点）：
> 1. **新增分享素材端点**（匿名）：`GET /api/share/qr` 与 `GET /api/share/poster`。二维码只编码 H5 落地页链接；海报由后端合成 1080x1440 PNG，含平台主图/商家 Logo、名称、认证标识、在售与粉丝数、二维码，不放价格与商家清单。
> 2. **海报落对象存储缓存**：键 `uploads/share/posters/{type}/{id}-{source}.png`，命中直接返回；`IObjectStorageService` 新增 `DownloadAsync` 以直接读缓存，避免经 HTTP 回环访问媒体服务。
> 3. **新增配置 `Share:H5BaseUrl`**：服务端生成落地页链接的 H5 站点地址。
> 4. **容器中文字体**：API 镜像安装 `fonts-noto-cjk`（SIL OFL 1.1），海报绘制使用 SkiaSharp。
> v1.59.15 变更（商户/品牌拼音检索键，无新端点）：
> 1. **新增拼音检索键**：`Merchants` 与 `Brands` 各新增三列可空字段 `SearchPinyin`（全拼）/ `SearchInitials`（首字母）/ `SearchPinyinFuzzy`（模糊归一全拼，zh→z、ch→c、sh→s、ang→an、eng→en、ing→in），写入时预计算并存库，查询只做字符串匹配。三列由同一生成器 `PinyinSearchText` 维护，商户名称/公司名、品牌名变更时自动重算。
> 2. **入驻发现搜索支持拼音**：`GET /api/merchant/claimable?keyword=` 在原有中文子串之外，额外匹配全拼、首字母与模糊拼音（如 `lyzc`、`luoyang`、`luoyan` 均可命中「洛阳轴承集团…」）；`GET /api/admin/merchants` 的 `keyword` 同口径生效。
> 3. **品牌 DTO 透出检索键**：`BrandDto` 新增 `searchPinyin` / `searchInitials` / `searchPinyinFuzzy`，供移动端品牌 Tab 在内存过滤时使用拼音匹配。
> 4. **迁移 `AddSearchPinyinKeys`**：只加六列（Merchants 与 Brands 各三列），不含数据 SQL；历史行由启动种子幂等回填。
> 说明：开源侧同批次的文档编号也为 v1.59.15（拼音检索），扩展版因已有同号内容（粉丝数修复）顺延为 v1.59.18 合并记录。
> v1.59.15 变更（商家粉丝数修复与禁止自关注，无新端点）：> 1. **商家粉丝数恢复真实值**：关注与取关（含批量取消关注）在写入/删除 `UserMerchantFollows` 的同一事务内调整 `Merchants.FollowerCount`；`MerchantDto.FollowerCount` 与商家详情、Admin 商家列表、移动端店铺页同源。原实现只写连接表、从不更新该列，粉丝数恒为 0。
> 2. **数据迁移 `BackfillMerchantFollowerCount`**：按 `UserMerchantFollows` 一次性重算既有商家的 `FollowerCount`，无关注记录的残留值清零。
> 3. **禁止关注自己的商户**：`POST /api/me/follows/merchants/{merchantId}` 对「当前用户是该商户在职成员」直接返回 400「不能关注自己的商户」，避免刷高自家粉丝数与污染「我关注的商家」。商家详情 `MerchantDetailDto.IsMerchantMember` 供前端隐藏关注入口。
> v1.59.14 变更（品牌与类型档案，无新端点）：
> 1. **品牌与类型补档案字段**：`Brands` 新增 `Description`（简介）/ `FoundedYear`（成立年份）/ `ParentCompany`（母公司）/ `Website`（官网）/ `Advantages`（优势产品）/ `SuffixNotes`（型号后缀说明）/ `MainApplications`（主要应用）；`BearingTypes` 新增 `EnglishName`（英文名）/ `StructureFeatures`（结构特征）/ `LoadCharacteristics`（承载特性）/ `TypicalPrefixes`（常用前置代号）/ `MainApplications`（主要应用）/ `IsSeparable`（是否可分离）/ `ImageUrl`（结构图）。全部可空、人工维护，不影响既有数据与 ETL。
> 2. **品牌与类型端点同步收发新字段**：`GET /api/brands`、`GET /api/brands/{id}`、`GET /api/bearing-types`、`GET /api/bearing-types/{id}` 下发；`POST` / `PUT` 接收，未传即保持原值。
> 3. **型号详情携带档案对象**：`GET /api/bearings/{id}` 与 `GET /api/bearings/by-code/{code}` 的 `BearingDetailDto` 新增 `brandProfile` / `typeProfile`（字段同上），供详情页折叠卡展示；任一为空时前端不渲染对应卡片。
> 4. **迁移 `AddBrandProfileAndBearingTypeDetails`**：加列 + 对已有品牌与类型按 `Code` 回填档案，仅在档案字段为空时写入，不覆盖人工内容。
> 5. **版本号说明**：开源侧同一批品牌与类型档案文档编号为 v1.59.13，本仓因先发布「库存导入只录资料」占用 v1.59.13，合并后统一以 v1.59.14 为准，两版内容已完整并入。
> v1.59.13 （库存导入改为“只录资料、不自动上架”）：
> 1. **人工导入新建一律落「仓库中」**：`POST /api/sync/merchantbearings/batch` 在 `DataSource=Manual/FileImport` 且关联不存在时调用 `MoveToWarehouse()`（审核位 None + 销售态已下架），商城不可见，需商家在商品管理页提交审核并上架；爬虫链路（Internet）行为不变。
> 2. **更新不再触碰销售态与审核态**：人工导入仅更新价格/库存/起订量/备注与 `numericPrice`，不再调用 `PutOnShelf/TakeOffShelf`；命中 `ReviewStatus=Approved`（在售/已下架/补货中）的关联直接跳过并回报 `skipped`，批量调价与上下架走商品管理批量操作。
> 3. **空值不覆盖**：`Price/Stock/MinOrder` 为空时保留原有值，备注不再被硬写；人工导入更新后 `DataSourceType` 标记为人工来源，阻止后续爬虫覆盖。
> 4. **按「型号+品牌」精确定位**：`BrandCode` 非空时改查「型号（忽略大小写）+ 品牌编码或名称」，避免同型号多品牌串号；未匹配时按行回报“型号与品牌未匹配到平台型号库”。
> 5. **性能与容量**：关联查询改为单条 `GetByMerchantAndBearingAsync`（原为 `ExistsAsync` + 商家全量商品拉取）；`POST /api/inventory/import` 单次上限 1000 行，`IsOnSale` 仅保留字段兼容且恒为 false，返回体新增 `created/updated/skipped/skippedReasons`。
> v1.59.12 变更（商品批量维护，+1 端点）：
> 1. **新增 `POST /api/merchant/bearings/batch`**（商户成员鉴权，`X-Merchant-Id` 上下文）：请求体 `{ action, ids, percent?, restockEta? }`，`action` 取 `onshelf` / `offshelf` / `restock` / `pricePercent` / `delete`，单次最多 100 件；逐件判定后返回 `{ succeeded, skipped, results[] }`（每项 `id` / `success` / `message` / `oldPriceDescription` / `newPriceDescription`），不因个别失败回滚整批。
> 2. **批量改价按百分比**（`pricePercent`，`percent` 取值 -80～200）：只改带货币单位（`¥`/`￥`/`元`/`块`）的数字或纯数字文本，`电议`/`面议`/纯文字跳过并回报原因；改动幅度默认保留两位小数并去掉多余零，数值价 `numericPrice` 同步重算，已通过审核的商品重新送审。
> 3. **修复单条编辑不重算数值价**：`PUT /api/merchant/bearings/{id}` 在价格文本变化时同步更新 `numericPrice`，价格排序与价格区间筛选恢复生效。
> 4. **清理陈旧条目**：删除文档中已不存在的 `GET /api/merchant/inventory/import-context` 行。
> v1.59.11 变更（扩展版：移动端库存导入下线 + 批量导入加固）：
> 1. **删除 `GET /api/merchant/inventory/import-context`**：移动端不再提供文件库存导入（对齐千牛/抖店等主流电商，批量文件导入只放 PC 后台），BFF 也不再直连 Sync，该判权端点无调用方。
> 2. **`POST /api/sync/merchantbearings/batch` 支持 `merchantId`**：请求项新增可选 `MerchantId`，有值时按商家主键精确定位（后台代导入），否则沿用 `MerchantName` 模糊匹配（爬虫链路行为不变），杜绝同名近似商家导错店。
> 3. **品牌校验放宽**：`BrandCode` 由"仅比编码"改为"编码或品牌名称任一匹配（忽略大小写）"，导入表的「品牌」列填中文名不再成片报「品牌不匹配」。
> 4. **逐行失败原因回传**：`BatchResult.Items` 中的失败项由 Sync 映射为「第 N 行: 原因」返回给 Admin 导入页。
> v1.59.10 变更（管理端商家认证筛选修正，无新端点）：
> 1. **`GET /api/admin/merchants` 的 `verifiedOnly` 改为双向过滤**：`true` 仅已认证、`false` 仅未认证、不传不过滤。原实现只在 `true` 时生效，传 `false` 等于不过滤，导致 Admin「未认证」页签混入已认证商家。
> 2. **影响面**：`MerchantSearchParams.VerifiedOnly` 由三态语义（true/不过滤）补全为三态过滤，公开搜索接口 `GET /api/merchants/search` 传 `false` 同样收窄为未认证，与参数名语义一致。
> v1.59.9 变更（健康检查去跨服务依赖，端点集合不变）：
> 1. **移除 `external_api` 检查**：`/health` 不再探测 Identity `/health`。跨服务依赖挂在 API 探针上会把 Identity 的抖动放大成 API 重启——检查卡住时 `/health` 迟迟不返回，探针超时后 liveness 直接杀进程，形成"Identity 重启 → API 反复重启"的连锁。Identity 可用性由它自己的探针暴露。
> 2. **探针分层不再全打 `/health`**：`startupProbe` 与 `livenessProbe` 改指 `/health/live`（只判进程存活，不跑任何检查项），只有 `readinessProbe` 打 `/health`（含数据库等完整检查），并把 `timeoutSeconds` 放宽到 10、`failureThreshold` 放宽到 6。`/health`、`/healthz`、`/health/live`、`/health/ready` 四个端点本身不变。
> 3. **口径**：健康检查只负责本进程与本地依赖（数据库/内存/磁盘），跨服务状态交给各自的探针与监控，不进聚合健康检查。
> v1.59.8 变更（互联网来源联系方式回归公开口径，无新端点）：
> 1. **手机号不再脱敏**：`GET /api/merchants/{id}` 与 `GET /api/bearings/{id}/merchants` 对互联网来源商家（`DataSource.SourceType=Internet`）原样下发手机号，与固话、联系人、邮箱、地址一致；前端可直接一键拨号。原 `ContactMasker`（手机 `138****1234`）随之下线删除。
> 2. **口径依据**：只有商家自管并上架的商品才走寻货与商城，其余互联网数据本就是公开抓取信息；号码带星既无法拨打、也与"如实公布"矛盾。
> 3. **边界不变**：认证商家与其他未认证商家仍不下发联系方式，号码只在寻货撮合达成后互给。
> v1.59.7 变更（寻货单管理权代办，无新端点）：
> 1. **管理权口径放宽**：商户名义单的取消（`POST /api/sourcing/demands/{id}/cancel`）、转公开（`.../publish-public`）、选定应答（`.../select`）、批量删除（`POST /api/sourcing/demands/batch-delete`）由"仅经办人本人"放宽为"经办人本人 或 该单发布商户的在职管理员"；代办判定统一走 `DemandAccessGuard`，要求请求头 `X-Merchant-Id` 恰为发布商户，个人名义单不适用。修复经办人离职/停用后单据无人可管（删不掉、转不了公开、选不了应答）的死单问题。
> 2. **`GET /api/sourcing/merchant/demands` 新增 `canManage`**：`isMine` 仍表示"当前用户是经办人"（用于展示"由我发布"），新增 `canManage` 由服务端计算"经办人或本店在职管理员"，前端据此出/藏管理按钮。店铺单的可见范围不变（本店在职成员全部可见）。
> 3. **寻货置顶仍限本人**：`POST /api/mall/redeem` 的需求置顶卡属于个人积分权益（`PublisherUserId` 判定不变），不做商户管理员代办。
> v1.59.6 变更（互联网数据如实公布 + 搜索结果分流，无新端点）：
> 1. **`GET /api/merchants/{id}` 互联网来源商家下发联系方式**：`MerchantDto`/`MerchantDetailDto` 新增 `isInternetSource`（`DataSource.SourceType=Internet`）；非成员查看互联网来源商家时 `contact` 不再为 null——固话原样、**手机号脱敏**（`138****1234`）、联系人/邮箱/地址原样。认证商家与其他未认证商家仍不下发（号码在寻货撮合达成后互给）。
> 2. **`GET /api/bearings/search` 新增 `verifiedMerchantCount`**：当前页按型号批量统计"认证商家有货"家数，口径与 `SourcingMatcher` 一致（商品公域可见 + 商家已认证 + `Status=Active` + `IsActive`，按商家去重）。前端据 0/非 0 决定展示「寻货」入口还是仅标注互联网数据。
> 3. **`GET /api/bearings/{id}/merchants` 补 `isInternetSource` 与 `contactPhone`**：互联网来源行给出脱敏手机（无手机回退固话原样），认证/其他商家 `contactPhone` 恒 null。
> 4. **口径**：只有商家自己在商品管理里维护并上架的商品才走寻货与商城；互联网来源数据只作公开信息展示，不参与邀请、不进商城。
> v1.59.5 变更（意见反馈，+6 端点）：
> 1. **用户侧三端点**（`/api/me/feedback`，`Authenticated`）：`POST /images`（multipart，jpg/png/webp、单张 ≤5MB，落 `uploads/feedback/{userId}/`）、`POST /feedback`（分类 + 内容 5–1000 字 + 图片 ≤3 张 + 联系方式选填，按 `Business.FeedbackDailyLimit` 每日限频）、`GET /feedback`（本人反馈分页，含状态与回复）。
> 2. **管理侧三端点**（`/api/admin/feedbacks`）：`GET`（`feedback.view`，状态/分类/关键词筛选，提交人手机号脱敏）、`POST /{id}/reply`（`feedback.edit`，回复并置为已处理 + 站内信）、`POST /{id}/status`（`feedback.edit`，仅分诊流转）。
> 3. **迁移 `AddUserFeedbacks`**：新建 `UserFeedbacks` 表（`ImageUrls` 为 `text[]`），补插权限键 `feedback.view`/`feedback.edit` 与配置 `Business.FeedbackDailyLimit=5`。
> 4. **口径**：只收集与一次性回复，不做工单内对话；已回复的反馈不可退回待处理。

> v1.59.4 变更（商家商品实拍图，+3 端点）：
> 1. **新增商家商品图三端点**（`/api/merchant/bearings/{id:guid}/images`，商户成员鉴权）：
>    - `POST`（multipart，字段名 `file`）：追加一张实拍图，最多 3 张、单张 ≤5MB、JPG/PNG/WEBP，写入 `uploads/merchant-bearings/{merchantBearingId}/{时间戳}.{ext}`；
>    - `DELETE ?url=`：按地址删除列表中的图（不删对象存储文件）；
>    - `PUT /images/order`（body `{ "urls": [...] }`）：重排，首项即首图，集合必须与现有图片完全一致。
>    三者返回 `{ imageUrls: [...] }`；商品 `ReviewStatus=Approved` 时改图/删图/换首图会自动 `SubmitForApproval`（重新送审，通过前商城不可见）。
> 2. **DTO 扩展**：`MerchantBearingDto` 新增 `merchantImageUrls`、`coverImageUrl`（商家首图优先，无商家图回退轴承 3D/2D 主图）；`BearingMerchantDto`（型号在售商家列表）新增 `coverImageUrl`（仅商家自有图，无图不返回）；后台 `PendingMerchantBearingDto` 新增 `merchantImageUrls` 供审核看图。
> 3. **口径**：商家图只属于该商家的这件商品，不写入 `Bearing.Image2DUrl/Image3DUrl`，与型号主图互不覆盖。

> v1.59.3 变更（图片维护收口，+1 端点）：
> 1. **新增 `POST /api/admin/bearings/{id:guid}/images`**（`bearing.edit`，multipart）：运营直接上传/替换/清空轴承 3D、2D 主图（单张 ≤5MB，JPG/PNG/WEBP），写入 `uploads/bearings/{bearingId}/{slot}_{时间戳}.{ext}` 并标记 `DataSource=Manual`，互联网同步不再覆盖。图片纠错（UGC）不开放——型号主图属平台资产，商家实拍图后续由商品资料维护，两者互不覆盖。
> 2. **修复重量纠错静默清空**：`ApproveCorrectionCommandHandler` 的 `weight` 分支在解析失败时保留原值（与尺寸分支的 `?? 旧值` 兜底同口径）。

> v1.59.2 变更（审查收口，无新端点）：
> 1. **`GET /api/mall/feed` 移除 `verifiedOnly` 参数**：认证过滤固定生效（口径不可由客户端绕过）；`GET /api/bearings/{id}/merchants` 的 `BearingMerchantDto` 新增 `invitable`（认证 + 生效 + 未软删）。
> 2. **邀请校验补生效条件**：`POST /api/sourcing/demands` 邀请收件人逐家校验增加 `Status=Active`（停用商家点名报错），单次收件人上限 50 家。
> 3. **匹配侧补未软删**：`SourcingMatcher` 的商家条件增加 `IsActive`，软删商家不再被匹配与通知。
> 4. **线索收敛**：`POST .../respond` 仅在首次应答与撤销后复活时记录线索；`GET /api/admin/bearing-leads` 的 `keyword` 改按小写去重键匹配（修大小写敏感）。

> v1.59.1 变更（商城货源口径收敛，无新端点）：
> 1. **`GET /api/mall/feed` 认证过滤**：只出认证商家的出售中商品，未认证与互联网来源数据不再进商城瀑布流，只在型号详情"参考在售"段出现。
> 2. **补商家维度过滤（缺陷修复）**：原实现只过滤商品，未认证商家、爬虫商家（创建即 `Pending`）乃至已停用/已关店商家的商品都会出现在商城；现要求商家 `Status=Active` 且未停用。
> 3. 不变：商品侧条件（未删 + 审核通过 + 出售中）、排序、分页、响应结构与匿名访问均不变。

> v1.59.0 变更（型号线索 + 邀请放宽，+3 端点）：
> 1. **新增管理端点**：`GET /api/admin/bearing-leads`（`bearing.view`）、`POST /api/admin/bearing-leads/{id:guid}/ignore`、`POST /api/admin/bearing-leads/{id:guid}/restore`（`bearing.edit`），承载"型号库未收录型号"的线索列表与忽略/恢复。
> 2. **线索记录**：`POST /api/sourcing/demands` 与 `POST /api/sourcing/demands/{id:guid}/respond` 在"未关联 `bearingId` 且型号库无同型号"时累积 `BearingLead`（原子 upsert，失败只记日志，不影响主流程）。
> 3. **邀请口径放宽**：邀请收件人不再与"该型号在售匹配集"取交集，改为逐家校验「已认证 + 启用 + 非发布人在职商户」，非法项一次性点名报错；勾选为空仍按全部匹配解析，空勾选且无匹配才 400。

> v1.58.1 变更（有效期制审计修复，无新端点）：
> 1. **回执计分时刻固化**：`SourcingResponse.CountedAt`（迁移 `AddSourcingCountedAt`，存量已计分行按 `FeedbackAt` 幂等回填）；本有效期成交统计按 `CountedAt`，重复提交回执不再把旧成交刷进新周期。
> 2. **管理列表在售状态**：`GET /api/admin/merchants` 的 `MerchantDto` 新增 `onSaleCount`/`onSaleMin`（实时公域可见在售件数与阈值），Admin 牌级页据此判定"在售达标/不足"，不再以牌级反推。
> 3. **退款口径**：积分退款只回冲余额与累计消耗，不计入 `TotalEarned`、不触发商家金上供与个人段位升档礼。
> 4. **扣分幂等键隔离**：`PointsService.DebitAsync` 落库键加 `u:{userId}:` 前缀、`MerchantPointsService.SpendAsync` 加 `m:{merchantId}:` 前缀。
> 5. **商家福利**：普通档不再有任何成员加成（签到/应答额度/纠错加成仅铜牌及以上），`/api/points/merchant-buff` 提示文案同步。
> 6. **牌级到期提醒**：`MerchantGradeSweepJob` 在到期前 7 天发 `merchant_grade` 站内信给全部在职成员。
> 7. **集体任务结算**：`MerchantTaskSettlementJob` 注册为后台服务，任务奖励（成员积分 + 商家金）恢复自动发放。
> 8. **认证升档礼修复**：`Merchant.Verify()` 不再直接写铜牌，认证后由重算补档，普通→铜牌升档礼正常发放。
>
> v1.58.0 变更（商家牌级改 180 天有效期制）：
> 1. **枚举换名**：`MerchantGrade.Registered` → `Ordinary`（值仍为 1，无数据库变更），显示名统一为普通/铜牌/银牌/金牌。
> 2. **有效期**：`Merchant` 新增 `GradePeriodStartAt`/`GradePeriodEndAt`（迁移 `AddMerchantGradePeriod`，存量已定级商家幂等回填一期）；升级或续期即重发一期，到期按本期成交续期或降档，零成交降至铜牌。
> 3. **定级口径**：`MerchantGradeService.ComputeGrade(verified, onSaleCount, periodDealCount)`；在售按实时、成交按本期统计，两条都必达；在售连续不足超过保级期直接降普通，不等期末。
> 4. **接口字段**：`GET /api/points/merchant-grade` 以 `periodDays`/`requiredDeals`/`periodStartAt`/`periodEndAt`/`downgradeTo` 取代 `windowDays`；`MerchantDto`（管理端列表）新增 `gradePeriodStartAt`/`gradePeriodEndAt`/`gradeGraceUntil`。
> 5. **新增公开规则端点**：`GET /api/points/merchant-grade/rules`（匿名），返回一期天数、保级天数、在售门槛、成交阈值与四档说明，供规则页实时渲染。
> 6. **新增每日巡检**：`MerchantGradeSweepJob`（每日 03:00 UTC+8）结算到期续/降档、在售不足降级与到期前 7 天提醒。
>
> v1.57.3 变更（自交易封堵，无表结构变更）：
> 1. **匹配排除集合扩大**：`SourcingMatcher` 由"排除单个发布商户"改为"排除发布人在职的全部商户 + 商户名义发布的商户"，个人名义发布与一人多商户不再把自家店铺纳入匹配、通知与邀请候选。
> 2. **应答守卫**：`POST /api/sourcing/demands/{id}/respond` 拒绝"发布人本人应答"、"应答商户就是发布商户"、"发布人是应答商户在职成员"三种自交易，即使知道 demand id 也不行。
> 3. **邀请提示精确化**：勾选里含自家店铺时返回"不能邀请自己所在的商户"，该型号只有自己在售时返回"当前没有可邀请的在售认证商家（自己的店铺不能邀请），请改为公开"。
> 4. **转公开补发同口径**：`publish-public` 的差集补发同样排除发布人全部在职商户，不给自己发通知。
>
> v1.57.2 变更（术语统一，无接口/字段/枚举值变更）：寻货发布方式文案由「公开招标 / 邀标」统一为「公开 / 邀请」，并清理"招投标、开标撤标"等类比措辞——本平台不是招投标系统。
> 1. 枚举 `SourcingVisibility` 仍为 `Public=0` / `Invited=1`，端点、请求体、响应字段与权限均不变。
> 2. 文档与代码注释同步改词；历史版本归档保留原文，不改写。
> 3. 详情见文末"本版增量"。
>
> v1.57.1 变更（寻货可见性/回执/会话的收口修复，均为向后兼容）：
> 1. **回执幂等**：同一响应重复提交（含"谈成"→"没谈成"改判）不再被自身已计分行判为重复而误撤销；计分状态翻转即触发商家卡级重算。
> 2. **回执原因回传**：`myFeedback` 新增 `note`（未计分原因，反刷留痕），需求方可看到"为什么没算"。
> 3. **会话只读口径**：改用 `IsOpen`（含 `ExpiryAt` 过期），过期未惰性过期的单据不能再发消息；开聊要求商户为本单受邀或已应答（发布方同权），杜绝幽灵会话。
> 4. **未读计数**：改为数据库聚合计数，去掉"只取前 200 个会话"的截断。
> 5. **在售商家行**：`GET /api/bearings/{id}/merchants` 补 `grade`/`gradeDisplay`（认证与卡级并列）。
> 6. **敏感字段留痕**：`GET /api/admin/sourcing/demands/{id}` 每次下发发布人手机号时写审计（`ViewPublisherContact` / `SourcingDemand`），审计失败不影响返回。
> 7. **僵尸清理**：金库已退出定级，摘除商城结算/自动确认后的空转重算。
>
> v1.57.0 变更（卡级重构 + 撮合成交链 + T1 会话 + 电话单向 + 管理侧复核）：
> 1. **卡级重构**：`MerchantGrade` 单调重排（Registered=1/Bronze=2/Silver=3/Gold=4，迁移 `AddMerchantCardTiers`）；
>    `GET /api/points/merchant-grade` 改口径——入参判定去掉金库，新增 `dealCount`/`windowDays`/`onSaleMin`/`silverDealMin`/`goldDealMin`/`nextTier`；`/api/points/merchant-buff` 的等级名与提示文案同步。
> 2. **成交回执**：新增 `POST /api/sourcing/responses/{id}/feedback`（需求方回填洽谈结果；"谈成"计入商家卡级并触发重算）。
> 3. **T1 会话**：新增 `GET /api/sourcing/conversations`、`/conversations/unread-count`、`GET|POST /api/sourcing/conversations/{demandId}/{merchantId}/messages`、`POST .../read`（绑定"寻货单 × 商户"，单据结束后只读）。
> 4. **电话单向**：寻货详情删除 `publisherContact`（商家任何情况下拿不到需求方号码），新增 `contactUnlockedAt`/`selectedResponseId`/`canFeedback`/`myFeedback`；选定文案改"解锁商家联系方式"。
> 5. **管理侧**：新增 `GET /api/admin/sourcing/feedbacks`（`sourcing.view`）、`POST /api/admin/sourcing/feedbacks/{responseId}/revoke` 与 `POST /api/admin/merchants/{id}/grade`（均 `merchant.grade.manage`，权限键由迁移 `AddGradeManagePermission` 补插并授权 Admin/Operator）。


---

## v1.59.26（2026-11-30）：服务间 Identity 地址与命令校验恢复

**服务间调用改走集群内地址（部署阻断修复）**：Identity 的 ingress 已对 `/api/*` 返回 403，
而 `IdentityService` 原先用 `Authentication:Authority`（公网）拼 `/api/users/*` 与 `/connect/token`，
发布后注册、邀请/添加商家成员、注销账号会全部失败。新增配置 `Identity:BaseUrl`
（生产 `http://findbearings-identity:80`），服务间请求优先用它，未配置才回退 `Authentication:Authority`；
发给用户点开的邀请链接仍使用公网 `Authentication:Authority`。

**命令校验恢复执行**：`ValidationBehavior` 与 `UnitOfWorkBehavior` 同样是
`where TRequest : IRequest<TResponse>` 约束，MediatR 14 下对 void 命令整体跳过。
两条约束一并放宽为 `notnull` 后，删除/修改轴承、更新系统配置的 FluentValidation 规则真正生效：
非法限流值（0）、非法布尔（maybe）、非法精度（ZZ）返回 400 并带字段原因，合法值正常保存。

**发布前置**：Identity 的手机号归一 + 唯一索引迁移要求线上无重复手机号（含裸号与 +86 并存），
部署顺序与回滚口径见 `FindBearings.Infra/runbooks/2026-11-30-发布单-Identity鉴权与API写入修复.md`。

## v1.59.25（2026-11-30）：工作单元行为约束修复（无返回命令此前不落库）

**问题**：`UnitOfWorkBehavior` 的泛型约束为 `where TRequest : IRequest<TResponse>`。MediatR 14 中无返回值的 `IRequest` 命令不实现 `IRequest<Unit>`，导致该管道行为对这类命令**整体不注册**——
命令处理器执行成功、接口返回 200，但 `SaveChanges` 从未调用，更新/删除/审核全部落到"内存里改了、数据库没改"。

**表现**：轴承软删除后仍为 `IsActive=true`、彻底删除报"请先软删除"；编辑描述/商家信息保存后不生效；其他返回 `void` 的命令同理。
返回值的命令（如 `CreateBearingCommand` 返回 `Guid`）不受影响，所以问题长期被掩盖。

**修复**：约束放宽为 `where TRequest : notnull`（与 MediatR 的 `IPipelineBehavior` 接口一致），所有命令重新进入事务与 SaveChanges。

**验证**：软删 → `UPDATE "Bearings" SET "IsActive"=false` 且表内为 false；恢复 → true；改描述 → 新值；彻底删除 → 行删除。

## 变更记录
| v1.39.0 | 2026-09-26 | 权限目录重排端点侧改键（端点数量不变 167）：品牌端点组 bearing.*→brand.view/create/edit/delete、类型端点组→type.*、points rules→points.manage、按-auth 角色读/assign/移除与 provision→user.assign（Admin 专属防提权）、批量角色映射→user.view；键目录全表见 04-用户角色权限设计 v1.7.0 |

| 版本 | 日期 | 变更说明 |
|------|------|----------|
| v1.59.38 | 2026-12-07 | **商家回复评价 + 应用偏好进库 + 成员管理（+5 端点）**：① 评价回复——`TradeReviews` 新增 `MerchantReply`（varchar 200）/`MerchantRepliedAt`（迁移 `AddReviewMerchantReply`），新增 `POST /api/merchant/reviews/{id}/reply`（评价所属商户在职成员，一评一回复可覆盖，回复后站内信通知评价人 `review_reply`）；公开评价/我的评价/管理端三种 DTO 均下发回复字段。② 新评价通知——评价发布后向商户管理员发 `review_received` 站内信（匿名评价不暴露身份）。③ 应用偏好进库——`UserPreferences` 新增可空 `HomeMode`（normal/simple/smart）与 `PushEnabled`（迁移 `AddUserAppPreferences`），新增 `GET/PUT /api/me/preferences`（非法取值 400，只更新传入字段）。④ 成员管理——新增 `GET /api/admin/merchants/{id}/members`（成员与用户信息，`merchant.verify`），恢复 `POST /api/admin/merchants/{id}/members` 兜底指定。⑤ 修复种子 SQL 引用已删列导致每次启动种子失败、新配置键不补全的问题。
| v1.59.37 | 2026-12-07 | **隐私同意留痕（+2 端点，合规）**：`Users` 新增 `PrivacyPolicyVersion`（varchar 20）与 `PrivacyConsentedAt`（timestamptz），迁移 `AddUserPrivacyConsent`；新增 `GET /api/me/privacy-consent`（返回当前政策版本、已同意版本与时间、needsConsent）与 `POST /api/me/privacy-consent`（写入同意版本与 UTC 时间，版本以服务端 `Privacy.PolicyVersion` 配置为准）；`GET /api/mobile/config` 增 `privacyPolicyVersion` 字段；配置键 `Privacy.PolicyVersion=1.0.0`；顺带删除无消费的 `RateLimit.Premium.RequestsPerMinute` 种子键 |
| v1.59.36 | 2026-12-07 | **僵尸端点清理（删除 13 个无消费端点，无新增）**：删除 `GET /api/login-methods`、`GET /api/bearings/by-code/{partNumber}`、`GET /api/me/corrections/{id:guid}`、`PUT /api/merchant/bearings/{id:guid}/price-visibility`；删除 Admin 面 `POST /api/admin/merchants/{id:guid}/members`、`GET /api/admin/corrections/pending`、`GET /api/admin/corrections/{id:guid}`、`POST /api/admin/cache/refresh-rate-limit`、`GET/PUT /api/admin/roles/{id:guid}`、`GET /api/admin/permissions/{id:guid}`、`GET /api/admin/users/{userId:guid}/roles`、`GET /api/admin/users/{userId:guid}/permissions`。删除依据：开源与闭源前端均无调用方；`GET /api/mall/offers/{id}`（货架详情）与敏感词写端点保留（闭源管理界面消费） |
| v1.59.35 | 2026-12-07 | **信息撮合入口划界（无新增端点）**：`GET /api/me/summary` 返回值移除 `pendingShipCount`（服务权益无物流，字段恒 0），删除 `IProductOrderRepository.CountByUserAsync` 死方法；`GET /api/mall/orders` 口径明确为「我的兑换记录」（展示于我的权益页兑换记录分栏）；`/api/mall/orders` 响应不再含物流字段（BFF 侧同步删除 `ShipStatus` / `ShipTracking` / `ShippedAt` / `ReceivedAt`） |
| v1.59.33 | 2026-12-03 | **我的页快捷卡片自定义**：`UserPreferences` 新增可空 `MyGridKeys`（JSON 字符串数组，迁移 `AddUserPreferenceMyGridKeys`）；新增 `PUT /api/me/my-grid-keys`（最多 7 个功能键，空数组表示清空，服务端只校验格式与数量、未知 key 由前端过滤），`GET /api/me/profile` 增 `myGridKeys`（null=从未设置，前端用默认组合） |
| v1.59.32 | 2026-12-02 | **评价系统修复批次**（端点路径不变，行为与字段收紧）：提交评价必须"谈成"（`SourcingDealOutcome.Confirmed` 且 `FeedbackAt` 非空不再够用），窗口锚点改为 `SourcingResponse.ConfirmedAt`（首次谈成，重复提交回执不续期）；L1 高危命中先写 `ReviewViolations` 再返回 400，违规累计达 `Review.ViolationScoreThreshold`（默认 3 次/`ViolationSuspendDays` 天）暂停评价能力；`Review.Enabled=false` 时评价列表/评分/待评价/我的评价统一返回空；举报处理结果新增站内信通知；`TradeReviewDto` 增 `reviewerUserId`、删无消费的 `partNumber`，公开列表实名评价下发脱敏昵称（首字 + **）；`MerchantDetailDto` 增 `pendingReviewCount`；`MobileConfigDto` 增 `reviewEnabled`/`reviewAllowAnonymous`；敏感词导入按全部词条（含停用）去重、单条保存校验级别/分类/备注长度、正则匹配超时转待审、词库加载超 5000 条截断告警；迁移 `AddReviewViolationsAndConfirmedAt`（`SourcingResponses.ConfirmedAt` + `ReviewViolations` 表 + 评价正文列放宽 2000） |：新增商家评价、举报与敏感词词库三类能力。用户侧 5 个端点（提交评价、商家评价列表、我的待评价、我提交的评价、举报评价），管理端 7 个（评价列表/处置、举报队列/处理、词库分页/新增/更新）。内容安全：高危词直接拒绝不入库、中低危转待审、`manual` 模式全审、联系方式与站外导流自动脱敏；评分只聚合已发布，不足 `Review.MinCountForAverage` 不下发平均分。`MerchantDetailDto` 增 `ratingAverage`/`ratingCount`/`topTags`，`BearingMerchantDto` 增 `ratingAverage`/`ratingCount`。新增权限点 `review.manage`、7 个 `Review.*` 配置键、迁移 `AddTradeReviews`（三表） |
| v1.59.30 | 2026-12-01 | **系统配置分组重划分**（契约不变，仅 `Group` 取值变化）：原 `Business` 组混装 22 项、横跨反馈/礼品/商家牌级/寻货回执/引流分成/时区六主题，按业务域拆为 `Sourcing`（寻货配额 + 成交回执反刷，6 项）、`Merchant`（卡级/升档礼/保级/金牌金库，11 项）、`Points`（trickle 上供 + 挂礼结算上限，6 项）、`System`（业务日界偏移 + 意见反馈日限，与限流/可信度合并为 8 项）；`Business` 组不再存在。迁移 `20261201100000_RegroupSystemConfigs` 改写存量行，种子 `SeedData.Config.cs` 同步（`EnsureConfigKeysAsync` 只补缺失键、不覆盖存量 Group，故必须由迁移改写）。`GET /api/admin/config` 的 `groupFilter` 参数语义不变 |
| v1.59.29 | 2026-11-30 | **两处运行期缺陷**：① `GET /api/bearings/by-code/{partNumber}` 恒 404——处理器用 `ToDto() as BearingDetailDto` 取详情，但 `ToDto` 只构造基类 `BearingDto`，派生类转换恒失败，改为直接构造 `BearingDetailDto`；② 缺参/类型不符由框架抛 `BadHttpRequestException`，原落 500「服务器内部错误」，改为 400「请求参数错误」并透出缺失参数名 |
| v1.59.28 | 2026-11-30 | **端到端回归修复（无新增端点）**：① 商户联系方式落库错位（ContactInfo 第 4 位是 qq，5 处位置传参致 Email←地址、Address 丢失），改命名参数并附存量回填 SQL；② 认领（claim）入驻无法审核——提交时置 Pending 走统一审核，撤回恢复 Active 回公海；③ 分页参数 `int page/pageSize` 改可空，缺参不再 500（claimable/gift-orders/feed/my-orders/会话/Admin 寻货）；④ `bool onlyOpen` 同改可空 |
| v1.59.27 | 2026-11-30 | **后台账号开通口径调整**：新增系统配置 `Admin.InitialPasswordSuffix`（默认 `@123456`，分组 Admin），初始密码=用户名小写+后缀由 Admin 生成；Identity 建号/重置请求新增 `mustChangePassword`；删除 Identity `reset-to-default` 端点；API 侧无端点增删 |
| v1.59.24 | 2026-11-29 | **运行期缺陷修复（无新增端点）**：权限判定补 RolePermissions 预加载、401/403 回带 message、越权改 403、价格按 PriceVisibility 对匿名隐藏、商家详情 isFollowed 落值、仓储分页钳制、ICommand 事务化、证照上传补管理员校验、login-methods 返回 Identity 绝对地址、后台 Job 取消处理 |
| v1.59.23 | 2026-11-27 | 新增 `GET /api/achievements/merchant-wall?merchantId=`（商家维度全目录+本店进度，仅本店在职成员；商家勋章页 N/M 与未解锁项数据源）；`/api/merchants/{id}/achievements` 说明补「仅已解锁」。顺带清掉 `merchant_verified` 的重复称号（认证只由 IsVerified 表达） |
| v1.59.12 | 2026-11-06 | **商品批量维护（+1 端点）**：新增 `POST /api/merchant/bearings/batch`（上架/下架/补货/按百分比改价/删除，单次 ≤100 件，逐件返回成功或跳过原因）；批量改价只处理可解析为价格的文本（带 `¥`/`￥`/`元`/`块` 或纯数字），`电议`/`面议` 跳过；修复 `PUT /api/merchant/bearings/{id}` 改价后数值价不重算；删除已下线端点与外部导入流程的陈旧描述 |
| v1.59.11 | 2026-11-05 | **扩展版：移动端库存导入下线 + 批量导入加固**：删除 `GET /api/merchant/inventory/import-context`（移动端不再提供文件库存导入，批量导入只在 PC 后台），商家端点 24→23；`POST /api/sync/merchantbearings/batch` 支持可选 `merchantId` 精确定位商家；品牌校验改为编码或名称任一匹配；失败项按「第 N 行: 原因」逐行回传 |
| v1.59.10 | 2026-11-04 | **管理端商家认证筛选修正（无新端点）**：`GET /api/admin/merchants` 的 `verifiedOnly` 改双向过滤（`true` 仅已认证、`false` 仅未认证、不传不限）；原实现只在 `true` 时过滤，`false` 等于不过滤，导致 Admin「未认证」页签混入已认证商家 |
| v1.59.9 | 2026-11-04 | **健康检查去跨服务依赖（无新端点）**：`/health` 移除探测 Identity 的 `external_api`（该检查卡住会让 API 探针超时并被 liveness 杀进程，形成重启连锁）；探针分层为 startup/liveness→`/health/live`、readiness→`/health`，端点集合不变 |
| v1.59.8 | 2026-11-03 | **互联网来源联系方式回归公开口径（无新端点）**：`MerchantDetailDto.contact` 与 `BearingMerchantDto.contactPhone` 对互联网来源商家原样下发手机号（不再 `138****1234` 脱敏），前端可一键拨号；删除 `ContactMasker`。认证/其他商家仍不下发 |
| v1.59.6 | 2026-10-30 | **互联网数据如实公布 + 搜索结果分流（无新端点）**：`MerchantDto`/`MerchantDetailDto` 加 `isInternetSource`，互联网来源商家向非成员下发脱敏联系方式（固话原样、手机 `138****1234`）；`BearingDto` 加 `verifiedMerchantCount`（口径同 `SourcingMatcher`），搜索结果据此决定是否提供「寻货」入口；`BearingMerchantDto` 加 `isInternetSource`/`contactPhone`。不新增端点、无迁移 |
| v1.59.5 | 2026-10-29 | **意见反馈（+6 端点）**：用户侧 `POST /api/me/feedback/images`、`POST /api/me/feedback`、`GET /api/me/feedback`（24→27）；管理侧 `GET /api/admin/feedbacks`（`feedback.view`）、`POST .../reply`、`POST .../status`（`feedback.edit`，75→78）。新增 `UserFeedbacks` 表（迁移 `AddUserFeedbacks`，`ImageUrls` 为 `text[]`）、权限键 `feedback.view`/`feedback.edit`、配置 `Business.FeedbackDailyLimit=5`；回复后发 `feedback_replied` 站内信，已回复不可退回待处理。端点总数 +6 |
| v1.59.3 | 2026-10-27 | **图片维护收口（+1 端点）**：① 新增 `POST /api/admin/bearings/{id:guid}/images`（`bearing.edit`，multipart，`image3D`/`image2D` 可空 + `clearImage3D`/`clearImage2D`，单张 ≤5MB、JPG/PNG/WEBP），运营直接维护型号主图并标记 `DataSource=Manual`；② 图片 UGC 纠错不开放，纠错体系仍只处理文本字段；③ 修复重量纠错解析失败静默清空（改为保留原值）。后台管理端点组 75→76 |
| v1.59.2 | 2026-10-25 | **审查收口（无新端点）**：① `GET /api/mall/feed` 移除 `verifiedOnly`，认证过滤固定生效；② `GET /api/bearings/{id:guid}/merchants` 的 `BearingMerchantDto` 新增 `invitable`（认证 + 生效 + 未软删）；③ 邀请校验补 `Status=Active` 与单次收件人上限 50；④ `SourcingMatcher` 补 `IsActive`（软删商家不再被匹配/通知）；⑤ 应答线索只在新建与复活时记录；⑥ 线索 `keyword` 改按小写去重键匹配 |
| v1.59.1 | 2026-10-25 | **商城货源口径收敛**：`GET /api/mall/feed` 补商家维度过滤（`Status=Active` 且未停用）——原实现只过滤商品，未认证商家、爬虫商家（创建即 `Pending`）、已停用/关店商家的商品都会进商城；现商城只出可联系、可报价的认证商家出售中货源，未认证与互联网来源数据只在型号详情"参考在售"段出现。无新端点 |
| v1.59.0 | 2026-10-25 | **型号线索 + 邀请放宽**：新增 `GET /api/admin/bearing-leads`、`POST /api/admin/bearing-leads/{id}/ignore`、`POST /api/admin/bearing-leads/{id}/restore`（型号库未收录型号的线索三态管理）；发布/应答在未关联 `bearingId` 且型号库无同型号时原子 upsert `BearingLead`（迁移 `AddBearingPartNumberLeads`）；邀请收件人不再与在售匹配集取交集，改逐家校验认证/启用/非自家并点名报错。后台管理端点组 72→75 |
| v1.58.1 | 2026-10-20 | **有效期制审计修复（无新端点）**：① `SourcingResponse` 加 `CountedAt`（迁移 `AddSourcingCountedAt`，存量计分行按 `FeedbackAt` 幂等回填），本有效期成交统计按此口径；② `GET /api/admin/merchants` 的 `MerchantDto` 加 `onSaleCount`/`onSaleMin`（管理端实时在售件数与阈值）；③ 积分退款走独立入账（不计 `TotalEarned`、不触发商家金上供与段位升档礼）；④ 扣分幂等键加 `u:{userId}:`/`m:{merchantId}:` 命名空间；⑤ 普通档无成员加成（签到/应答额度/纠错加成仅铜牌及以上）；⑥ `MerchantGradeSweepJob` 到期前 7 天发 `merchant_grade` 站内信；⑦ `MerchantTaskSettlementJob` 注册为后台服务；⑧ `Merchant.Verify()` 不再直接写铜牌，认证后由重算补档，普通→铜牌升档礼修复。端点数量不变 |
| v1.58.0 | 2026-10-20 | **商家牌级改有效期制**：`MerchantGrade.Registered` 换名 `Ordinary`（值仍 1）；`Merchant` 加 `GradePeriodStartAt`/`GradePeriodEndAt`（迁移 `AddMerchantGradePeriod`，存量已定级商户幂等回填一期）；`MerchantGradeService` 改按本期成交定级并在升级/续期时重发一期，到期按本期成交留档、零成交降至铜牌，在售连续不足超过保级期直接降普通；`GET /api/points/merchant-grade` 的 `windowDays` 拆为 `periodDays`，新增 `requiredDeals`/`periodStartAt`/`periodEndAt`/`downgradeTo`；新增匿名 `GET /api/points/merchant-grade/rules`；`MerchantDto` 增 `gradePeriodStartAt`/`gradePeriodEndAt`/`gradeGraceUntil`；新增每日巡检 `MerchantGradeSweepJob`。端点数量 +1 |
| v1.57.3 | 2026-10-20 | **自交易封堵（无表结构变更）**：① `SourcingMatcher` 排除集合由"单个发布商户"扩为"发布人在职的全部商户 + 商户名义发布的商户"；② `POST /api/sourcing/demands/{id:guid}/respond` 新增三条守卫——发布人本人、发布商户本身、发布人是应答商户在职成员，一律拒绝；③ 邀请无候选人/勾选无效的错误文案区分"自家店铺不能邀请"与"均非在售认证商家"；④ `publish-public` 差集补发同口径排除，不给自己发通知。端点数量不变 |
| v1.57.2 | 2026-10-20 | **寻货术语统一（无契约变更）**：发布方式文案「公开招标 / 邀标」→「公开 / 邀请」，删除"招投标、开标前撤标"等类比表述（平台不是招投标系统）。`SourcingVisibility` 枚举值、端点路径、请求/响应字段、权限键均不变；仅文档与注释措辞调整，不影响已对接客户端 |
| v1.57.1 | 2026-10-20 | **寻货收口修复（向后兼容）**：① 回执幂等——配对去重查询排除当前响应自身，重复提交"谈成"不再被自己那条已计分行判为重复而把 `counted` 翻成 false；计分状态发生翻转（含谈成→没谈成）同样触发商家卡级重算。② `myFeedback` 增 `note`（未计分原因，反刷留痕），供需求方看到"为什么没算"。③ 会话只读改用 `IsOpen`（含 `ExpiryAt` 过期），开聊要求该商户为本单受邀或已应答（商户名义发布方成员同权），杜绝幽灵会话。④ 会话总未读改数据库聚合计数，去掉"只取前 200 个会话"的硬截断。⑤ `GET /api/bearings/{id:guid}/merchants` 补 `grade`/`gradeDisplay`（认证徽章与卡级彩牌并列）。⑥ `GET /api/admin/sourcing/demands/{id:guid}` 每次下发发布人手机号写审计 `ViewPublisherContact`（审计失败只记警告）。⑦ 金库已退出定级，摘除商城结算与自动确认后的空转重算。端点数量不变 |
| v1.56.0 | 2026-10-19 | **寻货边界完整性收口（v1.55.0 之后的第二轮核查）**：① **转公开差集补发通知**——`POST /api/sourcing/demands/{id:guid}/publish-public` 放开后按"当前匹配集合 − 原邀请收件人"**差集补发** `SourcingDemandPublishedEvent`（新纳入的有货认证商家被告知、已通知过的原收件人绝不二次打扰；差集为空则一条不发），改正 v1.54.0"转公开不补通知"的口径；② **撤销应答改软取消**——`DELETE /api/sourcing/demands/{id:guid}/respond` 由物理删行改为置 `SourcingResponseStatus.Cancelled`（值 4），撤销后不参与比价与"是否已应答"判定、可重新应答，但**当日应答额度不回退**（一次应答即消耗，与限频注释一致），行留痕可审计；③ **发布幂等**——`POST /api/sourcing/demands` 读 `Idempotency-Key` 请求头（同一发布人同 key 重放返回原单，不重复建单/重复扣分）；`SourcingDemands.IdempotencyKey` 列 + `(PublisherUserId, IdempotencyKey)` 过滤唯一索引（迁移 `AddSourcingIdempotency`）；扣分 `bizId` 由 `null` 改 `sourcing_publish:{demandId}`；④ **治理可见性**——`GET /api/admin/sourcing/demands` 与治理详情显式包含软删单并输出 `isDeleted`（原列表硬排除 `IsDeleted`，发布人撤销的终态单从管理员视野消失）；⑤ **在售口径统一**——商家等级"在售商品数"由"仅出售中"改为"公域可见（出售中/补货中）"，与寻货匹配、应答实力摘要一致（成就仪表 `listing_count` 保持现货口径，避免历史进度凭空白送）。端点数量不变。明细见文末"本版增量"章节 |
| v1.55.0 | 2026-10-19 | **邀请边界补全与契约纠正（公开/邀请 v1.54.0 的完整化）**：① **应答守卫**——`POST /api/sourcing/demands/{id}/respond` 对邀请单只允许收件商家应答（按发布时点快照判定，非收件商家报错，堵住"知 id 即插队应答"）；② **详情可见性放宽**——邀请单对"发布商户的在职成员"（原只认经办人本人）与"任一收件商户的在职成员"（原只认当前选中商户，一人多商户深链会误 404）可见；③ **通知免限频**——邀请单豁免 `Sourcing.NotifyMaxPerMerchantPerDay`（受邀是点名勾选、受众可控，"受邀必达"优先；公开保持限频）；④ **契约纠正**：发布响应 `notifiedMerchantCount` 更名 `recipientMerchantCount`（原名义暗示"实际投递家数"，实际还取决于收件商户是否有在职管理员）；`visibility` 做枚举范围校验、公开单携带 `invitedMerchantIds` 直接 400（不再静默忽略）；匹配/额度顺序调整（"无人可邀"在 NEED_POINTS 确认框之前暴露）。⑤ **口径统一**：`SourcingMatcher` 复用实体 `IsPubliclyVisible` 与商户 `Status=Active`，商户名义发布排除发布商户自己；新增 `IMerchantBearingRepository.GetMatchableByMerchantAsync`（审核通过 且 出售中/补货中），`/opportunities`、`/matched` 与匹配口径一致（原只在售口径导致补货中商家被通知却在聚合面看不到）；`/matched` 邀请单优先参与截断（原按时间倒序取 50，较早邀请单可能被挤出）。⑥ **管理端点**：`GET /api/admin/sourcing/demands` 与详情补 `publisherMerchantId/publisherMerchantName/publisherType`。⑦ 撤回应答同步递减 `ResponseCount`（原撤标后计数残留，`/matched`、`/opportunities` 的"尚无人应答"判定失准）。端点数量不变。明细见文末"本版增量"章节 |
| v1.54.0 | 2026-10-19 | **寻货公开 / 邀请两轴模型**：`SourcingDemand` 弃用 `TargetMerchantId`，改 `Visibility`（0公开/1邀请）+ `InvitedMerchantIds`（邀请收件人快照 `uuid[]`，空=全部匹配的认证在售商家）；邀请单不入公开大厅、仅发布人与收件商家可见（非收件商家取详情 404）。`POST /api/sourcing/demands` 请求体以 `visibility`+`invitedMerchantIds` 取代 `targetMerchantId`，响应 `matchedMerchantCount` 更名 `notifiedMerchantCount`（公开=匹配家数、邀请=勾选∩匹配家数）；`/demands`（大厅）仅列公开单；`/demands/{id}`、`/my/demands`、`/merchant/demands`、`/matched`、`/opportunities` 透出 `isPrivate`；新增 `POST /api/sourcing/demands/{id:guid}/publish-public`（发布人把进行中的邀请单放开为公开）。`SourcingDemandPublishedEvent` 改为携带**最终收件人集合**（订阅者不再自行匹配）。迁移 `AddSourcingVisibility`（加 `Visibility`/`InvitedMerchantIds` + gin 索引，存量 `TargetMerchantId` 非空行回填 `Visibility=1`、收件人=[该商户] 后删旧列）。寻货端点组 10→11（本版净 +1）。明细见文末"本版增量"章节 |
| v1.53.0 | 2026-10-18 | **替代关系独立权限键**：替代品（替代关系）从借用 `merchant.verify`（认证审核语义）改为独立键 `interchange.view`（查看替代关系）与 `interchange.manage`（维护替代关系），回归平台主数据（与轴承/品牌/型号同维）的权限口径。端点权限：`GET /api/admin/interchanges` → `interchange.view`；`POST/PUT/DELETE /api/admin/interchanges[/{id:guid}]` → `interchange.manage`。权限目录 32→34 键；迁移 `AddInterchangePermissions`（幂等补插 2 键 + 给 Admin/Operator/Auditor 授权，角色计数 Operator 18→20、Auditor 11→12）。端点数量不变，明细见文末"本版增量"章节 |
| v1.52.0 | 2026-10-18 | **替代品字典化：撤销"商家候选 + 平台审核"**——替代关系回归**平台维护的主数据（字典）**：爬取候选仍在 Sync staging 审核（进 API 即生效），平台在管理页人工维护/按纠错核实。① 移除 5 个端点：`GET /api/admin/interchanges/pending`、`POST /api/admin/interchanges/{id:guid}/approve`、`POST /api/admin/interchanges/{id:guid}/reject`、`POST /api/merchant/interchanges`、`GET /api/merchant/interchanges`；② `GET /api/admin/interchanges` 去掉 `reviewStatus` 参数；③ `GET /api/bearings/{id:guid}/interchanges` 语义改为"全部生效关系"（审核态过滤随状态机删除，行为等价）；④ 仪表盘 `interchanges.pendingCount` 删除（恒为 0）；⑤ 纠错新增可纠错字段 `interchange`（替代关系报告；审批不自动应用，由平台在替代品管理页落地）。迁移 `RemoveInterchangeReview`（删 `ReviewStatus`/`ReviewComment`/`ProposedByMerchantId` 三列与索引，先清除历史未生效候选行）。后台管理端点组 75→72、商家端点组 26→24。明细见文末"本版增量"章节 |
| v1.51.0 | 2026-10-18 | **寻货发布回传匹配家数（搜索—寻货两条路径可见化）**：`POST /api/sourcing/demands` 响应由 `{ id }` 扩为 `{ id, matchedMerchantCount }`——广播单=本次**已匹配并推送的认证商家家数**（口径=公域可见在售本轴承 + 已认证），定向单=1，无匹配=0；前端据此区分"已通知 N 家认证商家"与"仅进入寻货大厅等应答"。匹配逻辑抽出 `SourcingMatcher.GetMatchedMerchantIdsAsync`，由**发布处理器**（回传家数）与**发布通知订阅者**（逐户推送）共用，消除两处口径漂移（含无 `bearingId` 时按型号文本精确匹配主数据兜底）。端点数量不变。配套《搜索寻货与数据可信联动设计 v1.1.0》。明细见文末"本版增量"章节 |
| v1.50.0 | 2026-10-17 | **仪表盘"新增"改真值并按来源拆分 + 商家入驻时间字段**（消除假数据）：① 新增 `Merchant.OnboardedAt`（入驻生效时间，`Approve()` 幂等写入；迁移 `AddMerchantOnboardedAt` 加列 + 回填存量已入驻商户为 `CreatedAt`）；② `GET /api/admin/dashboard/stats` 重排：轴承、替代品新增按 **互联网 / 人工** 拆分，商家新增按 **互联网同步 / 入驻（`OnboardedAt`，含认领）** 拆分（三者均含今日/本周/本月），新增顶层 `periods`（业务日历起点，供图表下钻）与 `interchanges` 统计块、`merchants.onboardedCount`（已入驻真值）；移除旧字段 `merchants.todayRegistered/thisWeekRegistered/thisMonthRegistered` 与 `bearings.todayAdded/thisWeekAdded/thisMonthAdded`；③ `GET /api/admin/merchants` 新增参数 `onboardedFrom`/`onboardedTo`（入驻时间区间，业务日历含端点）、`internetSource`（true=仅互联网 / false=仅非互联网，来源拆分行下钻用），`sortBy` 增 `onboardedat`；`MerchantDto` 增 `onboardedAt`。④ **下钻筛选贯通**：`GET /api/admin/bearings` 新增 `createdFrom`/`createdTo`/`internetSource`（`BearingDto` 增 `createdAt`）；`GET /api/admin/interchanges` 新增 `createdFrom`/`createdTo`/`internetSource`。端点数量不变（仅字段与参数增量）。明细见文末"本版增量"章节 |
| v1.49.0 | 2026-10-15 | **搜索—寻货—认证商家与数据可信联动**（配套《搜索寻货与数据可信联动设计 v1.0.0》）：① 通知偏好：新增 `GET/PUT /api/notifications/preferences`（渠道开关 + `smsGatewayReady`；写复用 UpdateUserPreferenceCommand）。② 寻货联动：`POST /api/sourcing/demands` 请求体加可选 `targetMerchantId`（定向询价，仅推目标商户、不进大厅；迁移 `AddSourcingTargetMerchant`）；新增 `GET /api/sourcing/matched`（商家侧"为你匹配的寻货"：定向给我的 + 匹配我在售型号的进行中广播）；发布新增领域事件 `SourcingDemandPublishedEvent` → 匹配"在售本轴承的认证商家"多渠道通知（站内信 + 外部通道按偏好，`Sourcing.NotifyMaxPerMerchantPerDay` 默认 3 限频）；`GET /api/sourcing/demands/{id}` 输出加 `isTargeted`。③ 数据可信标注：`BearingDto` 加 `DataSource`、`BearingMerchantDto` 加 `IsVerified`（询价行动门"仅认证商家可询价"依据）。④ 电话单轨：公共查询 `MerchantDto` 移除 `Phone/Mobile/Email`，`MerchantDetailDto` 改嵌套 `Contact`（仅本商户成员自看下发）。⑤ 深链修复：寻货通知 `bizType` 字面量 `"SourcingDemand"` → 常量 `Notification.BizSourcingDemand`（`sourcing_demand`）。⑥ 僵尸清理：删 `GetMerchantByUserIdQuery(Handler)`。端点总数 187 → 189。明细见文末"本版增量"章节 |
| v1.48.0 | 2026-10-13 | **商家商品审核出口 + 状态统一 + 替代品三级治理端点补记**：① 补齐"有骨架无出口"的商品审核：Admin 组新增 `GET /api/admin/merchant-bearings/pending`、`POST /api/admin/merchant-bearings/{id:guid}/approve`、`POST /api/admin/merchant-bearings/{id:guid}/reject`（merchant.verify，Admin「商品审核」页数据源）。② 商品状态契约变更：`MerchantBearingDto` 的 `isOnSale/isRestocking/isPendingApproval/isFeatured` 四字段收敛为 `saleState`（0已下架/1出售中/2补货中）+ `reviewStatus`（0仓库中/1审核中/2已通过/3已驳回，`isFeatured` 为僵尸字段已删）；新增 `DELETE /api/merchant/bearings/{id:guid}`（出售中/补货中禁删，其余物理删除）；"上架"语义改为未通过→提交审核、已通过→直接上架；公域三面统一过滤 `reviewStatus=2 且 saleState∈{1,2}`。③ 替代品三级治理：Admin 组新增 `GET/POST/PUT/DELETE /api/admin/interchanges[/{id:guid}]` + `GET /api/admin/interchanges/pending` + `POST /api/admin/interchanges/{id:guid}/approve|reject`（merchant.verify；该组权限已于 v1.53.0 独立为 interchange.view/interchange.manage）；商家组新增 `POST /api/merchant/interchanges`、`GET /api/merchant/interchanges`；`GET /api/bearings/{id:guid}/interchanges` 改只放已生效、返回含 `typeLabel` 富 DTO（三级：标准等效/条件替代(需评估)/仅供参考）。商家端点组 23→26、后台管理端点组 65→75，端点总数 174→187。明细见文末"本版增量"章节 |
| v1.47.0 | 2026-10-10 | **等级玩法两批次端点补记（承《11-积分体系设计 v2.12.0/v2.13.0》《等级玩法设计 v1.1.0/v1.1.1》，补上批未登记欠账）**：v2.12.0 侧新增 `GET/PUT /api/admin/points/levels`（段位档位表读写：阈值/段位名/升档礼/启停，points.manage 权限，Admin"等级段位"tab 数据源）；`GET /api/points/account` 响应追加 `nextLevelMin/nextLevelName/nextLevelBonus`、`POST /api/points/checkin` 追加 `level/levelName/leveledUp`、`GET /api/points/merchant-buff` 追加 `gradeUpBonus/graceUntil`（均纯加字段）；寻货发布人视图应答行下发经办人 `responderLevel/responderLevelName`。v2.13.0 侧新增 `GET /api/points/levels`（段位阶梯表：全档位+本人落档+升档礼已领标记，已领按 `levelup:{userId}:{档}` 流水存在性判定）与 `GET /api/points/merchant-grade?merchantId=`（商家等级详情：双指标进度/四档阶梯/已领档/保级钟，**在职成员校验**）；迁移 RenamePremiumMerchantGradeLabel：商家 Lv3 "活跃供给"改名"口碑商家"（四档统一"XX商家"格式，展示名硬编码在 Merchant.GetGradeDisplayName，迁移只同步 SystemConfigs 描述文案）。端点总数 170 → 174 |
| v1.46.0 | 2026-10-07 | **开源化：Sync/Crawler 集成面整体摘除**：删除同步端点组 /api/sync（6 个，SyncEndpoints + Commands/Sync + Sync DTO）、商户库存导入判权端点 GET /api/merchant/inventory/import-context、内部配置端点 GET /api/config/reliability（外部 ETL 运行时拉取面）、商户释放事件总线（close/detach 唤醒通知随之外移，端点仅落库不再发外部事件）与 SyncClient 授权策略；端点总数 170 → 163；SeedData 权限目录移除 merchant.import/mapping.view/mapping.manage/review.sync/sync.run；Admin/BFF 同步移除对应管理面板与代理编排。**同版本追加（商户名义发布）**：发布端点 `POST /api/sourcing/demands` 请求体加可选 `merchantId`（在职成员校验前置、个人额度沿用）；feed/my-demands/detail 三处输出 `publisherMerchantId/publisherMerchantName/publisherType`；选定解锁的发布方联系方式分流——商户单给商户公开电话（Contact.Mobile ?? Phone），个人单维持注册手机；迁移 AddDemandPublisherMerchant（SourcingDemands 两列+索引）；**商户寻货工作台**：新增 `GET /api/sourcing/merchant/demands`（X-Merchant-Id 在职成员校验，商户名义全状态单+经办人昵称+isMine），`GET /api/sourcing/my/demands` 改为只返回个人名义单（双体系拆分）；寻货端点 10 → 11，端点总数 163 → 164。**同版本追加（全站列表统一删除）**：SourcingDemands 加 IsDeleted 软删列（迁移 AddDemandSoftDelete，feed/我的/商户三列表过滤）+ `POST /api/sourcing/demands/batch-delete`（终态+经办人守卫，进行中拒删计 skipped）；通知 `POST /batch-read`、`POST /batch-delete`；`POST /api/me/favorites/bearings/batch-remove`、`/follows/merchants/batch-remove`、`/history/batch-delete`——六个批量端点，端点总数 164 → 170 |
| v1.45.0 | 2026-10-01 | 寻货应答升级**多行标书**（对齐《12-寻货功能设计 v1.5.0》《BFF v1.13.0》《Taro v1.7.30》）：新增 `SourcingResponseItems` 行表（迁移 `AddSourcingResponseItems`=建表 + 旧单型号应答按需求型号回填为一行 + 删主表 Price/Stock/LeadTime 列，顺序不可反）；`POST /api/sourcing/demands/{id}/respond` 请求体改 `items[]`（每行 partNumber 必填 + bearingId 可引在售 + price/stock/leadTime 可选，至少一行），重复应答=整份替换行；detail 发布人视图/Admin 详情/`GET /my/responses` 装配均透出 `items`；detail 发布人每条应答增透 **实力摘要** `companyName/onSaleCount/completedTaskCount`（发布人选定的结构化依据）；**同版本追加**：新增 `DELETE /api/sourcing/demands/{id}/respond` 撤销应答（仅待处理可撤、行表级联删除、当日额度不退还）与仓储 `RemoveAsync`；端点 10 个 |
| v1.44.0 | 2026-09-30 | 寻货 feed 筛选与信息架构收敛（对齐《12-寻货功能设计 v1.4.0》《BFF v1.12.0》《Taro v1.7.29》）：`GET /api/sourcing/demands` 删除 `mineOnly` 参数（"我的寻货"改走既有 `GET /my/demands` 独立端点，发现页回归纯大厅），新增 `brand`/`region`（包含匹配，与 keyword AND 正交）与 `sort`（asc\|desc 发布时间升降序，置顶恒排前不受排序影响）；仓储 `GetListAsync` 同步（删 mineOnlyUserId、增 brand/region/newestFirst）；端点总数不变 |
| v1.43.0 | 2026-09-29 | **架构调整：API 对 Sync 零出站**（对齐《06 v2.20.0》《BFF v1.10.0》《Sync v17.6.0》《部署架构 v1.3.0》）：① 关店/解除归属唤醒 Sync staging 由"事务内同步 HTTP 调 Sync"改为**发布 Redis Stream 事件**（`merchant:release-events`，新 `MerchantReleaseEventBus`；Redis 未启用降级日志告警，Sync 消费者组至少一次拉取），闭店端点行为不变；② `POST /api/merchant/inventory/import`（API 中转 Sync）**下线**，改 `GET /api/merchant/inventory/import-context`（判权+返回权威 merchantId），文件流由 BFF 直传 Sync，端点总数不变；③ 删除 `SyncInventoryService`/`SyncStagingRefreshService` 与 appsettings `Sync` 配置节；④ 安全轮换：`Internal:ApiToken`（限流豁免令牌）真实值从 appsettings 移除改 REPLACE_ME，生产经 infra Secret 注入（旧值曾随公开库泄露已废弃，中间件空值=永不豁免 fail-closed）；⑤ Redis 基建接入（CacheSettings:EnableRedis + CacheSettings:RedisConnectionString 由 K8s Secret 注入） |
| v1.40.0 | 2026-09-27 | M1-a/M1-b/M1-c 增量补录：成就 5 端点、商城目录/兑换/订单 5 端点、商家金库与挂礼 10 端点、礼品兑换/确认收货 2 端点、Admin 挂礼审核与托管订单 5 端点；端点总数 167→189。明细见文末"本版增量"章节 |
| v1.38.0 | 2026-09-26 | 角色显示名分离：Role 实体/RoleDto 新增 DisplayName（可空，Keycloak 式标识/显示分离）；CreateRole 的 Name 限英文标识（^[A-Za-z][A-Za-z0-9_]*$）、中文名走 DisplayName；迁移 AddRoleDisplayName（官方工具生成含 Designer）为内置四角色赋中文名（管理员/操作员/审计员/App用户）；GET /api/admin/users/platform-roles 批量端点（sub→roles[] 字典，Admin 用户列表角色列合并防 N+1）；修复 GetRoleDetailQuery 基类强转派生类 InvalidCastException 隐性 500；POST /api/admin/users/provision 预置业务用户（按 sub find-or-create + 批量挂角色，解后台新建账号未登录过不能分配角色的 404 死结）；端点总数 166→167 |
| v1.37.0 | 2026-09-26 | 备案拆分与客服电话接线：MobileConfigDto 新增 BeiAnApp/BeiAnMini 字段，GetMobileConfigQueryHandler 读 Mobile.BeiAnApp/Mobile.BeiAnMini 两键；SeedData 补两键（EnsureConfigKeys 幂等补全，无需迁移）并明确 Site.BeiAn=网站备案语义 |
| v1.0.0 | 2026-06-12 | 初始版本 |
| v1.1.0 | 2026-06-21 | 补充 Admin 端点权限表（17→46 端点） |
| v1.2.0 | 2026-07-06 | 全量对齐当前代码，覆盖 110 个端点，修正路由不一致、遗漏、过时项 |
| v1.3.0 | 2026-07-07 | 整合 Doc/Admin/Permission 命名统一；新增 POST /api/merchants/batch-check-verified（Sync 调用，批量查询商户认证状态） |
| v1.4.0 | 2026-07-07 | 新增 POST /api/merchant/apply（预留）、POST /api/sms/send-code（Identity）、POST /api/admin/merchants/{id}/reject；POST /api/admin/merchants/{id}/verify 新增清除爬虫数据逻辑；批量认证查询端点移至 /api/sync/merchants/batch-check-verified |
| v1.5.0 | 2026-07-07 | 新增 GET /api/admin/merchants/{id}（按 ID 查询商家详情，供 Sync 库存导入解析）|
| v1.6.0 | 2026-07-07 | 修复：BatchCheckVerifiedQueryHandler N+1（改为单 SQL 批量查询）；ApproveLicenseCommandHandler 补充爬虫数据清除和 verifiedBy；UpdateMerchantBearing/SetPriceVisibility/PutOnShelf/TakeOffShelf 四个端点新增商家所有权验证；GetMyMerchantBearings 的 pendingOnly 下推到仓储数据库层过滤 |
| v1.7.0 | 2026-07-07 | 删除虚构的 ETL 触发（6.9）和爬虫管理（6.10）端点章节（这些端点属于 Sync/Crawler 项目，不在 API 中） |
| v1.8.0 | 2026-07-09 | 移除 POST /api/sync/merchants/batch-check-verified 端点（不再需要已认证商户预检）；移除 VerifyMerchantCommandHandler/ApproveLicenseCommandHandler 中 DeleteByMerchantAndSourceAsync 调用（审核不再清除爬虫数据）；移除 IMerchantBearingRepository.DeleteByMerchantAndSourceAsync 和 IMerchantRepository.GetVerifiedNamesAsync；GET /api/merchants/{id}/bearings 新增 dataSource（Manual/Crawler）和 onlyOnSale（bool）查询参数；端点总数 114 → 113，同步端点 7 → 6 |
| v1.9.0 | 2026-08-20 | GET /api/admin/merchants 新增 excludeCrawler（bool）查询参数，排除爬虫来源商家，仅显示入驻申请商家；SearchMerchantsQuery/MerchantSearchParams 同步支持 ExcludeCrawler |
| v1.10.0 | 2026-08-29 | 新增 GET /api/bearings/{id:guid}/merchants（轴承在售商家反向查询，支持 onlyOnSale 与分页参数），端点总数 113 → 114，公共端点组 12 → 13 |
| v1.11.0 | 2026-08-29 | 新增 GET /api/config/reliability（可信度阈值，供 Sync 运行时从 SystemConfigs 拉取，替代其 appsettings 默认值）；系统配置章节补充该内部端点 |
| v1.12.0 | 2026-09-08 | GET /api/bearings/search 移除"至少一个搜索条件"强校验（原抛 InvalidOperationException 被映射为 400），无条件时返回空/全量分页，与商家搜索一致；限流中间件新增内部服务间调用豁免（X-Internal-Token，见《系统配置与限流设计 v1.1.0》） |
| v1.13.0 | 2026-09-11 | 代码审查对齐：① 公共端点组补充 GET /api/login-methods（13→14）；② 用户端点组补充 POST /api/me/avatar、GET /api/me/corrections、GET /api/me/corrections/{id}（21→24）；③ 管理端点 6.2 轴承管理补充 DELETE /api/admin/bearings/{id:guid}/hard；④ 总端点数 114→118 |
| v1.14.0 | 2026-09-12 | 商户入驻整体落地：① 新增"商户入驻"端点组（6 个）：POST /api/merchant/apply（预留转正式实现）、GET /api/merchant/application、POST /api/merchant/nominate、POST /api/merchant/nominate/{code}/accept、GET /api/merchant/claimable、GET /api/merchant/nominations/pending；② 商家端点组 12→16：新增 POST /api/merchant/members/{userId:guid}/suspend、POST /api/merchant/members/{userId:guid}/activate、PUT /api/merchant/members/{userId:guid}/role、POST /api/merchant/inventory/import（商户库存批量维护，仅商户管理员），并补成员管理小节；③ Admin 商家管理 58→60：新增 POST /api/admin/merchants/{id}/approve（审核通过入驻申请，Pending→Active，与 verify 认证分离）、POST /api/admin/merchants/{id}/members（平台指定成员兜底，复用 merchant.verify）；④ 总端点数 118→129，引导表格分组同步更新 |
| v1.15.0 | 2026-09-14 | 商户信息维护与 Logo + 新建撞名引导认领：① 商家端点组 16→17，新增 POST /api/merchant/logo（上传商户 Logo，仅商户管理员，返回相对 URL，落 wwwroot/uploads/merchants/logo，.DisableAntiforgery）；② GET /api/merchant/profile 改按 X-Merchant-Id 当前商户上下文定位（原按"首个在职成员"，多商户读写错位），PUT /api/merchant/profile 补 IsMerchantAdmin 校验（原仅成员即可）；③ POST /api/merchant/apply（mode=self）新增撞名查重：命中可认领商户返回 HTTP 409 + ProblemDetails code=MERCHANT_CLAIMABLE_EXISTS/existingMerchantId/existingName（新增 MerchantClaimableConflictException + 中间件映射），命中已认证/已认领返回 400；④ MerchantApplicationDto 与 MerchantDetailDto 新增字段（LogoUrl；Detail 补 Website/UnifiedSocialCreditCode），MerchantExtensions.ToDetailDto 补齐 LogoUrl 等映射。总端点数 129→130 |
| v1.16.0 | 2026-09-14 | 申请人自助撤回入驻申请：① 入驻端点组 6→7，新增 `POST /api/merchant/{merchantId:guid}/withdraw`（仅 Pending 且调用者是该商户在职 MerchantAdmin 即申请人本人可撤回；按 `Merchant.ApplicationMode` 分支清理——self 新建硬删商户及成员、claim 认领软移除认领人成员并把来源退回 Crawler 重新进入认领池、nomination/None 拒绝）。② Merchant 新增 `ApplicationMode` 列（None/Self/Claim/Nomination，默认 None 兼容存量），迁移 `AddMerchantApplicationMode`。总端点数 130→131 |
| v1.18.0 | 2026-09-15 | 版本分发机制改为集群拉取：Taro CI 删除跨境 `kubectl cp` 推包与 psql 写库步骤（上行 ~50KB/s 阻塞发布且需集群凭据），发布动作纯 GitHub 化；K3s 侧新增 CronJob `openfindbearings-apk-sync`（Taro 仓库 `deploy/apk-server/apk-server.yml`，每晚 4 点北京时间）从 GitHub Release 拉最新规范版本分包（资产 sha256 校验 + `wget -c` 断点续传），两包齐备才改写 `Mobile.AppVersion`/`Mobile.UpdateMessage`，拉不完不宣告；端点行为与 `Mobile.*` 键族语义不变 |
| v1.19.0 | 2026-09-16 | 媒体服务改独立 nginx 直出（应用不再逐字节代理图片）：① 新增 `deploy/k3s/media-server.yml`（nginx 只读挂 sync hostPath `/opt/openfindbearings/sync/images` + api hostPath `/opt/openfindbearings/api/uploads`，对外 `<your-bff-domain>/media/{images,uploads}/**`）+ API `deploy.yml` uploads hostPath 权限从 700 改 755（媒体服务以不同 uid 只读挂载需 other 位读穿越）；② `Mobile.*` 新增第六键 `MediaBaseUrl`（`https://<your-bff-domain>/media`），`GET /api/mobile/config` 响应新增 `mediaBaseUrl` 字段，前端 `getMediaBase()` 拼接；③ URL 契约治本：库内只存相对媒体键，`UserEndpoints.UploadAvatar`/`MerchantEndpoints.UploadLogo` 保持返回相对 `/uploads/...`（前端与 BFF 都不再拼绝对），`Identity/UpdateProfileRequest.PictureUrl` `[Url]` 改相对/绝对双允许正则（此前 `[Url]` 强制绝对，是历史绝对地址入库根因）；④ 幂等一次性 SQL 归一历史绝对 URL：`deploy/k3s/media-url-migration.sql`；⑤ BFF `MediaEndpoints.cs` + `ApiClient.GetRawAsync` + `MeEndpoints.PublicUrl` 删除（BFF 端点 -1） |
| v1.20.0 | 2026-09-16 | 审批主流化改造 + 站内信：① 新增"站内信"端点组（4 个，`/api/notifications`，Bearer Authenticated）：`GET /`（收件箱分页，unreadOnly 筛选）、`GET /unread-count`、`POST /{id:guid}/read`（越权 404）、`POST /read-all`；Notifications 表（写扩散 1 对 1），迁移 `AddNotifications`；事件驱动：`Merchant.Approve/Reject` 新增 `MerchantApprovedEvent/MerchantRejectedEvent` 领域事件，订阅者向商户在职管理员落站内信；接受提名发布 `NominationAcceptedEvent` 通知发起人（被提名人在途环节由邀请链接触达——API User 无手机号，未注册用户站内信不可达）；`INotificationService.AddInAppAsync` 落地（原 SendToUserAsync 为日志占位），订阅在业务事务提交后独立 SaveChanges，通知失败不回滚业务。② 审批并发守卫：`POST /api/admin/merchants/{id}/approve` 与 `/reject` 在商户非 Pending 时返回 **409** + `code=MERCHANT_ALREADY_PROCESSED`（原领域守卫抛 InvalidOperationException 被映射 400，语义不准）。③ 企业名称必填：`POST /api/merchant/apply`（self/claim）与 `POST /api/merchant/nominate/{code}/accept` 对 `companyName` 空值返回 400。④ `MerchantDto` 补 `applicationMode/submittedAt/rejectReason` 三字段并修复 `ToPublicDto` **漏映射 Status** 的根因缺陷（Admin 审批列表 Status 恒空导致"审核通过/拒绝"按钮不显示）。总端点数 131→135，组数 7→8 |
| v1.21.0 | 2026-09-16 | 被拒申请修改重提与删除（申请人在自助通道闭环）：① 入驻端点组 7→10，新增 `GET /api/merchant/{merchantId:guid}/application`（申请详情，重提预填，非成员 404）、`POST .../resubmit`（Suspended→Pending 修改重提，self/claim 限渠道，companyName/name 必填、查重排除自身）、`POST .../delete-application`（删除被拒申请，Self 硬删/Claim 退回认领池，与撤回共用 `ApplicantApplicationCleanup` 清理逻辑）。② `Merchant` 新增 `Resubmit()`（清驳回原因、恢复有效、回 Pending）与 `UpdateType()` 领域方法。修复 self 被拒后同名再提交被查重 400 永久卡死的死角（重提通道不产生新商户行）。总端点数 135→138 |
| v1.22.0 | 2026-09-19 | **入驻材料分层（LicenseVerification→MerchantDocument 泛化）**：① 新增 `DocumentType`（1 营业执照/2 品牌授权书/3 厂房照片）；apply/resubmit/accept 请求体 `licenseUrl` 废弃改 `documents[]`（类型矩阵校验：全类型必执照、AuthorizedDealer 另必授权书、商家类型升必填），审批通过/拒绝随单材料级联 Approved/Rejected，`verify` 改按"必备材料已全部通过"口径校验。② `POST /api/merchant/license`→`POST /api/merchant/documents`（带 type，即时建待审记录）；新增 `GET /api/merchant/documents`（当前商户材料列表）、`POST /api/merchant/documents/upload`（随单材料预上传只回 URL）；新增 `GET /api/admin/merchants/{id}/documents`（审批抽屉材料区）。③ `/api/admin/licenses/*` 三端点改名 `/api/admin/documents/*`（拒绝可带 reason）。迁移 `AddMerchantDocuments`（表/列/索引 rename + Type 回填 1，数据无损）。总端点数 138→141 |
| v1.23.0 | 2026-09-20 | **上传统一 MinIO 对象存储 + 材料队列口径修复**：① 用户上传（头像/Logo/证照材料/预上传）落盘从直写 wwwroot 改走 `IObjectStorageService` 抽象（生产 MinIO bucket=media key=`uploads/**`，开发本地盘，`FileStorage:Provider` 切换；S3 协议 AWS SDK 客户端），库内相对键 `/uploads/...` 与端点契约不变；删除从未消费的 `IFileService/LocalFileService` 死代码。部署与迁移见 doc/09 指南。② 修复 `Merchant` 材料导航 backing field 命名（`_documents`→`_merchantDocuments`，不匹配 EF 约定导致随单材料落库抛 Collection is read-only、入驻申请提交整批回滚）。③ `GET /api/admin/documents/pending` 队列与仪表盘角标同口径：Include 商家/提交人（修复商家列空、提交人未知），排除入驻审核中（Pending）商户的随单材料（随单材料仅在审批抽屉审结，消除双入口重复审核）。总端点数不变 141 |
| v1.24.0 | 2026-09-20 | **申请认证闭环 + 成员 isSelf + Mobile 僵尸清理**：① 新增 `POST /api/merchant/{merchantId:guid}/verify-request`（入驻组 10→11）：商户管理员主动申请认证，按材料矩阵校验（与 Admin 认证同口径，不齐 400 透传缺项），`Merchant.VerifyRequested` 标记（迁移 `AddMerchantVerifyRequested`），Admin 列表/抽屉显"申请认证"徽标，`verify` 成功自动清除；`MerchantDto`/`MerchantApplicationDto` 透传 `verifyRequested`。② `GET /api/merchant/staff` 成员项加 `isSelf`（后端权威标记——Taro 登录态 id 是 Identity sub 与成员 UserId 不同源，前端自判恒 false 致本人行误露操作按钮）。③ 自家商品列表 DTO 补四项描述与 `isPendingApproval`（编辑回填）；BFF `CreateBearingRequest` 字段对齐修复添加商品断链（原 partNumber/price 与后端 BearingId/PriceDescription 完全对不上，提交必失败）。④ 僵尸清理：删除 `/api/mobile/bearings/light` 与 `/api/mobile/home`（Taro 首页走 BFF 聚合通用端点、light 全链零消费）及 GetMobileBearingLightList/GetMobileHome 查询、MobileHomeDto/MobileBearingLightDto；`MobileConfigDto` 删无消费方的 MinVersion/Endpoints/Settings。总端点数 141→140 |
| v1.25.0 | 2026-09-21 | **员工邀请确认制 + 字段锁定 + 全量发现搜索**：① 商家端点组 19→23，新增 `GET /api/merchant/staff/invitations/pending`（待我确认员工邀请，JWT phone/email claim 服务端匹配）、`POST /api/merchant/staff/invitations/{invitationId:guid}/accept|decline|revoke`（接受建成员行+通知发起人 / 拒绝 / 管理员撤销）；`POST /api/merchant/staff` 对已注册用户由静默拉入改为创建 `StaffInvitation(Type=Staff)` 待确认邀请+站内信（message 透传真实文案），`GET /api/merchant/staff` 合并 `Status=Invited` 邀请行（含 `invitationId`）。② `PUT /api/merchant/{id}`（UpdateMerchant）Active 后拒绝变更企业名称/统一社会信用代码（与执照绑定，同值/未传放行，400）。③ `GET /api/merchant/claimable` 升级为全量发现搜索：DTO 加 `isClaimable/isMine/statusText`（可认领/我的商户/已入驻/审核中/已认证），搜索阶段阻断重复新建。④ 依赖 Identity 新增服务间端点 `GET /api/users/by-phone|by-email`（原 404 是添加成员静默走邀请分支的根因）。总端点数 140→144 |
| v1.26.0 | 2026-09-21 | **信用代码必填 + 类型锁定 + 邀请去重**（对齐《06 v2.11.0》，端点数不变 144）：① `POST /api/merchant/apply` 信用代码必填（18 位执照字符集）；resubmit/accept-nomination 按合并后值校验（存量有效不要求重输）。② `PUT /api/merchant/{id}` 守卫细化：企业名称一律锁定；信用代码"空→一次性补录"放行（同口径格式校验）、非空改值拒绝；商家类型 Active 后锁定（并接通原注释掉的 UpdateType，非 Active 真正可改）。③ `POST /api/merchant/staff` 两分支按同商户+同联系方式去重 Pending 邀请（幂等返回既有 invitationId，修复重复"已邀请"行）。④ Taro 同步：apply 三路径必填校验、profile 类型只读+信用代码空可补。⑤ 同版本追加：`GET staff` 成员项加 `mobile`/`joinedAt`（成员详情面板，User.Mobile 缓存列经登录中间件 JIT 同步）；accept/decline 邀请服务端核销对应站内信（未读角标即时消减）且端点补传 Email claim 支持邮箱注册用户处理邀请。端点数不变 144。 |
| v1.27.0 | 2026-09-21 | **站内信删除能力**（对齐《06 v2.12.0》，站内信组 4→6，总数 144→146）：① `DELETE /api/notifications/{id:guid}` 硬删本人单条（左滑删除，非本人/不存在 404）；② `DELETE /api/notifications/read` 清空本人全部已读（未读保留防误删漏看，返回 `{ affected }`）。ExecuteDelete 单 SQL 直删。 |
| v1.36.1 | 2026-09-25 | **商品三态与寻货联动**（对齐《12-寻货功能设计 v1.2.0》）：① MerchantBearing 加 IsRestocking/RestockEta（迁移 AddMerchantBearingRestocking），三态=在售/补货中/已下架，新端点 POST /api/merchant/bearings/{id}/restock；爬虫 L 阶段自动上架加 !IsRestocking 守卫（人工补货声明不被爬虫覆盖）；② 轴承商家列表（GetMerchantsByBearing）契约改 BearingMerchantDto 行级结构（merchantId/merchantName/price/isOnSale/isRestocking/restockEta），在售筛选扩为在售+补货中；③ 寻货组 +2 端点：GET /api/sourcing/my-offering（应答预填数据源）、GET /api/sourcing/opportunities（需求信号）；寻货详情响应补 bearingId；④ 端点总数 166→170 |
| v1.35.0 | 2026-09-25 | **寻货全链路 + 积分任务端点**（对齐《12-寻货功能设计 v1.1.0》《11-积分体系设计 v1.4.0》）：① 新增寻货组 /api/sourcing 9 端点（feed/详情/发布/应答/选定/取消/我的发布/我的应答/额度聚合）+ Admin 寻货治理 3 端点（列表/详情/下架）；② 积分组 /api/points 4 端点（account/checkin/transactions/tasks，v1.34.0 已声明但正文缺节，本次补齐）+ Admin 规则 2 端点；③ 纠错采纳默认分值 10→20（迁移种子，存量库 Admin 可调）；④ 端点总数修正为 166（此前概述 148 为 v1.29 旧数未随批次更新） |
| v1.34.0 | 2026-09-24 | **积分底座上线**（对齐《11-积分体系设计 v1.0.0》）：新增积分组 3 端点 `GET /api/points/account`（余额/累计/今日签到态/连击数）、`POST /api/points/checkin`（阶梯签到）、`GET /api/points/transactions`（流水分页）；Admin 组新增 2 端点 `GET/PUT /api/admin/points/rules[/{id}]`（赚分规则配置，system.manage 权限，实时生效）；端点总数 151→156。赚端 5 场景（登录/签到/注册/纠错采纳/入驻通过）经 PointsService 唯一写入口接线，扣分入口就位场景留白。 |
| v1.31.0 | 2026-09-24 | 权限体系接线（对齐《04 v1.6.0》）：① 用户组 25→26 新增 `GET /api/me/permissions`（当前用户角色+权限清单，Admin 登录门禁/菜单/复核数据源）；② Admin 组新增 by-auth 三端点 `GET/POST /api/admin/users/by-auth/{sub}/roles`、`DELETE .../roles/{roleName}`（Admin 用户页以 Identity sub 为键分配平台角色）；③ Admin 组删除权限写端点 POST/PUT/DELETE /api/admin/permissions（权限点目录只读）；端点总数 150→151。 |
| v1.30.0 | 2026-09-23 | 关店与解除归属（对齐《06 v2.17.0》）：入驻端点组 7→8 新增 `POST /api/merchant/{merchantId:guid}/close`（任一在职管理员自助关店：claim/提名已有 release 回公海、self/提名新建删除；全员站内信）；Admin 端点组新增 `POST /api/admin/merchants/{id:guid}/detach`（merchant.detach 权限，强制解除归属回公海）；总数 148→150。注销增强（API 内部）：本人待审纠错硬删+发起提名作废+匿名化级联补纠错；既有 withdraw/删被拒/注销的商户删除路径共享修复纠错 TargetId Restrict FK（DeleteByTargetAsync）。 |
| v1.29.0 | 2026-09-22 | 纠错闭环补齐（对齐《06 v2.15.0》）：① 用户端点组 24→25，新增 GET /api/me/corrections/fields/{targetType}/{targetId}（可纠错字段清单，与审批 Apply 分支严格同集合）；② 提交端点加去重守卫（同用户同实体同字段 Pending 幂等 400）；③ Approve/Reject 发 CorrectionProcessedEvent——站内信通知提交人结果，积分奖励订阅者预留扩展点。端点 147→148。
| v1.28.0 | 2026-09-22 | 新增 POST /api/me/deactivate（账户注销真闭环，端点 146→147）：守卫式注销（生效商户唯一管理员拦截）+ 申请撤回/成员移除/邀请作废/通知清理 + Identity 禁用与全设备令牌吊销 + 中间件对已注销账户存量 token 401 + UserDeactivationJob 冷静期满匿名化（配套迁移 AddUserDeactivation）。 |
| v1.17.0 | 2026-09-14 | 移动端版本更新落地：① `GET /api/mobile/version/check` 版本比较升级为真 SemVer 2.0 语义（NuGet.Versioning，兼容 `v` 前缀与 `rc.N` prerelease；原 int.Parse 实现遇 prerelease 必抛恒判"无更新"，解析失败退化为字符串不等兜底）；② 系统配置新增 `Mobile.*` 五键（AppVersion/MinVersion/ForceUpdate/DownloadUrl/UpdateMessage，SeedData 播种 + EnsureConfigKeysAsync 幂等补全，无需迁移），发布新版时在 Admin 系统配置页更新 AppVersion/DownloadUrl 即对客户端生效；③ `Mobile.DownloadUrl` 语义为 APK 下载目录（以 `/` 结尾，K3s 自建静态服务），客户端按 `app-v<版本>-<ABI>.apk` 拼文件名；④ BFF（OpenFindBearings.Mobile）新增匿名代理 `GET /mobile/config`（修复原 404）与 `GET /mobile/version/check` |
| v1.59.39 | 2026-12-08 | **预览体验计划（更新通道）**：① `GET /api/mobile/version/check` 新增 `channel`（stable 默认 / beta）；② 新增 `Mobile.AppVersion.Beta` 配置键（默认空=回落稳定版）；③ apk-sync 按 tag 分流写稳定键或 Beta 键，预发布不动稳定用户；④ BFF 透传 channel，Taro 关于页新增「加入预览体验计划」开关。端点数量不变 |
| v1.59.43 | 2026-12-14 | **账号合并可重放补迁（端点数量不变）**：`merge-account` 原实现见 `IsMerged` 即返回 0，使合并成为一次性动作——发版期间请求落到旧镜像导致只迁基础表时，漏迁的积分三表只能手写 SQL 补。改后对「已合并到同一目标」照常执行一次幂等补迁（子步骤天然幂等：来源侧迁完即无残留行、粉丝数按本次删除行数扣减、升档礼有 `levelup:{userId}:{lv}` 键），已合并到其他账号仍拒绝；合并后升档礼结算去掉 `moved > 0` 前置条件。 |
| v1.59.42 | 2026-12-14 | **账号合并安全闭环（端点数量不变）**：`POST /api/me/merge-account` 改仅服务内部调用（必须带 `X-Internal-Token`，无则 403）；中间件拦截 `IsMerged` 账号返回 401 `ACCOUNT_MERGED` 并在写响应后终止管道；合并资产口径修正（积分账户相加、当日签到键去重、累计型成就相加并封顶、重复关注同步扣减商家粉丝数、合并后补发升档礼）；注册序号统计排除已合并账号 |
| v1.59.41 | 2026-12-09 | **纠错提交端点可用性修复**：`POST /api/bearings/{id:guid}/corrections` 与 `POST /api/merchants/{id:guid}/corrections` 此前必返 500——`CorrectionRequest.TargetId` 是同列双外键（同时 FK 到 Bearings 与 Merchants 的多态引用，任何取值都至少违反其中一个），现移除两条外键与从未写入的 `BearingId`/`MerchantId` 影子列，`TargetType`/`TargetId` 仅保留索引；`CorrectionDto.targetDisplay` 改由查询处理器按 `targetType` 回查轴承型号 / 商家名称（原先恒为 GUID 串）。迁移基线重生成，仍为单条 `InitialCreate`（`20261209135927`）。端点数量不变 |
| v1.59.40 | 2026-12-09 | **意见反馈关闭原因**：`POST /api/admin/feedbacks/{id}/status` 新增可选 `reason`；`status=Closed` 时 `reason` 必填（1–500 字），关闭原因复用回复字段写入、状态置 Closed，并站内信 `feedback_replied` 通知提交人；其余状态忽略 reason。端点数量不变 |

---

## 1. 概述

OpenFindBearings.Api（以下简称 API）共注册 **169** 个端点，按职责划分为 7 组。

| 组 | 路由前缀 | 端点数量 | 认证策略 |
|---|---------|---------|---------|
| 公共 | `/api` | 13 | 全部匿名 |
| 移动端 | `/api/mobile` | 2 | 全部匿名 |
| 用户 | `/api/me` | 27 | Bearer（Authenticated 策略） |
| 站内信 | `/api/notifications` | 6 | Bearer（Authenticated 策略） |
| 入驻 | `/api/merchant` | 10 | Bearer（任意已登录用户） |
| 商家 | `/api/merchant` | 19 | Bearer（Merchant 策略，分组限流） |
| 后台管理 | `/api/admin` | 64 | Bearer（Admin 策略）+ RequirePermission |

---

## 2. 公共端点 `/api`（13 个）

组授权：`AllowAnonymous()`。

| 方法 | 路由 | 说明 | WithName |
|------|------|------|----------|
| GET | `/api/bearings/search` | 搜索轴承（无条件时返回空/全量分页，不再 400） | `SearchBearings` |
| GET | `/api/bearings/hot` | 热门轴承 | `GetHotBearings` |
| GET | `/api/bearings/{id:guid}` | 轴承详情 | `GetBearingById` |
| GET | `/api/bearings/{id:guid}/interchanges` | 轴承替代品列表 | `GetBearingInterchanges` |
| GET | `/api/bearings/{id:guid}/merchants` | 轴承在售商家（反向查询，支持 onlyOnSale 与分页） | `GetMerchantsByBearing` |
| GET | `/api/brands` | 品牌列表 | `GetAllBrands` |
| GET | `/api/bearing-types` | 轴承类型列表 | `GetAllBearingTypes` |
| GET | `/api/merchants/search` | 搜索商家 | `SearchMerchants` |
| GET | `/api/merchants/{id:guid}` | 商家详情 | `GetMerchantById` |
| GET | `/api/merchants/{id:guid}/bearings` | 商家在售轴承（支持 dataSource 和 onlyOnSale 参数） | `GetMerchantBearings` |
| POST | `/api/sms/send-code` | 发送短信验证码（Identity 项目提供） | `SendSmsCode` |

> v1.14.0 说明：`POST /api/merchant/apply` 已由"预留"转为正式实现，归入第 4 章"商户入驻"端点组（需登录），不再列于公共组；公共组 14 → 13。

> `GET /api/merchants/{id}/bearings` 支持以下查询参数：
> - `dataSource`：可选值 `Manual`（默认）、`Crawler`。未传时按 Manual 优先展示
> - `onlyOnSale`：可选值 `true`、`false`（默认）。设为 `true` 时仅返回在售记录

> `GET /api/bearings/{id:guid}/merchants` 支持以下查询参数：
> - `onlyOnSale`：可选值 `true`、`false`（默认 `true`）。设为 `true` 时仅返回在售商家
> - `page` / `pageSize`：分页参数（默认 page=1、pageSize=20）

---

## 3. 移动端点 `/api/mobile`（2 个）

组授权：`AllowAnonymous()`

| 方法 | 路由 | 说明 | WithName |
|------|------|------|----------|
| GET | `/api/mobile/config` | 移动端配置（含站点名称/备案号/客服联系方式/媒体源 base） | `GetMobileConfig` |
| GET | `/api/mobile/version/check` | 版本检查（SemVer 比较 + 通道 stable/beta，见下方 v1.17.0 / v1.59.39 说明） | `CheckVersion` |

> v1.17.0 说明：
> - `GET /api/mobile/version/check` 支持 `currentVersion` / `platform` 查询参数。版本号按 **SemVer 2.0** 比较（NuGet.Versioning）：先比核心号（`1.0.1-rc.1 > 1.0.0-rc.12`），核心相同再比 prerelease（`rc.12 > rc.1`），`v` 前缀自动剥离；解析失败退化为"字符串不等即提示更新"兜底。
> - 服务端版本配置读取 `Mobile.{platform}.Version`，回退 `Mobile.AppVersion`（同理 MinVersion / ForceUpdate / DownloadUrl / UpdateMessage 五键族）。`Mobile.DownloadUrl` 是 APK 下载**目录**（以 `/` 结尾，K3s 自建静态服务 `https://<your-bff-domain>/dl/`），客户端按 `app-v<版本>-<ABI>.apk` 拼文件名；GitHub Release 为拉取源（服务器 CronJob 同步），不直接面向用户分发。
> - 五键由 SeedData 播种，存量库经 `EnsureConfigKeysAsync` 启动时幂等补全（无 EF 迁移）。发布新版流程（v1.18.0 起为集群拉取式）：Publish Release（规范 tag `vX.Y.Z[-rc.N]`）→ Taro CI 构建 APK 传 Release（跨境推包/写库步骤已删除）→ K3s CronJob `openfindbearings-apk-sync` 每晚 4 点（北京时间）拉最新规范版本分包（sha256 校验、`-c` 断点续传 + shell 重试循环抗链路抖动），两包齐备才改写 `Mobile.AppVersion`、写固定模板 `Mobile.UpdateMessage`，并清理历史版分包只留当前版；拉不完不宣告、下轮续传。Admin 系统配置页仅作手动兜底。
> - v1.19.0 媒体：图片不再由 BFF 逐字节代理，改独立 nginx 媒体服务在 `<your-bff-domain>/media/**` 直出。`GET /api/mobile/config` 响应含 `mediaBaseUrl`（读 `Mobile.MediaBaseUrl`，如 `https://<your-bff-domain>/media`，末尾无斜杠）。**媒体 URL 契约：库内一律存相对键**（`/images/...` 爬虫、`/uploads/...` 用户上传、`/avatars/presets/...` 预置），host 由客户端 `getMediaBase()` 拼（可被 `mediaBaseUrl` 运行时覆盖）；上传端点（头像/商户 Logo/执照）返回相对键。换域名/切对象存储只需改 `Mobile.MediaBaseUrl`，库内键不变。预置头像打包进 Taro 客户端本地，不经服务器。
> - **v1.59.39 预览体验计划（更新通道）**：`GET /api/mobile/version/check` 新增可选查询参数 `channel`（`stable` 默认 / `beta`，其他值一律按 stable）；`beta` 时最新版本优先读 `Mobile.AppVersion.Beta`，未配置（空值）回落 `Mobile.AppVersion`，稳定用户不受影响。`MinVersion` / `ForceUpdate` / `DownloadUrl` / `UpdateMessage` 始终读稳定版键，预发布版本不参与强制更新。新增配置键 `Mobile.AppVersion.Beta`（SeedData 播种、默认空值）；`apk-sync` CronJob 按 Release tag 分流：预发布（tag 含 `-rc.`）写 Beta 键，**若尚未发布过正式版（`Mobile.AppVersion` 为空或本身也是 rc），稳定键同步升到该 rc**——没有正式版时稳定用户同样应拿到最新 rc；正式版（无 `-rc.`）写 `Mobile.AppVersion` 并刷新 `Mobile.UpdateMessage`，Beta 键保持不动。清理历史分包时预发布场景同时保留稳定版包。BFF `/mobile/version/check` 透传 `channel`；Taro「关于」页「检查更新」下方新增「加入预览体验计划」开关（本地存储，默认关，开启后启动/手动检查均走 beta 通道）。

---

## 4. 入驻端点 `/api/merchant`（11 个）

组授权：`RequireAuthorization()`（任意已登录用户即可，非 Merchant 策略）。

| 方法 | 路由 | 说明 | WithName |
|------|------|------|----------|
| POST | `/api/merchant/apply` | 提交入驻申请（mode=self 自助新建 / mode=claim 认领爬虫商家；申请人成为该商户管理员）。**v1.15.0**：mode=self 撞名命中可认领商户返回 HTTP 409 + `code=MERCHANT_CLAIMABLE_EXISTS`（携 `existingMerchantId/existingName`，供前端引导改认领），命中已认证/已认领返回 400。**v1.20.0**：`companyName`（营业执照企业名称）必填，空值返回 400。**v1.22.0**：`type` 升必填；`licenseUrl` 废弃，改 `documents[]`（`{type,fileUrl}`，矩阵：全类型必 1 营业执照、`AuthorizedDealer` 另必 2 品牌授权书，生产厂家选传 3 厂房照），缺失返回 400 | `ApplyMerchant` |
| GET | `/api/merchant/application` | 查询当前用户在各商户的入驻进度（待审核/已生效/已拒绝）。**v1.15.0**：返回项新增 `logoUrl`（供移动端 TabBar/商户切换器显示当前商户头像） | `GetMerchantApplication` |
| POST | `/api/merchant/nominate` | 提名他人为管理员（模式 B，建 Draft 商户 + Nomination 邀请；发起人默认入伙为员工） | `NominateMerchant` |
| POST | `/api/merchant/nominate/{code}/accept` | 被提名人接受提名并补全资料（Draft → Pending；手机号取自 JWT 防冒领）。**v1.20.0**：`companyName` 必填（合并后仍为空返回 400）；**v1.22.0**：补资料须随单 `documents[]`（必含营业执照，被提名商户为授权经销商时另需品牌授权书）；接受成功经 `NominationAcceptedEvent` 向发起人发站内信 | `AcceptNomination` |
| GET | `/api/merchant/claimable` | **v1.25.0 全量发现搜索**：关键词匹配的非草稿商户（含已入驻/审核中/已认证），每项带 `isClaimable`（未认证+无在职成员+无提名锁定）/`isMine`（当前用户在职成员）/`statusText`（可认领/我的商户/已入驻/审核中/已认证），Taro 在搜索阶段即阻断重复新建；支持 keyword/page/pageSize | `GetClaimableMerchants` |
| GET | `/api/merchant/nominations/pending` | 按当前登录用户手机号匹配待我接受的管理员提名邀请 | `GetPendingNominations` |
| GET | `/api/merchant/{merchantId:guid}/application` | **v1.21.0** 查询单个入驻申请详情（被拒重提表单预填数据源）：返回全量可编辑资料 + status/rejectReason/applicationMode；调用者须为该商户在职成员，否则 404（不泄露存在性）。**v1.22.0**：返回补 `documents[]`（材料类型/URL/状态/驳回意见），重提页"缺什么补什么"回显 | `GetMerchantApplicationDetail` |
| POST | `/api/merchant/{merchantId:guid}/resubmit` | **v1.21.0** 被拒后修改资料重新提交（Suspended→Pending 重走审核）：仅 `Suspended` 且调用者是在职 MerchantAdmin；渠道限 self/claim（nomination/None 拒绝）；`name`/`companyName` 必填（400）、名称/信用代码改撞他人 400（查重排除自身）；字段级合并更新（未提交项保留原值）+ `Merchant.Resubmit()` 清驳回原因。**v1.22.0**：请求体 `licenseUrl`→`documents[]`，矩阵按"存量已批准材料+本次新提交"合并判定（缺什么补什么） | `ResubmitMerchantApplication` |
| POST | `/api/merchant/{merchantId:guid}/delete-application` | **v1.21.0** 删除被驳回的入驻申请：仅 `Suspended` 且调用者是在职 MerchantAdmin；分支清理与撤回同构（`ApplicantApplicationCleanup` 共用）——Self 硬删商户+成员、Claim 解除认领人退回认领池、Nomination/None 拒绝 | `DeleteMerchantApplication` |
| POST | `/api/merchant/{merchantId:guid}/withdraw` | **v1.16.0** 申请人自助撤回待审核的入驻申请：仅 `Status=Pending` 且调用者是该商户在职 MerchantAdmin（申请人本人）可执行；按 `ApplicationMode` 分支清理——self 硬删商户+全部成员行、claim 软移除认领人成员并 `RevertClaimedToCrawler`（来源退回 Crawler、渠道归 None，重新进入认领池）、nomination/None 抛"该申请暂不支持自助撤回"。业务校验失败均映射 400 | `WithdrawMerchantApplication` |
| POST | `/api/merchant/{merchantId:guid}/close` | **v1.30.0** 商户自助关店：任一在职管理员发起；claim/提名已有→解除归属回公海（商品/证照/成员/邀请/纠错全清，Contact 隐私止血，DataSource 回 Crawler+Status→Pending）；self/提名新建→直接删除。幂等可重入，409/400 透传守卫原因 |
| POST | `/api/merchant/{merchantId:guid}/verify-request` | **v1.24.0** 商户主动申请认证（仅该商户在职管理员）：按材料矩阵即时校验（与 Admin 认证同口径），不齐 400 透传缺项引导；通过置 `VerifyRequested=true` 供 Admin 队列优先处理，重复提交幂等，Admin 认证后自动清除 | `RequestMerchantVerify` |

---

## 5. 用户端点 `/api/me`（27 个）

组授权：`RequireAuthorization("Authenticated")`

| 方法 | 路由 | 说明 |
|------|------|------|
| GET | `/api/me/profile` | 获取个人资料 |
| PUT | `/api/me/profile` | 更新个人资料 |
| POST | `/api/me/deactivate` | 注销当前账户（v2.14.0：唯一管理员商户拦截守卫、成员/邀请/申请/通知清理、Identity 禁用吊销、30 天冷静期后匿名化） |
| POST | `/api/me/avatar` | 上传头像（jpg/png/webp，≤2MB） |
| GET | `/api/me/roles` | 获取当前用户角色列表 |
| GET | `/api/me/permissions` | 获取当前用户权限键列表 |
| GET | `/api/me/summary` | 我的页角标汇总 `{ benefitCount }`（生效中权益数；v1.59.35 移除待发货订单数） |
| GET | `/api/me/privacy-consent` | 隐私同意状态 `{ policyVersion, consentedVersion, consentedAt, needsConsent }`（v1.59.37） |
| POST | `/api/me/privacy-consent` | 记录隐私同意（版本号以 `Privacy.PolicyVersion` 配置为准，写入 UTC 时间） |
| GET | `/api/me/preferences` | 应用偏好 `{ homeMode, pushEnabled }`（未设置返回 null，v1.59.38） |
| PUT | `/api/me/preferences` | 保存应用偏好（homeMode 仅 normal/simple/smart，非法 400；只更新传入字段） |

### 5.1 收藏夹

| 方法 | 路由 |
|------|------|
| GET | `/api/me/favorites/bearings` |
| POST | `/api/me/favorites/bearings/{id}` |
| DELETE | `/api/me/favorites/bearings/{id}` |
| GET | `/api/me/favorites/bearings/{id}/check` |

### 5.2 关注商家

| 方法 | 路由 |
|------|------|
| GET | `/api/me/follows/merchants` |
| POST | `/api/me/follows/merchants/{merchantId:guid}` |
| DELETE | `/api/me/follows/merchants/{merchantId:guid}` |
| GET | `/api/me/follows/merchants/{merchantId:guid}/check` |

### 5.3 浏览历史

| 方法 | 路由 |
|------|------|
| GET | `/api/me/history/bearings` |
| POST | `/api/me/history/bearings/{bearingId:guid}` |
| GET | `/api/me/history/merchants` |
| POST | `/api/me/history/merchants/{merchantId:guid}` |
| DELETE | `/api/me/history/bearings/{id:guid}` |
| DELETE | `/api/me/history/merchants/{id:guid}` |
| DELETE | `/api/me/history/clear` |

### 5.4 纠错

| 方法 | 路由 |
|------|------|
| GET | `/api/me/corrections` | 获取当前用户的纠错列表 |
| POST | `/api/me/bearings/{bearingId:guid}/corrections` |
| POST | `/api/me/merchants/{merchantId:guid}/corrections` |

### 5.5 意见反馈（v1.59.5）

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `/api/me/feedback/images` | 上传反馈附件（multipart，字段名 `file`，jpg/png/webp、≤5MB），返回相对媒体键 |
| POST | `/api/me/feedback` | 提交反馈：`category`（0 建议/1 问题/2 举报/3 其他）、`content`（5–1000 字）、`imageUrls`（≤3，须为本端点上产出的路径）、`contact`（选填） |
| GET | `/api/me/feedback` | 我的反馈分页（含状态与管理员回复） |

- 每日提交上限取 `Business.FeedbackDailyLimit`（默认 5，0=不限），按业务日界（`BusinessClock`）统计。
- 提交时 `ClientInfo` 由服务端取 `User-Agent` 写入，前端不传，避免伪造。

---

## 6. 站内信端点 `/api/notifications`（6 个）

> v1.20.0 新增组。站内信为写扩散模型（Notifications 表，每收件人一行），由领域事件订阅者写入：
> 入驻审核通过/拒绝（通知商户在职管理员）、提名被接受（通知发起人）。
> 时间字段一律 UTC ISO 8601（带 Z），展示层转换本地时区。

| 方法 | 路径 | 说明 |
|------|------|------|
| GET | `/api/notifications` | 收件箱分页列表，`unreadOnly/page/pageSize` 查询参数，返回 Paged |
| GET | `/api/notifications/unread-count` | 未读条数 `{ count }`（TabBar 角标轮询） |
| POST | `/api/notifications/{id:guid}/read` | 标记单条已读；非本人收件箱内通知返回 404 |
| POST | `/api/notifications/read-all` | 全部未读置已读，返回 `{ affected }` |
| DELETE | `/api/notifications/{id:guid}` | 删除单条（v1.27.0，硬删仅本人；消息中心左滑删除） |
| DELETE | `/api/notifications/read` | 清空全部已读（v1.27.0，未读保留；返回 `{ affected }`） |

---

## 7. 商家端点 `/api/merchant`（25 个）

组授权：`RequireAuthorization("Merchant")`。商家端点不通过 RequirePermission 校验，通过 ICurrentUserService 限定操作到当前商户范围（X-Merchant-Id 或首个在职成员商户）。

### 7.1 店铺管理

| 方法 | 路由 | 管理员 | 员工 |
|------|------|--------|------|
| GET | `/api/merchant/profile` | 可查看 | 可查看 |
| PUT | `/api/merchant/profile` | 可操作 | 拒绝 |
| POST | `/api/merchant/documents` | 可操作 | 拒绝 |
| POST | `/api/merchant/logo` | 可操作 | 拒绝 |

> v1.22.0：原 `POST /api/merchant/license` 泛化为下述三端点。

**v1.22.0 证照材料三端点**（原 `POST /api/merchant/license` 泛化，`LicenseVerification`→`MerchantDocument`）：

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `/api/merchant/documents` | multipart + form 字段 `type`（1/2/3），即时建待审记录进"商户文档审核"队列（入驻后换证/补材料通道）；同类已批准/待审执照防重复提交；绑定 `X-Merchant-Id` |
| GET | `/api/merchant/documents` | 当前商户全部材料与审核状态（信息维护页证照区数据源）；绑定 `X-Merchant-Id` |
| POST | `/api/merchant/documents/upload` | 材料文件预上传，只落盘返回 `{url}` 不建记录——入驻申请随单材料"先传后随单提交"通道 |

备注：`POST /api/merchant/documents`、`POST /api/merchant/documents/upload`、`POST /api/merchant/logo` 使用 `.DisableAntiforgery()`。

> v1.15.0 变更：`GET /api/merchant/profile` 改按 `X-Merchant-Id` 当前商户上下文定位（原按"首个在职成员"，多商户下读写错位）；`PUT /api/merchant/profile` 补 `IsMerchantAdmin` 校验（原仅成员即可）。`POST /api/merchant/logo` 上传 Logo（jpg/png/webp，≤2MB）落 `wwwroot/uploads/merchants/logo`，仅返回相对 URL，DB 写入由 `PUT /profile` 带 `logoUrl` 完成。

### 7.2 成员管理

| 方法 | 路由 | 管理员 | 员工 |
|------|------|--------|------|
| GET | `/api/merchant/staff` | 可查看 | 可查看 |
| POST | `/api/merchant/staff` | 可操作 | 拒绝 |
| DELETE | `/api/merchant/staff/{userId:guid}` | 可操作 | 拒绝 |
| POST | `/api/merchant/members/{userId:guid}/suspend` | 可操作 | 拒绝 |
| POST | `/api/merchant/members/{userId:guid}/activate` | 可操作 | 拒绝 |
| PUT | `/api/merchant/members/{userId:guid}/role` | 可操作 | 拒绝 |
| GET | `/api/merchant/staff/invitations/pending` | 本人 | 本人 |
| POST | `/api/merchant/staff/invitations/{invitationId:guid}/accept` | 本人 | 本人 |
| POST | `/api/merchant/staff/invitations/{invitationId:guid}/decline` | 本人 | 本人 |
| POST | `/api/merchant/staff/invitations/{invitationId:guid}/revoke` | 可操作 | 拒绝 |

> v1.14.0 说明：suspend（停用成员，保留关系但无操作权限）/ activate（恢复成员）/ role（变更 MerchantAdmin/MerchantStaff 角色）为新增端点，管理端操作均以 `permissionService.IsMerchantAdmin()`（查成员表 + 当前商户上下文）为准；移除最后一个 Active 管理员被守卫拦截。

> v1.25.0 说明（员工邀请确认制）：`POST /api/merchant/staff` 对已注册用户不再静默拉入，改为创建 `StaffInvitation(Type=Staff)` 待确认邀请并发站内信（响应 message 透传"邀请已发送，对方同意后加入"或"该用户已是…在职成员"）；未注册用户走原邀请码+短信/邮件通道。被邀人侧三端点（pending/accept/decline）以 JWT `phone_number`/`email` claim 服务端匹配"非空且相等"（不接受自报联系方式，排除 null==null 穿透），accept 建成员行并通知发起人；revoke 限该商户在职管理员。`GET /api/merchant/staff` 合并 `Status=Invited` 邀请行（`invitationId` 供撤销，成员行 `id` 为 Guid.Empty）。依赖 Identity 新增服务间端点 `GET /api/users/by-phone|by-email`（此前恒 404 是"添加成员无反应"根因）。

### 7.3 评价管理

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `/api/merchant/reviews/{id:guid}/reply` | 回复本商户收到的评价（v1.59.38）：仅评价所属商户的在职成员（`X-Merchant-Id` 上下文），正文 1~200 字，一评一回复可覆盖修改，回复后站内信通知评价人 |

### 7.3 商品管理

| 方法 | 路由 | 管理员 | 员工 |
|------|------|--------|------|
| GET | `/api/merchant/bearings` | 可查看 | 可查看 |
| POST | `/api/merchant/bearings` | 可操作 | 可操作 |
| PUT | `/api/merchant/bearings/{id:guid}` | 可操作 | 可操作(仅自己添加的) |
| POST | `/api/merchant/bearings/{id:guid}/onshelf` | 可操作 | 可操作 |
| POST | `/api/merchant/bearings/{id:guid}/offshelf` | 可操作 | 可操作 |
| POST | `/api/merchant/bearings/batch` | 可操作 | 可操作 |

---

## 8. 后台管理端点 `/api/admin`（78 个）

组授权：`RequireAuthorization("Admin")`。所有端点通过 `RequirePermission("bearing.xxx")` 或 `RequireRole("SuperAdmin,Admin")` 控制访问。

### 8.1 仪表盘

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/dashboard/stats` | `dashboard.view` |

### 8.2 轴承管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/bearings` | `bearing.view` |
| POST | `/api/admin/bearings` | `bearing.create` |
| PUT | `/api/admin/bearings/{id:guid}` | `bearing.edit` |
| POST | `/api/admin/bearings/{id:guid}/images` | `bearing.edit` |
| DELETE | `/api/admin/bearings/{id:guid}` | `bearing.delete` |
| PUT | `/api/admin/bearings/{id:guid}/restore` | `data.restore` |
| DELETE | `/api/admin/bearings/{id:guid}/hard` | `data.harddelete` |
| GET | `/api/admin/bearing-leads` | `bearing.view` |
| POST | `/api/admin/bearing-leads/{id:guid}/ignore` | `bearing.edit` |
| POST | `/api/admin/bearing-leads/{id:guid}/restore` | `bearing.edit` |

### 8.3 品牌管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/brands` | `bearing.view` |
| POST | `/api/admin/brands` | `bearing.create` |
| PUT | `/api/admin/brands/{id:guid}` | `bearing.edit` |
| DELETE | `/api/admin/brands/{id:guid}` | `bearing.delete` |
| PUT | `/api/admin/brands/{id:guid}/restore` | `data.restore` |
| DELETE | `/api/admin/brands/{id:guid}/hard` | `data.harddelete` |

### 8.4 轴承类型管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/bearing-types` | `bearing.view` |
| POST | `/api/admin/bearing-types` | `bearing.create` |
| PUT | `/api/admin/bearing-types/{id:guid}` | `bearing.edit` |
| DELETE | `/api/admin/bearing-types/{id:guid}` | `bearing.delete` |
| PUT | `/api/admin/bearing-types/{id:guid}/restore` | `data.restore` |
| DELETE | `/api/admin/bearing-types/{id:guid}/hard` | `data.harddelete` |

### 8.5 商家管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/merchants` | `merchant.view` |
| GET | `/api/admin/merchants/{id:guid}` | `merchant.manage` |
| POST | `/api/admin/merchants` | `merchant.manage` |
| PUT | `/api/admin/merchants/{id:guid}` | `merchant.manage` |
| DELETE | `/api/admin/merchants/{id:guid}` | `merchant.manage` |
| PUT | `/api/admin/merchants/{id:guid}/restore` | `data.restore` |
| DELETE | `/api/admin/merchants/{id:guid}/hard` | `data.harddelete` |
| POST | `/api/admin/merchants/{id:guid}/approve` | `merchant.verify` |
| GET | `/api/admin/merchants/{id:guid}/members` | `merchant.verify`（**v1.59.38**：成员与用户信息，Admin 成员管理页） |
| POST | `/api/admin/merchants/{id:guid}/members` | `merchant.verify`（**v1.59.38 恢复**：平台兜底指定/恢复成员） |
| POST | `/api/admin/merchants/{id:guid}/verify` | `merchant.verify` |
| POST | `/api/admin/merchants/{id:guid}/reject` | `merchant.verify` |

> `GET /api/admin/merchants` 支持查询参数：keyword（名称/公司名搜索）、city、type（MerchantType）、verifiedOnly（仅认证商家）、status（MerchantStatus：0=Active、1=Suspended、2=Pending、3=Draft）、excludeCrawler（bool，排除爬虫来源商家，仅显示入驻申请商家）、includeDeleted、page、pageSize。

> v1.14.0 说明：
> - `POST /api/admin/merchants/{id}/approve`：审核通过入驻申请，商户 Pending → Active 生效（补齐原缺失的审核门）；与 verify 认证分离。
> - `POST /api/admin/merchants/{id}/members`：平台指定商户成员（商户无在职管理员等异常时兜底指定/恢复成员，已存在成员行则恢复/改角色，否则新建；复用 merchant.verify 权限）。
> - `POST /api/admin/merchants/{id}/verify` 仅标记商户为已认证，不再清除爬虫 MerchantBearing 数据。

> v1.20.0 说明：
> - `approve`/`reject` 增加并发守卫：商户当前状态非 Pending（另一管理员已先处理）时返回 **409** ProblemDetails，`code=MERCHANT_ALREADY_PROCESSED`、`currentStatus` 携带实际状态，Admin 前端据此提示并刷新列表。
> - 两操作成功后经领域事件（`MerchantApprovedEvent`/`MerchantRejectedEvent`）向商户在职管理员写站内信（见第 6 组）。
> - `GET /api/admin/merchants` 列表项与 `GET /api/admin/merchants/{id}` 详情响应补 `applicationMode`（入驻渠道）、`submittedAt`（提交时间）、`rejectReason`（拒绝原因）三字段；同时修复列表项 `status` 恒为空的映射缺陷。

### 8.6 证照材料管理（v1.22.0 由"营业执照管理"泛化，路由 `/licenses/*`→`/documents/*`）

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/documents/pending` | `merchant.verify` |
| POST | `/api/admin/documents/{id:guid}/approve` | `merchant.verify`（仅批准该条材料，**不再自动认证**——认证改走 verify 按材料矩阵口径） |
| POST | `/api/admin/documents/{id:guid}/reject` | `merchant.verify`（v1.22.0 起 body 可带 `reason`） |
| GET | `/api/admin/merchants/{id:guid}/documents` | `merchant.verify`（**v1.22.0 新增**：审批抽屉"申请材料"区数据源，全状态材料） |

### 8.7 纠错管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/corrections` | `correction.review` |
| POST | `/api/admin/corrections/{id:guid}/approve` | `correction.review` |
| POST | `/api/admin/corrections/{id:guid}/reject` | `correction.review` |

### 8.8 用户角色管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| POST | `/api/admin/users/{userId:guid}/roles` | `user.manage` |
| DELETE | `/api/admin/users/{userId:guid}/roles/{roleName}` | `user.manage` |

### 8.9 角色管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/roles` | `role.manage` |
| GET | `/api/admin/roles/all` | `role.manage` |
| POST | `/api/admin/roles` | `role.manage` |
| DELETE | `/api/admin/roles/{id:guid}` | `role.manage` |
| POST | `/api/admin/roles/{id:guid}/permissions` | `role.manage` |
| GET | `/api/admin/roles/{id:guid}/permissions` | `role.manage` |

### 8.10 权限管理

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/permissions` | `role.manage` |
| POST | `/api/admin/permissions` | `role.manage` |
| PUT | `/api/admin/permissions/{id:guid}` | `role.manage` |
| DELETE | `/api/admin/permissions/{id:guid}` | `role.manage` |

### 8.11 审计日志

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/audit-logs` | `audit.view` |

### 8.12 系统配置

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/config` | `system.view` |
| PUT | `/api/admin/config/{key}` | `system.manage` |
| GET | `/api/admin/config/price` | `system.view` |

### 8.13 意见反馈（v1.59.5）

| 方法 | 路由 | RequirePermission |
|------|------|-------------------|
| GET | `/api/admin/feedbacks` | `feedback.view` |
| POST | `/api/admin/feedbacks/{id:guid}/reply` | `feedback.edit` |
| POST | `/api/admin/feedbacks/{id:guid}/status` | `feedback.edit` |

- `GET /api/admin/feedbacks`：`status`（Pending/Processing/Resolved/Closed）、`category`（Suggestion/Bug/ContentReport/Other）、`keyword`（内容或联系方式）、`page`、`pageSize`；返回提交人昵称与**脱敏手机号**（前 3 后 4）。
- `POST .../reply`（body `{ "reply": "..." }`，1–500 字）：写入回复并把状态置为 `Resolved`，同时发 `feedback_replied` 站内信；已回复的反馈不能再退回 `Pending`。
- `POST .../status`（body `{ "status": "Processing" }`）：仅分诊流转，不发通知。
- v1.59.40：`POST .../status` 新增可选 `reason`；`status=Closed` 时 `reason` 必填（1–500 字），关闭原因复用回复字段写入、状态置 `Closed`，并站内信 `feedback_replied` 通知提交人；其余状态忽略 `reason`。

---

## 9. 寻货端点 `/api/sourcing`（11 个）

| 方法 | 路径 | 说明 | 鉴权 |
|---|---|---|---|
| GET | /demands | 寻货大厅分页（型号关键词 + 品牌/地区筛选；登录者带 isMine；v1.46.0 输出 publisherMerchantId/publisherMerchantName/publisherType；v1.54.0 输出 visibility 与 isPrivate） | 匿名 |
| GET | /demands/{id:guid} | 寻货详情（v1.57.0 删除 `publisherContact`：商家任何情况下拿不到需求方号码；响应含 `contactUnlockedAt`/`selectedResponseId`/`canFeedback`/`myFeedback`；v1.57.1 `myFeedback` 增 `note`＝未计分原因。访客与非受邀非应答方只见应答数） | 登录可选 |
| POST | /demands | 发布寻货（免费 3 条/日，超限 NEED_POINTS 协议 + usePoints 重提交，硬上限 10；v1.46.0 同版追加：请求体可选 merchantId=商户名义发布，在职成员校验前置不耗额度；v1.51.0：响应回传匹配家数，v1.54.0 更名为 `notifiedMerchantCount`=本次实际推送的认证商家家数，0=仅进大厅等应答；v1.54.0：请求体 `visibility`（0公开/1邀请）+ `invitedMerchantIds`（邀请收件人，空=全部匹配的认证在售商家）取代原 `targetMerchantId`；邀请勾选 ∩ 认证在售匹配，交集空则拒绝；v1.59.0 起改为逐家校验「已认证 + 启用 + 非发布人在职商户」，不再要求在售，非法项点名报错） | 登录 |
| POST | /demands/{id:guid}/publish-public | 转为公开（v1.54.0：发布人把进行中的邀请单放开为公开，需求进大厅人人可见可应答；已是公开或已结束的不予受理；不追加通知） | 登录 |
| POST | /demands/{id:guid}/respond | 商户应答（v1.45.0 多行标书：请求体 `items[]` 每行型号必填+可引在售商品，说明 remark 整份必填，至少一行；一商户一需求单条可更新=整份替换行；免费 20/日超限花积分，硬上限 50；v1.57.3 自交易守卫：发布人本人、发布商户本身、发布人属应答商户在职成员一律 400） | 登录+商户 |
| DELETE | /demands/{id:guid}/respond | 撤销应答（v1.8.2 起软取消：仅待处理可撤，撤后置 Cancelled 保留行、退出比价与"是否已应答"判定并可重新应答；仅本人+在职成员，当日额度不退还） | 登录+商户 |
| POST | /demands/batch-delete | 批量删除寻货（v2.12.0 列表多选：软删终态单，仅经办人本人，进行中拒删计 skipped） | 登录 |
| POST | /demands/{id:guid}/select | 选定应答（关闭需求、其余置未选中；v1.57.0 起单向解锁——只向需求方下发商家联系方式并写 `ContactUnlockedAt`，商家永远拿不到需求方号码） | 登录+发布人 |
| POST | /demands/{id:guid}/cancel | 取消寻货（软关闭，通知全体应答者） | 登录+发布人 |
| GET | /my/demands | 我发布的寻货（v1.46.0 同版追加：只含个人名义单——商户名义归 merchant/demands） | 登录 |
| GET | /merchant/demands | 商户名义发布的寻货列表（v1.46.0 同版追加：商户工作台"寻货管理-我发布的"，当前商户全状态单+经办人，在职成员均可见） | 登录+商户 |
| GET | /my/responses | 当前商户的应答记录（v1.45.0 透出 `items` 多行型号） | 登录+商户 |
| GET | /quota | 额度聚合（发布/应答免费额度、今日已用、硬上限、积分单价、余额——额度条数据源，v1.35.0） | 登录 |
| GET | /my-offering | 我的在售同款（当前商户对该型号的在售/补货中条目，应答表单预填数据源，v1.37.0） | 登录+商户 |
| GET | /opportunities | 需求信号（商户在售型号中被寻货且未应答的聚合清单，反向导购横幅数据源，v1.37.0） | 登录+商户 |

## 10. 积分端点 `/api/points`（4 个）

| 方法 | 路径 | 说明 | 鉴权 |
|---|---|---|---|
| GET | /account | 余额/累计/连签天数 | 登录 |
| POST | /checkin | 每日签到（阶梯 [2,3,4,5,5]） | 登录 |
| GET | /transactions | 收支明细分页 | 登录 |
| GET | /tasks | 赚分任务清单（启用规则+完成态：daily 看今日/once 看历史；含今日次数与上限，v1.34.0） | 登录 |

## 11. 端口配置

| 环境 | HTTP | HTTPS |
|------|------|-------|
| 开发 | 5183 | 7183 |
| 生产 | 8080 | — |

---

## 12. 健康检查端点

| 端点 | 说明 | 检查项 |
|------|------|--------|
| `/health` | 详细 JSON 健康检查，K8s 就绪探针使用 | 数据库（含）+ 内存 + 磁盘 |
| `/healthz` | 纯文本健康检查 | 同上 |
| `/health/live` | K8s 启动与存活探针 | 无（只判进程是否可响应） |
| `/health/ready` | K8s 就绪探针（排除数据库标签） | 内存 + 磁盘 |

> v1.59.9 起 `/health` 不再包含跨服务检查项 `external_api`（原探测 Identity）；探针分层见文档头部变更说明。

---

## 本版增量（v1.40.0）：成就/商城/工会经济端点（22 个）

### 成就（/api/achievements，登录用户）
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/achievements/wall | 成就墙（定义+本人解锁态与进度） |
| GET | /api/achievements/me | 我的已解锁徽章排 |
| GET | /api/achievements/merchants/{id} | 商户徽章排（商户详情信任信号，仅已解锁） |
| GET | /api/achievements/merchant-wall?merchantId= | 商户成就墙（商家维度全目录+本店进度，仅本店在职成员；v1.59.23） |
| GET | /api/admin/achievements | Admin 成就目录全量（system.manage） |
| PUT | /api/admin/achievements/{id} | Admin 编辑成就（分值/阈值/称号/启停，system.manage） |

### 商城（/api/mall 用户 + /api/admin/mall 管理）
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/mall/items | 商城目录（生效价/闪购态/库存/礼品归属商户名+本人余额） |
| POST | /api/mall/redeem | 虚拟权益兑换（body: itemId/targetRef/requestId/useTreasury；金库通道仅商户管理员） |
| GET | /api/mall/orders | 我的兑换记录分页（即时生效，无物流态） |
| GET | /api/admin/mall/items | 目录全量含停用（system.manage） |
| PUT | /api/admin/mall/items/{id} | 编辑商品（价格/闪购窗口 UTC/库存/上下架，system.manage） |

---

## 本版增量（v1.41.0）：M2 工会等级与福利卡

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/points/guild-buff | 工会福利卡：成员最佳工会等级/被动加成清单/升级提示（散人 rank=0 空清单） |

> 变更字段：/api/merchant/treasury 响应新增 grade/gradeDisplay；商户详情 DTO 新增 GradeDisplay（入驻/认证/活跃供给/金牌）。无新表新列，三阈值配置键（Business.GuildPremiumOnSaleMin/GuildGoldOnSaleMin/GuildGoldTreasuryMin）并入迁移 AddMerchantTreasury 种子。端点总数 189→190。

---

## 本版增量（v1.42.0）：M3 商家集体任务与排行 + 术语统一（承《11-积分体系设计 v2.6.0》）

> 术语统一：原"工会"全链路改名"商家"。/api/points/guild-buff -> /api/points/merchant-buff（响应字段 guildId/guildName -> merchantId/merchantName），
> 三阈值配置键 Business.Guild* -> Business.Merchant*（AddMerchantTreasury 未发布种子直接改）。

| 方法 | 路径 | 说明 |
|---|---|---|

> 新表 MerchantTaskDefinitions / MerchantTaskCompletions（迁移 AddMerchantTasks，含三条任务种子 + merchant_task 发放规则种子）；
> 个人任务清单端点过滤集合新增 merchant_task（集体任务被动发放不进个人任务列表）。端点总数 190->195。

> v1.42.0 追加（商家主页批次）：GET /api/points/merchant-tasks 支持 ?merchantId=（校验请求者在职成员，防窥探他店任务板）；
> GET /api/merchants/{id} 响应新增 isMerchantMember/memberRole/completedTaskCount 三字段（登录透传身份，匿名保持缺省）。端点总数不变。

> v1.42.0 再追加（任务中心拆分+归属回溯）：GET /api/points/merchant-buff 与 /api/points/merchant-ranking 支持 ?merchantId=
> （商家管理页"本店视角"，校验在职成员）；商家详情 isMerchantMember 保留、memberRole 删除（角色走成员列表接口，详情不冗余）；
> 集体任务 corrections 指标改按成员任职区间 [JoinedAt,RemovedAt] 回溯计数（离职者在职贡献不丢，Rejoin 多段任职为已知盲区）。

---

## 本版增量（v1.48.0）：商家商品审核 + 状态统一 + 替代品三级治理（+13）

> v1.52.0 更新：本节 ③ 替代品三级治理中的 **`GET /api/admin/interchanges/pending`、`POST .../approve`、`POST .../reject`、`POST /api/merchant/interchanges`、`GET /api/merchant/interchanges` 五个端点已移除**（替代品字典化，见文末 v1.52.0 章节）；三级类型标签（标准等效/条件替代/仅供参考）与公域查询保留。

### 商家商品审核（/api/admin/merchant-bearings，merchant.verify）
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/admin/merchant-bearings/pending | 待审商品队列（审核位 reviewStatus=Pending） |
| POST | /api/admin/merchant-bearings/{id:guid}/approve | 审核通过（→已通过 + 出售中，公域可见） |
| POST | /api/admin/merchant-bearings/{id:guid}/reject | 审核驳回（附理由，商户可见、可改重提） |

### 商家商品状态契约（/api/merchant/bearings）
| 方法 | 路径 | 说明 |
|---|---|---|
| DELETE | /api/merchant/bearings/{id:guid} | 商家删除商品：出售中/补货中禁删（须先下架），其余状态物理删除 |
| POST | /api/merchant/bearings/{id:guid}/images | 追加实拍图（multipart `file`，≤3 张、单张 ≤5MB） |
| DELETE | /api/merchant/bearings/{id:guid}/images?url= | 删除指定实拍图（不删对象存储文件） |
| PUT | /api/merchant/bearings/{id:guid}/images/order | 重排实拍图（首项即首图，集合须与现有图片一致） |

> 图片口径（v1.59.4）：实拍图存 `MerchantBearings.ImageUrls`（`text[]`），只属于该商家的这件商品，不写型号主图；
> 商品已通过审核时改图/删图/换首图自动重新送审。DTO 的 `coverImageUrl` 为展示值：商家首图优先，回退 `Bearing.Image3DUrl → Image2DUrl`。

> 字段变更：`MerchantBearingDto` 由 `isOnSale`/`isRestocking`/`isPendingApproval`/`isFeatured`（后者僵尸字段，已删）收敛为
> `saleState`（0已下架/1出售中/2补货中）+ `reviewStatus`（0仓库中/1审核中/2已通过/3已驳回）。
> 商家"上架"语义改为：未经审核→提交审核（→审核中，公域暂隐），已通过→直接出售中。
> 公域三面（商城 feed `SearchMallFeedAsync`、轴承商家列表 `GetMerchantsByBearing`、店铺页 `GetMerchantBearingsByMerchant`）统一过滤 `reviewStatus=已通过 且 saleState∈{出售中,补货中}`。

### 替代品三级治理（/api/admin/interchanges，读 interchange.view / 写 interchange.manage）

> 权限（v1.53.0 起）：列表查询（GET）需 `interchange.view`；新建/编辑/删除（POST/PUT/DELETE）需 `interchange.manage`。此前借用 `merchant.verify`（认证审核语义），替代关系独立为主数据权限键后不再借用。权限目录 32→34 键，迁移 `AddInterchangePermissions`。

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/admin/interchanges | 替代关系列表（关键字/创建时间/来源过滤，分页） |
| POST | /api/admin/interchanges | 平台新建替代关系（源/目标型号 + 类型 + 置信度 + 双向，直接生效） |
| PUT | /api/admin/interchanges/{id:guid} | 编辑替代关系（类型/置信度/来源/备注/双向） |
| DELETE | /api/admin/interchanges/{id:guid} | 删除替代关系（物理删除） |
| ~~GET /api/admin/interchanges/pending~~ | **已于 v1.52.0 移除**（替代品字典化，无候选流） |
| ~~POST /api/admin/interchanges/{id:guid}/approve~~ | **已于 v1.52.0 移除**（同上） |
| ~~POST /api/admin/interchanges/{id:guid}/reject~~ | **已于 v1.52.0 移除**（同上） |

### 商家替代候选（/api/merchant/interchanges）

> **已于 v1.52.0 整组移除**（替代品字典化）：`POST /api/merchant/interchanges`（提交候选）、`GET /api/merchant/interchanges`（我的提交）。
> 商家/用户的参与通道改为**纠错**字段 `interchange`（详见文末 v1.52.0 章节）。

### 公域查询（变更）
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/bearings/{id:guid}/interchanges | 轴承替代品列表（v1.52.0 起返回全部生效关系——审核态已取消；返回含 `typeLabel` 的富 DTO） |

> 三级替代类型：`exact`=标准等效替代 / `conditional`=条件替代（需评估）/ `functional`=仅供参考（不进自动推荐）。
> 双向语义修复：查询改"源 ∪ 目标"合并，`isBidirectional=true` 的反向替代也可见（带方向标注）。
> 迁移 `AddBearingSaleReviewState`（商品两轴状态收敛 + 回填 + 删四旧列）、`AddInterchangeReview`（替代审核位，存量行默认已生效保持可见；**后者已由 v1.52.0 的 `RemoveInterchangeReview` 撤销**）。
> 配套文档：《15-数据状态设计 v1.3.0》《16-替代品治理设计 v2.0.0》。

---

## 本版增量（v1.49.0）：搜索—寻货—认证商家与数据可信联动（+2）

### 通知偏好（/api/notifications，登录用户）
| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/notifications/preferences | 读取通知偏好：渠道开关 + `smsGatewayReady`（短信网关就绪标记，未就绪前端隐藏短信开关） |
| PUT | /api/notifications/preferences | 更新通知偏好（sms/weChat/email 三项，null=不改；站内信恒开不在范围） |

### 寻货联动（/api/sourcing，登录用户）
| 方法 | 路径 | 说明 |
|---|---|---|
| POST | /api/sourcing/demands | 发布请求体加可选 `targetMerchantId`：定向询价（仅推目标商户、**不进公开大厅**） |
| GET | /api/sourcing/matched | 商家侧"为你匹配的寻货"：定向给我的 + 匹配我在售型号（bearingId 精确，回退型号文本）的进行中广播单 |

### 字段/契约变更（无端点数量变化）
| 对象 | 变更 |
|---|---|
| `GET /api/sourcing/demands/{id}` | 输出新增 `isTargeted`（定向单标记） |
| `BearingDto` | 新增 `DataSource`（Internet/OcrExtract/SeedData=仅供参考 → 前端标"参数来源：互联网 · 仅供参考"） |
| `BearingMerchantDto`（`GET /api/bearings/{id}/merchants`） | 新增 `IsVerified`（询价行动门"仅认证商家可询价"依据） |
| `MerchantDto`（公共查询） | **移除** `Phone/Mobile/Email`（电话单轨：号码只在寻货撮合达成后互给） |
| `MerchantDetailDto` | contact 改嵌套 `Contact`（仅本商户成员自看/工作台下发；公共查询不下发） |

> 发布即触达：新增领域事件 `SourcingDemandPublishedEvent` → 订阅者匹配"在售本轴承（公域可见）的认证商家"（定向单只推目标商户；
> 广播单无 `bearingId` 时**按型号文本精确匹配轴承主数据兜底**，故发现页直接发布亦能触达有货商家），
> 多渠道通知（站内信必发 + 短信/微信/邮件按用户偏好扇出，网关未就绪只记日志），限频 `Sourcing.NotifyMaxPerMerchantPerDay`（默认 3）。
> 深链修复：寻货通知 `bizType` 由字面量 `"SourcingDemand"` 改常量 `Notification.BizSourcingDemand`（`sourcing_demand`），前端消息中心路由到寻货详情。
> 应答分发：**商户名义**发布的寻货收到应答时通知该商户**全部在职成员**（此前仅经办人；站内信必发 + 外部按各自偏好），**个人名义**仅通知发布人。
> 预留 `MatchCompletedEvent`（撮合达成=互给电话，供后续交易域订阅；开源侧不含实现）。
> 迁移 `AddSourcingTargetMerchant`（SourcingDemands 加 `TargetMerchantId` + 索引）。
> 僵尸清理：删 `GetMerchantByUserIdQuery`/`GetMerchantByUserIdQueryHandler`；`MerchantExtensions.ToDetailDto` 移除仅用于屏蔽 contact 的 `isAuthenticated` 分支。
> 端点总数 189 → 191（"为你匹配"与通知偏好共 +2；明细以本表为准）。
> 配套文档：《搜索寻货与数据可信联动设计 v1.0.0》。

---

## 本版增量（v1.50.0）：仪表盘"新增"按来源拆分 + 商家入驻时间（端点数量不变）

> 仅新增/调整字段与查询参数，端点数量不变。

### 新增领域字段
| 对象 | 变更 |
|---|---|
| `Merchant.OnboardedAt` | 新增（`DateTime?`，UTC）：入驻生效时间，`Merchant.Approve()` 内 `??=` 幂等写入（Self/Claim/Nomination 三条入驻路径都经该方法；**认领既有互联网商户也能正确计时**）。迁移 `AddMerchantOnboardedAt`（加列 + 回填：`Status∈{Active,Suspended}` 且 `ApplicationMode≠None` 的行取 `CreatedAt`） |
| `MerchantDto.onboardedAt` | 下发入驻生效时间（null=尚未入驻） |

### 仪表盘统计（`GET /api/admin/dashboard/stats`，`dashboard.view`）
| 对象 | 变更 |
|---|---|
| `bearings.internetAdded` / `bearings.manualAdded` | 新增：轴承新增按来源拆分（`{ today, week, month }`）；互联网=`DataSource=Internet`，人工=非互联网 |
| `merchants.internetAdded` / `merchants.onboarded` | 新增：商家新增按来源拆分（`{ today, week, month }`）；互联网=`DataSource=Internet` 且 `CreatedAt≥起点`，入驻=`OnboardedAt≥起点`（**含认领既有商户**） |
| `merchants.onboardedCount` | 新增：已入驻商户数（`OnboardedAt` 非空），仪表盘卡片"已入驻"真值（此前误用 `verifiedCount`） |
| `interchanges` | 新增统计块：`totalCount` / `internetAdded` / `manualAdded`（`{ today, week, month }`）。**v1.52.0 删除 `pendingCount`**（无候选待审，恒为 0） |
| `periods` | 新增顶层对象 `{ today, weekStart, monthStart }`（业务日历 `yyyy-MM-dd` 起点），供前端图表下钻使用同一日界 |
| 移除 | `bearings.todayAdded/thisWeekAdded/thisMonthAdded`、`merchants.todayRegistered/thisWeekRegistered/thisMonthRegistered`（改由上述拆分字段承载） |

### 商品/商家列表查询参数（`GET /api/admin/merchants`，`merchant.view`）
| 参数 | 说明 |
|---|---|
| `verifiedOnly` | 认证筛选（v1.59.10 起双向）：`true`=仅已认证；`false`=仅未认证；不传=不限 |
| `registeredFrom` / `registeredTo` | 注册时间区间（业务日历 `yyyy-MM-dd`，两端含；按 `BusinessClock` 日界换算为 UTC 区间，上限取"次日零点不含"） |
| `onboardedFrom` / `onboardedTo` | 入驻时间区间（同上口径，过滤 `OnboardedAt`） |
| `internetSource` | 来源筛选：`true`=仅互联网来源；`false`=仅非互联网来源；不传=不限（来源拆分行下钻用） |
| `sortBy` | 取值新增 `onboardedat`（按入驻时间排序；`registeredat` 为注册时间） |
| `sortOrder` | 与 `sortBy` 搭配的 `asc`/`desc` |

> 口径说明：日期一律按业务日历（`BusinessClock`，默认 UTC+8）解释并由 **API 统一换算为 UTC 区间**，前端/Admin 不做时区自算。
> 用途：仪表盘拆两张图——**互联网新增**（爬虫/同步）与**人工新增**（平台维护 / 商家入驻），各含 轴承/商家/替代品 三系列；
> 点"商家"柱按 `periods` 起点下钻：互联网图 → `/Data/Merchants?dateField=registered&dateFrom=<起点>&sourceFilter=internet`，
> 人工图 → `/Data/Merchants?dateField=onboarded&dateFrom=<起点>`。
> 各实体来源口径：轴承=创建时 `DataSource`；商家=互联网为 `DataSource`，人工为**入驻生效**（含认领）；替代品=互联网为 `DataSource`（管线推送），人工为平台维护（Manual）。

### 轴承列表查询参数（`GET /api/admin/bearings`，`bearing.view`）
| 参数/字段 | 说明 |
|---|---|
| `createdFrom` / `createdTo` | 创建时间区间（业务日历 `yyyy-MM-dd`，两端含；同商家口径换算为 UTC 区间） |
| `internetSource` | `true`=仅互联网来源；`false`=仅非互联网来源；不传=不限 |
| `BearingDto.createdAt` | 新增：创建时间（UTC），轴承列表展示"创建时间"列 |

### 轴承图片维护（`POST /api/admin/bearings/{id:guid}/images`，`bearing.edit`，v1.59.3）
`multipart/form-data`，用于运营维护型号主图（认型号）；商家实拍图不在本端点范围，后续由商家商品资料维护。

| 表单字段 | 说明 |
|---|---|
| `image3D` / `image2D` | 可空；提供文件即替换对应槽位（JPG/PNG/WEBP，单张 ≤5MB） |
| `clearImage3D` / `clearImage2D` | `true` 清空对应槽位；与同槽位文件同时提交时以文件为准 |

> 至少提交一项变更，否则 400。文件写入 `uploads/bearings/{bearingId}/{slot}_{时间戳}.{ext}`（旧文件保留），成功后 `SetImages` 并标记 `DataSource=Manual`，互联网同步不会覆盖；响应返回两个槽位更新后的 URL（清空为 `null`）。

### 互联网数据与搜索结果分流（v1.59.6）
| 字段/端点 | 说明 |
|---|---|
| `MerchantDto.isInternetSource` / `MerchantDetailDto.isInternetSource` | `DataSource.SourceType=Internet` 即 true：无账号、未认证的公开抓取商家 |
| `MerchantDetailDto.contact`（互联网来源） | 非成员查看时下发；手机号、固话、联系人/邮箱/地址全部原样（v1.59.8 起手机不再脱敏），前端可直接拨打 |
| `BearingDto.verifiedMerchantCount`（`GET /api/bearings/search`） | 当前页按型号统计认证商家有货家数，口径同 `SourcingMatcher`；>0 前端给「寻货」，=0 仅标互联网数据 |
| `BearingMerchantDto.isInternetSource` / `contactPhone`（`GET /api/bearings/{id}/merchants`） | 互联网来源行标记 + 原样号码（无手机回退固话，v1.59.8 起不脱敏）；认证商家 `contactPhone` 恒 null |

> 展示口径：认证商家货源走寻货/邀请，撮合达成后互给号码；互联网来源数据如实公布但明确标注"互联网数据 · 未经平台核实"，不提供邀请入口，也不进商城。
### 替代品列表查询参数（`GET /api/admin/interchanges`，`interchange.view`）
| 参数 | 说明 |
|---|---|
| `createdFrom` / `createdTo` | 创建时间区间（业务日历 `yyyy-MM-dd`，两端含） |
| `internetSource` | `true`=仅互联网来源（数据管线批量）；`false`=仅非互联网来源（平台维护） |

> 三端下钻一致：轴承柱 → `/Data/Bearings?dateFrom=…&sourceFilter=internet|noninternet`；
> 替代品柱 → `/Interchanges?createdFrom=…&sourceFilter=internet|noninternet`；商家柱见上。
> 注：未启用互联网数据管线的部署，「互联网新增」系列恒为 0，仅「人工新增」有数据。

---

## 本版增量（v1.51.0）：寻货发布回传匹配家数（端点数量不变）

| 对象 | 变更 |
|---|---|
| `POST /api/sourcing/demands` 响应 | 由 `{ id }` 扩为 `{ id, matchedMerchantCount }`：本次发布**已匹配并推送**的认证商家家数（广播单按在售匹配口径、定向单=1、无匹配=0） |

> 背景：轴承详情此前只有「发起寻货」一个入口，用户看不出"有在售 → 直接推给这些商家"与"无在售 → 进大厅等应答"两条路径的差别，也看不出"在售"≠"可询价"。
> 口径统一：匹配逻辑抽为 `SourcingMatcher.GetMatchedMerchantIdsAsync`（公域可见在售本轴承 → 去重商户 → 仅认证商家；无 `bearingId` 时按型号文本精确匹配主数据兜底），
> 发布处理器（回传家数）与 `SourcingDemandPublishedNotificationHandler`（逐户推送）同源，保证"回传家数"与"实际推送对象"永远一致。
> 前端消费：Taro 发布页按家数差异化反馈（定向="已定向推送给该商家"；广播匹配>0="已通知 N 家认证商家"；=0="已进入寻货大厅"）；轴承详情按钮/路径说明文案按认证在售数自适应。
> 行为边界不变：广播单仍只有登录门槛（不加"仅认证在售才可发起"），触达范围仍固定为"在售本轴承的认证商家"（故无需再单独发一轮定向——一条广播即覆盖两条路径）。
> 配套文档：《搜索寻货与数据可信联动设计 v1.1.0》。

---

## 本版增量（v1.53.0）：替代关系独立权限键（端点数量不变）

| 端点 | 原权限 | 现权限 |
|---|---|---|
| `GET /api/admin/interchanges` | `merchant.verify` | `interchange.view` |
| `POST /api/admin/interchanges` | `merchant.verify` | `interchange.manage` |
| `PUT /api/admin/interchanges/{id:guid}` | `merchant.verify` | `interchange.manage` |
| `DELETE /api/admin/interchanges/{id:guid}` | `merchant.verify` | `interchange.manage` |

> 背景：替代关系自 v1.52.0 起已是与轴承/品牌/型号同级的平台主数据（字典），继续借用 `merchant.verify`（认证审核语义）名实不符，且无法把"查看"与"维护"两档能力分别授予（如审计员只读看、操作员可维护）。
> 变更：目录新增 `interchange.view`（查看替代关系，`type.delete` 之后）、`interchange.manage`（维护替代关系），键数 32→34。
> 授权：Admin 全量；Operator 增 `interchange.view` + `interchange.manage`（18→20）；Auditor 增 `interchange.view`（11→12）；Individual 仍 0。
> 迁移：`AddInterchangePermissions`（幂等补插 2 键 + 按角色名子查询授权，Admin 全量 / Operator 查看 + 维护 / Auditor 仅查看；Down 先删授权再删键）。
> 配套文档：《16-替代品治理设计 v2.0.1》，Admin 侧《认证集成设计 v1.2.3》《Admin 总体设计 v1.7.3》《Admin 功能需求与后端服务映射 v1.43.0》。

---

## 本版增量（v1.54.0）：寻货公开 / 邀请（+1 端点）

| 端点 | 变更 |
|---|---|
| `POST /api/sourcing/demands` | 请求体 `targetMerchantId`（v1.49.0 引入）→ 改 `visibility`（0公开/1邀请）+ `invitedMerchantIds`（`uuid[]`，空=全部匹配的认证在售商家）；响应 `matchedMerchantCount` → **更名 `notifiedMerchantCount`**（语义：本次实际推送的认证商家家数；公开=匹配家数、邀请=勾选∩匹配家数、无匹配=0） |
| `POST /api/sourcing/demands/{id:guid}/publish-public` | **新增**：发布人把进行中的邀请单放开为公开（进大厅，人人可见可应答）；已是公开/已结束 → 400 |
| `GET /api/sourcing/demands`（大厅） | 只列 `Visibility=Public` 的公开单；邀请单不进大厅 |
| `GET /api/sourcing/demands/{id:guid}` | 邀请单仅发布人与收件商家可见（非收件商家 → 404）；输出加 `visibility`/`isPrivate`（`isTargeted` 弃用） |
| `GET /api/sourcing/my/demands`、`/merchant/demands`、`/matched`、`/opportunities` | 输出加 `isPrivate`；`/matched` 增列"点名邀请我的进行中单"（收件商家可见） |
| `GET /api/admin/sourcing/demands`、`/demands/{id:guid}` | 治理视图输出加 `isPrivate`/`invitedCount`（详情含 `invitedMerchantIds`），Admin 寻货管理列表/详情展示「发布方式」 |
| `GET /api/admin/sourcing/demands/{id:guid}`（v1.57.1） | 每次下发发布人手机号写审计 `Action=ViewPublisherContact`、`EntityType=SourcingDemand`、`EntityId=寻货单`；审计失败仅记警告，不影响详情返回。列表页不下发手机号，仅详情可见 |

> 背景：原 `targetMerchantId` 单字段同时承担"曝光范围"与"收件人"两个语义，且把"询价"抬成与寻货平级的单据类型；实际领域模型中价格只是应答行的可选字段、**选定**才是终局动作。v1.54.0 拆成两个正交轴。
> 领域事件：`SourcingDemandPublishedEvent` 改为携带**最终收件人集合**（`RecipientMerchantIds`），命令处理器解析一次（`SourcingMatcher` 匹配 ∩ 勾选），订阅者按集合逐户推送——从根上消除"回传家数"与"实际推送对象"漂移。
> 规则：无在售认证商家（匹配数为 0）时**强制公开**（邀请请求直接 400）；公开与邀请共用同一收件人基数（在售本轴承的认证商家）。
> 迁移：`AddSourcingVisibility`（加列 + gin 索引；存量 `TargetMerchantId` 非空行回填 `Visibility=1`、`InvitedMerchantIds=[该商户]`，随后删列）。
> 配套文档：《搜索寻货与数据可信联动设计 v1.2.0》《通知消息体系设计 v1.1.0》。

---

## 本版增量（v1.55.0）：邀请边界补全与契约纠正（端点数量不变）

| 端点 | 变更 |
|---|---|
| `POST /api/sourcing/demands/{id:guid}/respond` | **邀请守卫**：仅收件商家（发布时点快照命中）可应答/更新，其余商户报错；公开单不限制 |
| `GET /api/sourcing/demands/{id:guid}` | 可见性判定由"发布人本人 / 当前选中商户∈收件人"放宽为"发布商户在职成员（`viewerMerchantIds` 含 `PublisherMerchantId`）/ 任一收件商户在职成员"——修一人多商户深链与发布商户同事误 404；发布方视图（全量应答明细）随之放宽为发布方成员可见 |
| `POST /api/sourcing/demands` | 响应 `notifiedMerchantCount` → **更名 `recipientMerchantCount`**（收件人集合大小；实际投递还取决于收件商户是否有在职管理员）；`visibility` 枚举范围校验（非法值拒绝，原会生成"既不在大厅又不算邀请"的幽灵单）；公开单携带 `invitedMerchantIds` → 400（不再静默忽略）；解析收件人与"无人可邀/勾选无效"校验提到额度评估（NEED_POINTS 确认框）之前；商户名义发布排除发布商户自己 |
| `GET /api/sourcing/opportunities`、`/matched` | 本商户"可匹配型号"改走新增 `IMerchantBearingRepository.GetMatchableByMerchantAsync`（审核通过 且 出售中/补货中 且 未停用）——与原 `SourcingMatcher` 口径一致（原用只在售口径，补货中商家被通知却在聚合面看不到）；`/matched` 邀请单**优先参与截断**（`OrderByDescending(IsPrivate)` 后按时间，原按时间取 50 可能把较早邀请单挤出） |
| `DELETE /api/sourcing/demands/{id:guid}/respond` | 撤回应答同步递减 `SourcingDemand.ResponseCount`（原残留计数会让该单在 `/matched`、`/opportunities` 的"尚无人应答"判定中永久消失） |
| `GET /api/admin/sourcing/demands`、`/demands/{id:guid}` | 治理输出补 `publisherMerchantId`/`publisherMerchantName`/`publisherType`（Admin 列表发布人列标注商户名义，详情加行） |

> 匹配口径（`SourcingMatcher`）：改为复用实体 `MerchantBearing.IsPubliclyVisible`（审核通过 且 出售中/补货中 且 未停用）与商户 `Status = Active`（原只判 `IsVerified`），并支持排除指定商户。
> 通知（详见《通知消息体系设计 v1.2.0》）：**邀请单豁免** `Sourcing.NotifyMaxPerMerchantPerDay` 日限频——受邀是发布人点名勾选、受众可控，"受邀必达"优先；公开保持限频以抑制刷屏。
> 配套文档：《搜索寻货与数据可信联动设计 v1.3.0》《通知消息体系设计 v1.2.0》《移动端登录与商户入驻设计 v1.7.39》《BFF API 端点说明 v1.8.3》。

---

## 本版增量（v1.56.0）：寻货边界收口（端点数量不变）

| 端点 | 变更 |
|---|---|
| `POST /api/sourcing/demands/{id:guid}/publish-public` | **转公开差集补发通知**：放开为公开后，按"当前匹配集合（`SourcingMatcher`，排除发布商户） − 原 `InvitedMerchantIds`"的**差集**发布 `SourcingDemandPublishedEvent`（收件人 = 差集；差集为空则一条不发）。语义 = 放开后新纳入的有货认证商家同样被告知，而已收到过邀请通知的原收件人绝不二次打扰。原实现放开后不发事件，新匹配商家只能靠大厅/机会信号被动发现，与"发布即公开会通知"口径不一致 |
| `POST /api/sourcing/demands` | **发布幂等**：读可选 `Idempotency-Key` 请求头（`PublishDemandCommand.IdempotencyKey`）；幂等检查**先于一切副作用**——命中"同发布人同 key"的既有单时直接返回原单（`id` + `recipientMerchantCount`；公开单按匹配口径现算、邀请单取快照家数），不重复建单、不重复扣分。落库：`SourcingDemands.IdempotencyKey`（可空，限 100 字）+ 过滤唯一索引 `UX_SourcingDemands_Publisher_IdemKey`（`IdempotencyKey IS NOT NULL`）。扣分幂等键由 `null` 改为客户端 key（`sourcing_publish_bonus` 流水据此拦截重复扣分） |
| `POST /api/sourcing/demands/{id:guid}/respond` | **扣分幂等键确定性化**：`sourcing_respond_bonus` 的 bizId 由 `null` 改 `sourcing_respond:{demandId}:{merchantId}`——一商户一需求终身只可能在首次创建时扣一次（重复应答走更新分支），并发重复提交也被流水键拦截 |
| `DELETE /api/sourcing/demands/{id:guid}/respond` | **撤销改软取消**：由物理删行改为聚合 `SourcingResponse.Cancel()` 置 `SourcingResponseStatus.Cancelled`（4），同步递减 `ResponseCount`（v1.55.0 修正保留）。撤销后退出比价与"是否已应答"判定、可重新应答；**当日应答额度与"每日三件套"应答项不回退**（行仍在，兑现"撤-重答不绕额度"承诺）。重新应答走 `Revive()` 复用原行（守 `(DemandId, MerchantId)` 唯一约束、不重复占额度/扣分） |
| `GET /api/admin/sourcing/demands`、`/demands/{id:guid}` | **治理视图含软删单**：列表查询改传 `includeDeleted: true`（原硬排除 `IsDeleted`，发布人撤销的终态单从管理员视野消失），列表行与详情均输出 `isDeleted` |
| `GET /api/points/merchant-grade?merchantId=`、`POST /api/sourcing/demands/{id}/respond`（发布方视图实力摘要） | **在售口径统一**：商家等级"在售商品数"由 `GetOnSaleByMerchantAsync`（仅出售中）改为 `GetMatchableByMerchantAsync`（出售中/补货中 = 公域可见），`MerchantGradeService` 与 `GET /api/points/merchant-grade` 同步；应答实力摘要 `onSaleCount` 改用 `CountPubliclyVisibleAsync`。此前同一商家可能"被寻货通知却不算入等级在售" |

> 迁移：`AddSourcingIdempotency`（`SourcingDemands` 加 `IdempotencyKey`（可空，100 字）+ 过滤唯一索引 `UX_SourcingDemands_Publisher_IdemKey`）；`SourcingResponseStatus.Cancelled=4` 为枚举新增，DB 列（int）不变、无需列迁移（存量无 4 值）。
> 口径说明：① 通知恒按事件携带的收件人集合投递（订阅者不自行匹配），故差集补发只需构造集合；② 幂等保证"重复提交不重复建单/扣分"，同 key 高并发下后到请求可能撞唯一索引报错（不会产生重复单或重复扣分）；③ 成就仪表 `listing_count`（货架满满）**保持现货口径**，不随等级在售口径放宽（历史进度已按现货回填，改口径会凭空白送勋章）。
> 配套文档：《寻货功能设计 v1.8.2》《通知消息体系设计 v1.3.0》《数据状态字段设计 v1.4.0》《积分体系设计 v2.14.0》《BFF API 端点说明 v1.8.4》《移动端登录与商户入驻设计 v1.7.40》《Admin 功能需求与后端服务映射 v1.46.0》。

---

## 本版增量（v1.57.2）：寻货术语统一（无契约变更）

| 位置 | 变化 |
|---|---|
| 文档/注释 | 「公开招标 / 邀标」统一为「公开 / 邀请」；删除"招投标、开标前撤标、中标"等类比措辞（平台不是招投标系统） |
| 枚举 | `SourcingVisibility.Public=0` / `Invited=1` 不变，仅注释改词 |
| 端点/字段/权限 | 无变化；已对接客户端无需改动 |

> 历史版本归档（v1.57.1 及更早）按规则保留原文，不改写术语。

---

## 本版增量（v1.57.3）：自交易封堵（无表结构变更）

| 位置 | 变化 |
|---|---|
| `SourcingMatcher.GetMatchedMerchantIdsAsync` | 第 7 参数由 `Guid? excludeMerchantId` 改为 `IReadOnlyCollection<Guid>? excludeMerchantIds`；匹配集排除"发布人在职全部商户 + 商户名义发布的商户"，一人多商户不再互相通知 |
| `POST /api/sourcing/demands` |  invite 分支错误文案区分两种：勾选含自家店铺 → "不能邀请自己所在的商户，请重新选择"；无可邀请商家 → "当前没有可邀请的在售认证商家（自己的店铺不能邀请），请改为公开" |
| `POST /api/sourcing/demands/{id:guid}/respond` | 新增三条守卫：发布人本人（`PublisherUserId == 当前用户`）、发布商户本身（`PublisherMerchantId == 请求商户`）、发布人是应答商户在职成员 → 均 400，拒绝自交易 |
| `POST /api/sourcing/demands/{id:guid}/publish-public` | 差集补发同口径排除发布人全部在职商户，不给自己发通知 |

> 无迁移：仅匹配口径与守卫逻辑调整。存量已存在的自应答数据（历史脏数据）不回溯清理，选中与回执流程对其仍有反刷校验兜底。

---

## 本版增量（v1.58.0）：商家牌级 180 天有效期制

| 端点 / 位置 | 变化 |
|---|---|
| `GET /api/points/merchant-grade?merchantId=` | **有效期字段**：删除 `windowDays`，改 `periodDays`（一期天数，默认 180）；新增 `requiredDeals`（保住当前牌级所需本期成交，普通/铜牌为 0）、`periodStartAt`/`periodEndAt`（本期起止，普通档为空）、`downgradeTo`（到期将降到的档位，按当前进度预演）。`dealCount` 语义改为"本期成功撮合次数"，`onSaleCount` 仍为实时公域在售 |
| `GET /api/points/merchant-grade/rules` | **新增（匿名）**：返回 `periodDays`/`graceDays`/`onSaleMin`/`silverDealMin`/`goldDealMin` 与 `tiers[]`（`rank`/`name`/`requiredOnSale`/`requiredDeals`/`upBonus`/`note`）。阈值全部取自 SystemConfig，Admin 调整后规则页自动跟随 |
| `GET /api/admin/merchants`（`MerchantDto`） | 新增 `gradePeriodStartAt`/`gradePeriodEndAt`/`gradeGraceUntil`，供 Admin 牌级页展示有效期与在售保级状态 |
| `POST /api/admin/merchants/{id}/grade` | 人工调级成功后按新档位重发一期有效期；未认证商户授予铜牌及以上仍返回 400 |
| `MerchantGrade` 枚举 | `Registered` → `Ordinary`（值仍为 1）；`Unknown=0/Ordinary=1/Bronze=2/Silver=3/Gold=4` 单调；显示名 普通/铜牌/银牌/金牌 |
| 后台任务 | 新增 `MerchantGradeSweepJob`：每日 03:00（UTC+8）扫描在职商户，结算到期续期/降档、在售不足降级、到期前 7 天提醒 |

> 迁移：`AddMerchantGradePeriod`（`Merchants` 加 `GradePeriodStartAt`/`GradePeriodEndAt`（timestamptz，可空）+ 对已定级商户幂等回填 `now` 至 `now + 180 天`）。仅 `db_api`，不触碰 `db_sync`/`db_raw`/`db_identity`。
> 定级规则：升级/续期即重发一期（续期起点取原到期日 + 180 天，巡检延迟不漂移）；期内成交达到下一档且认证、在售达标立即升级；到期按本期成交保留能支撑的牌级，零成交降至铜牌并续期；在售连续不足超过 `MerchantGradeGraceDays`（默认 15）直接降普通。
> 不参与定级：商家金余额、终身累计成交、登录活跃度。商家金只作升档礼与经营支出，不回流定级。
> 配套文档：《等级玩法设计 v1.3.0》《BFF API 端点说明 v1.8.8》《Admin 功能需求与后端服务映射 v1.48.0》《移动端登录与商户入驻设计 v1.7.45》。

---

## 本版增量（v1.59.0）：型号线索 + 邀请放宽（+3 端点）

| 端点 / 位置 | 变化 |
|---|---|
| `GET /api/admin/bearing-leads` | **新增**（`bearing.view`）：参数 `status=pending\|ignored\|resolved`（缺省=全部）、`keyword`（型号模糊，按小写去重键匹配，大小写不敏感）、`page`/`pageSize`（兜底 1/20）。返回 `{ items[], totalCount, page, pageSize }`，item 字段：`id`/`partNumber`/`brand`/`occurrenceCount`/`source`/`sourceText`/`firstSeenAt`/`lastSeenAt`/`status`/`statusText`；`status=resolved` 为计算态（型号库存在同型号，含软删） |
| `POST /api/admin/bearing-leads/{id:guid}/ignore` | **新增**（`bearing.edit`）：置 `IsIgnored=true` 并记录操作人与时间；忽略后不再出现在待建档列表，出现次数仍继续累加 |
| `POST /api/admin/bearing-leads/{id:guid}/restore` | **新增**（`bearing.edit`）：取消忽略，回到待建档 |
| `POST /api/sourcing/demands`（邀请分支） | **邀请口径放宽**：`invitedMerchantIds` 非空时不再与"该型号在售匹配集"取交集，改为逐家校验「已认证 + 启用（`Status=Active`）+ 非发布人在职商户」，非法项一次性点名报错（`以下商家不可邀请：XX（未认证）、YY（自己所在的商户）`）；单次收件人上限 50 家（v1.59.2）；勾选为空仍按全部匹配解析，空勾选且匹配为 0 才 400 |
| `POST /api/sourcing/demands`（发布） | **线索记录**：`bearingId` 为空且型号库无同型号时，原子 upsert `BearingLeads`（`ON CONFLICT (PartNumberKey)` 累加次数、刷新最近时间、补写品牌）；写入失败只记警告日志，不影响发布 |
| `POST /api/sourcing/demands/{id:guid}/respond` | **线索记录**：型号行 `bearingId` 为空且型号库无同型号时同上（含新建、更新、复活三条路径） |
| 新表 `BearingLeads` | `PartNumber`/`PartNumberKey`（唯一 `UX_BearingLeads_PartNumberKey`）/`Brand`/`Source`（0 发布 1 应答）/`OccurrenceCount`/`FirstSeenAt`/`LastSeenAt`/`IsIgnored`/`IgnoredAt`/`IgnoredByUserId`；索引 `LastSeenAt`、`OccurrenceCount` |

> 迁移：`AddBearingPartNumberLeads`（仅 `db_api` 建表 + 索引，不触碰 `db_sync`/`db_raw`/`db_identity`）。
> 兼容性：新增端点与新增表，既有请求/响应字段不变；旧客户端邀请提交的"有货商家集合"仍全部通过校验。
> 配套文档：《寻货功能设计 v1.10.0》《数据状态字段设计 v1.7.0》《通知消息体系设计 v1.4.3》《BFF API 端点说明 v1.8.13》《Admin 功能需求与后端服务映射 v1.49.0》。

---

## 本版增量（v1.59.18）：分享素材（+2 端点）

**动机**：分享入口需要二维码与海报形态（名片、包装、展台物料）。素材生成依赖中文字体与图片合成，属平台素材能力，统一放 API，BFF 只做转发；产物落对象存储便于缓存与后续 CDN。

### 新增端点（匿名）

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | /api/share/qr | `type=bearing\|merchant`、`id={guid}`、可选 `src`；返回二维码 PNG，内容为 `${Share:H5BaseUrl}/s/{type}/{id}`（轴承带 `view=supply`） |
| GET | /api/share/poster | 同参数；返回海报 PNG（1080x1440），命中对象存储缓存直接返回 |

- 来源白名单：`app` / `h5` / `weapp` / `qr` / `poster`，非法值分别回落 `qr` 与 `poster`
- 海报元素：商家=Logo（缺省首字色块）+ 名称 + 认证标识 + 牌级 + 在售/粉丝数 + 二维码；轴承=平台主图 + `型号 · 品牌` + 类型与尺寸 + `N 家认证商家真实有货`（N>0 才显示）+ 二维码
- 字体：容器内 `Noto Sans CJK SC`（SIL OFL 1.1），开发机回退雅黑/苹方

### 配套变更

| 位置 | 变更 |
|---|---|
| `IObjectStorageService` | 新增 `DownloadAsync(key)`，LocalFile 与 MinIO 两种实现同步补齐 |
| 配置 | 新增 `Share:H5BaseUrl`（生产由 ConfigMap 注入，开发为 `http://localhost:10086`） |
| Dockerfile | 基础镜像安装 `fonts-noto-cjk` |

> v1.59.19 变更（海报排版）：商家海报中 Logo 与名称间距过小，名称及后续元素整体下移 30px；分隔线、二维码、底部文案同步下移，不改接口参数与缓存键。

## v1.59.20

- 海报底部平台名改读配置 Branding:PlatformName（缺省 OpenFindBearings）：原为代码常量，开源/扩展版共用一份镜像时无法按站点改署名。

## v1.59.21

- 海报落款平台名改读系统配置 Site.PlatformName（Admin 系统配置页可改，默认 OpenFindBearings）；撤销上一版读 Branding:PlatformName 环境变量的做法，避免运维改 ConfigMap。
## v1.59.22

- `GET /api/bearings/{id}/merchants` 的商家项新增 `stockDescription`、`minOrderDescription`、`priceUpdatedAt`（迁移 `AddMerchantBearingPriceUpdatedAt` 纯加可空列）。`priceUpdatedAt` 仅在报价文本实际变化时刷新，供型号详情展示「报价更新于」，与 `updatedAt`（任意字段变更）区分。
---

## 附录：商户联系方式历史数据回填（v1.59.28）

受 ContactInfo 位置传参缺陷影响，历史上通过入驻申请（self/claim/提名）创建的商户可能出现：`Email` 列存的是地址、`Address` 为空、`QQ` 列存的是邮箱。修复后新数据不再错位，存量按下述 SQL 回填（先备份或先在只读环境跑 SELECT 核对命中行数）：

```sql
-- 1) 邮箱列存的是地址（不含 @ 且长度 > 8）：挪回 Address，清空 Email
UPDATE "Merchants"
SET "Address" = "Email", "Email" = NULL
WHERE "Email" IS NOT NULL AND "Email" NOT LIKE '%@%' AND length("Email") > 8
  AND ("Address" IS NULL OR "Address" = '');

-- 2) QQ 列存的是邮箱（含 @）：挪回 Email，清空 QQ
UPDATE "Merchants"
SET "Email" = "Contact_QQ", "Contact_QQ" = NULL
WHERE "Contact_QQ" IS NOT NULL AND "Contact_QQ" LIKE '%@%'
  AND ("Email" IS NULL OR "Email" = '');
```
