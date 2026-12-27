# 0103 原工单 18 的桌面双选与首次兑换过期联调

## 变更背景

[原工单 18](../../../../.scratch/ai-assistant/issues/18-file-launch.md)的[既有隔离验收](0099-integration.md)分别验证了双选预览、单选跳转与可控时间下的截止条件。按[增量规格](../../../../.scratch/ai-file-qa/spec.md)的 T11 补验桌面恰好双选时的地址和范围，以及经过真实 SSO 后首次兑换达到两分钟的拒绝行为。

## 变更内容与范围

仅扩充[原版行预览浏览器用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePreviewBrowserTests.cs)及隔离测试夹具，复用[启动契约](../file-launch.md)和已确认的观察入口。

- Chrome 从 File Admin 选择两个明确版本，核对首次跳转只传本次签发的不透明标识，助手的仅选中资料、问答与预览对应所选版本。
- 在新的浏览器上下文经真实 IAM 登录，仅控制隔离助手的启动时钟。首次兑换达到截止时，核对 HTTP 拒绝、页面提示重选、无可恢复的新会话、无资料读取或模型调用。用同一用户已兑换的启动标识作对照。

## 影响分析

沿用 GET /api/file/qa/files、POST /api/file/assistant-launches、内部 POST /internal/ai/file-launches、POST /api/ai/file-qa/launches/redeem 和本人会话读取。沿用隔离角色、网关与服务复核、逐版许可和受控模型。无新增入口、依赖、清单或授权变化。

## 不涉及范围

不改业务实现、两分钟有效期、登录时钟、生产配置、权限、接口、ADR 和历史记录。不接入企业资料，不扩大首批验收范围。原工单仅在 Comments 末追加复验证据，保留勾选、状态和依赖。

## 最终实施结果

在 `537d90d9` 的实现上补验。同步集成分支至 `a97465b6` 时仅增加评审文档。[浏览器夹具](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/AiBrowserFixture.Preview.cs)记录到达 File 内部文件接口的请求次数。[隔离助手宿主](../../../../nodejs/services/ai-api/test/file-launch.mjs)通过启动存储已有的时钟参数读取本次夹具专用的毫秒时间。未设置时沿用系统时间，不修改数据库，不等待两分钟。

初次构建发现新增选择列表变量与原预览拒绝用例局部变量重名，改名后用 .NET SDK 10.0.107 构建 IAM 集成工程通过，零警告、零错误。按[原版行预览](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#原版行预览)启用 Chrome。接入隔离时钟前，桌面双选和问答已通过，第二个浏览器上下文首次兑换实际返回 200，触发预期 409 的过期断言。

接入时钟后，过期拒绝、重选和未新增读取或模型调用均符合预期。首次对照检查将已提问的页面地址与仅带会话标识的地址比较，页面还包含分支参数。改为直接比较首次和重试兑换响应中的会话标识并重新构建。

Node 24.19.0 下在本工单树完成冻结离线安装、`pnpm --filter @nexus/ai-api build`、`pnpm --filter @nexus/ai-api typecheck`、`pnpm check:deps` 和隔离宿主语法检查。四个站点使用相同源码构建产物的独立副本，已逐目录比对。IAM 契约、文件启动与披露清单脚本均通过。

最终用例首次运行等待 Markdown 引用 60 秒超时，未到过期检查。保留原断言、构建和等待上限，按下方命令在 `aspnet-core/` 重跑，`FilePreviewBrowserTests` 通过 1/1，零跳过，耗时 8 分 10 秒。

```bash
DOTNET_PROCESSOR_COUNT=2 NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 \
  dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~Gateway.FilePreviewBrowserTests.'
```

- 1366 × 860 桌面选择 sample.txt V3 和 pump.md V1。跨站地址仅有 `?launch=<uuid>`，无 Referer。助手的“仅选中资料”与 File Admin 顺序一致，提问提交 `selectedOnly` 和同序的两组文件、版本标识。原版行预览与撤权断言通过。
- 新的浏览器上下文经 IAM 登录后选 V3。签发时固定启动时钟，在首次兑换请求发出前推进 120 秒，返回 409 Reselect，只有错误码和关联号。助手清除参数并提示返回 File Admin 重选，无文件名、范围栏和提问框。该页面此时在 `/api/ai/` 下仅调用兑换接口，未发起另询最新、个人会话或全局检索。
- 换请求号重试仍返回 409 Reselect，无会话标识。两次拒绝没有新增 File 内部文件请求或受控模型调用。同一用户重兑先前成功的双选标识返回 200，与首次兑换的会话标识相同。由公开兑换行为核对过期标识未绑定可恢复会话。

以上结果仅对应 `a97465b6` 加本次测试增量。后续同步至 `33cb827a` 的私有附件、稳定清单及相关授权、页面和测试装配变更不在本次运行内，需按新集成构建另验。
