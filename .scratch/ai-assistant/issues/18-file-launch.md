Status: ready-for-agent
Blocked by: 12, 17

# 18: 从 File Admin 发起提问

**What to build**

从 File Admin 带版本进入助手，失效时重选。桌面与 H5 均支持启动回跳，手机独立选资料见工单 54，引用阅读见工单 50。

Phase 2 · 规格用户故事 1、2、3、4、7 · 验收 T11

**外部前置条件**　File Admin 及其可信后端须支持传递选定文件和版本，双方需确认短期启动上下文契约。仅有浏览器传参时不得开放跨应用启动。 缺失时将相应联调记为 BLOCKED。

**不涉及范围**　重新上传已有文件、内嵌助手或放宽逐文件授权。

## 验收条件

- [ ] Integration Test · 从 File Admin 选择两个明确版本，经过 SSO 进入助手。浏览器仅传短期不透明启动标识，桌面和小屏均显示可核验的文件、版本与范围。
- [ ] Integration Test · 替换用户、来源应用或目标，模拟过期、资源失效与撤权，提示重选且不回退最新版或全局检索。
- [ ] Integration Test · 提交仅选中资料的提问时范围与界面一致。空选择、缺版本或伪造无权 ID 不产生扩大范围的请求。
- [ ] Integration Test · 双端分别验证已登录直达和登录后回跳，短期启动标识仅用于恢复选定资料。会话创建后不依赖复用该标识。另一设备从个人历史接续由工单 32 回归。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `c04e87d`。见[变更记录](../../../docs/ai/assistant/changes/0022-18-file-launch.md)和[回环演示](../../../apps/ai-assistant/README.md)。在 nodejs 和 apps/ai-assistant 分别执行 `pnpm install --frozen-lockfile`，在 nodejs 执行 `pnpm --filter @nexus/ai-api build`、`node --test services/ai-api/test/launch.test.mjs`，在 apps/ai-assistant 执行 `node --test test/launch.test.mjs`。

T11 真实联调 **BLOCKED**。尚无双方确认的 File Admin 受信启动契约，T10 未通过，未启用生产入口。隔离来源和合成登录只能验证 AI 侧行为，真实联调验收项保留未勾选。

三项 API 和四项 Chrome 集成测试通过。桌面与 375 像素小屏均显示手册 v3、记录 v1，刷新和提交时保留版本。错用户、来源或目标、过期、失效或授权故障、缺少版本和伪造选择均未扩大提问范围。

2026-12-27　[真实启动补验](../../../docs/ai/assistant/changes/0103-18-real-launch.md)在 `a97465b6` 加本次测试增量上通过 Chrome 联调 1/1。沿用[指定文件问答隔离环境](../../../docs/ai/assistant/changes/0099-integration.md)，桌面双选 TXT V3 与 Markdown V1 经真实 SSO 跳转，仅传启动标识，显示与提交的两版范围一致。新浏览器上下文首次兑换恰满 120 秒后提示重选，换请求号仍拒绝，无可恢复的新会话、额外资料读取或模型调用。已兑换的标识仍返回原会话。仅补验独立 FileQa 和隔离资料，未重跑小屏与其他拒绝专项，未接入企业资料。
