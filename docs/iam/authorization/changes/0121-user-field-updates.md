# 0121 字段写入与 IAM 表单接入

## 变更背景

按[实施批准](0002-implementation.md)及[工单 21](../../../../.scratch/iam-authorization/issues/21-user-field-updates.md)，现有更新契约无法区分未提交与显式清空，表单完整回填可能覆盖受限字段。

## 变更内容与范围

受控试点在 IAM 用户管理列表、详情、编辑引入字段读写能力。服务端检查实际提交的字段，保留未提供的值，拒绝整次越权写入并记录原因。IAM Admin 使用服务端展示能力，禁止掩码回填。复用已有授权执行和用户业务规则。

## 不涉及范围

不放宽原有用户管理权限、角色分配双权限、管理员保护和管理委派。不切换全部角色，不改其他应用或生产授权，不操作共享数据库。

## 影响分析

更新接口保留既有显式字段的业务约束，省略字段改为保留原值。仅用已批准的 IAM、Framework 公开能力，前端经 HTTP 交互。

## 已确认测试边界

按[规格测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T13 通过隔离宿主、真实网关及 IAM 管理 HTTP 验证试点配置、列表与详情、部分修改、混合越权、原值回读、审计与强制权限。浏览器验证列、控件和实际提交内容，不依赖私有方法或数据库表。T21 构建受影响工程并执行架构检查、专项测试及前端类型检查、测试与构建。

## 最终实施结果

按工单范围接入用户列表、详情和更新的服务端字段授权，保留管理委派、原有内置权限、角色分配双权限和管理员保护。读取与写入选项按角色和用途独立配置。使用已有授权范围数据保存写入选项，无需新表或全量迁移。

### 试点边界

使用隔离环境的发布凭据登记用户资料用途，角色功能配置来自 IAM 管理接口。未发布时原用户列表与更新保持既有授权，新详情关闭。已发布后不得从客户端选择旧路径，取消功能、撤销字段和停用入口均在下一次独立请求生效。角色范围按目标用户主组织、用户 ID 与已有管理委派共同限制。保留工单 39 的离线候选编码隔离。

### 红绿记录

- T13 [UserFieldTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Users/UserFieldTests.cs) 的第一个网关用例首次仅提交姓名期望 204，实际 400。更新 DTO 记录每个 setter 的执行，用户领域服务从同一个被跟踪的用户补齐省略项。再次执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~UserFieldTests`，1/1 通过。姓名单独提交后电话和邮箱都未变化，清空姓名 400，显式清空手机号成功。
- T13 第二个用例从[用户资料清单](../user-profiles.json)和角色保存入口设置权限，通过网关、直连和应用服务核对同一用户。首次编译缺少 IUserAppService.GetAsync（CS1061）。

  补齐用户详情与角色写入选项后，构建提示 AdminAccess 实现的默认参数缺失（CS7036）。补齐调用方操作名和可选目标，执行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~Published_profiles`，1/1 通过。仅授新功能、未授 IAM.Users 时网关 403、业务请求 0。姓名、手机号混合越权及原值与空值提交均拒绝，读回结果只含正常修改，拒绝审计有 UserFieldWriteDenied 且无原手机号。追加独立写权限后可清空，移除后下一次请求不可读写。验证仅使用隔离环境。

- T13 [IAM Admin 用户页](../../../../apps/iam-admin/tests/users.test.mjs)新增用例。旧表格未展示 138****5678，匹配断言失败。接入按本页实际列、详情与编辑独立读取、隐去不可编辑字段和只发送变更字段后，执行 `corepack pnpm exec node --test --test-name-pattern=试点用户 tests/users.test.mjs`，1/1 通过。编辑仅发送姓名。再次打开被拒时不保留上次详情，也无法确认。

- T13 [角色业务功能](../../../../apps/iam-admin/tests/role-features.test.mjs)把读写授权与版本冲突放在同一流程。新增独立写入授权回填断言，首次实际有 0 个电话写入选项，期望 1。增加复选框和按功能、范围过滤的提交逻辑。

  同步工单 29 基线 `0a52f01`。角色保存保留受益人资格与共享策略检查，并向领域服务传入独立写入项。前端在应用根目录用 Node 24.19.0、pnpm 10.33.4 离线冻结安装。类型检查已通过，角色写入授权及冲突重试的浏览器用例已通过。

- `corepack pnpm typecheck` 退出码 0，`corepack pnpm test` 47/47 通过、0 跳过。覆盖原有新增、编辑、分页与异常恢复，组织角色、委派、独立角色写入选项、试点列表与表单。浏览器通过拦截 HTTP 模拟网关专项已验证的响应字段，仅后端专项使用真实网关。
- T21 在 `apps/iam-admin` 执行 `corepack pnpm build` 成功。后端在 `aspnet-core` 执行 `dotnet test framework/test/Nexus.Application.Tests --no-restore -m:1 --filter FullyQualifiedName~Authorization` 通过 7/7，`dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 159/159。同步工单 41 基线 `1d4ea1b`。
- T13 在试点网关用例中加入本人受益角色的反例。保持功能、用途和读取级别，单独增加电话写入时，首次预期 403、实际 204。工单 29 的 `RoleFeatures.MayExpand` 现同时检查新增的字段写入。测试还核对拒绝后角色版本未变。

### 最终验证

- 在 `1d4ea1b` 运行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1`，IAM 测试工程及依赖成功。保留原有 PositionApiTests.cs 第 67 行 CS8604 警告。
- 对构建产物运行 `dotnet vstest`，16/16 通过。包含 UserFieldTests、IAM 架构、用户列表和编辑校验、双权限两种授权顺序、30 次请求内读取、直连操作、管理委派分页及商品字段和编辑范围专项。本人添加手机写入返回 403，角色版本保持不变。检查本次控制台输出也未出现原号码。
- 未触及生产、共享数据库或存量角色。为避免新增接口绕开原逻辑，试点前不开放详情，试点更新要求目标有有效主组织。已在[当前试点说明](../field-permission.md#用户资料试点)列明。
- 在同步后工作树用 `dotnet test test/Nexus.Architecture.Tests --no-build -m:1` 复核架构规则，159/159 通过。对 9 份变更文档的 219 个仓库相对链接、锚点和示例 JSON 做静态检查，未发现错误。
