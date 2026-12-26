Status: ready-for-agent
Blocked by: 04

# 08: 单文件可信启动与一次兑换

**What to build**

用户从列表选当前版或详情选历史版。File 后端确定实际版本并核权，受信申请 AI 签发的启动标识，浏览器经 SSO 兑换唯一会话。

指定文件问答 · 增量规格用户故事 9、11～13 · 验收 T11

**责任模块**　File Admin、File、AI、助手前端

**原工单关联**　复用 AI 10、12、18 的 SSO 会话与合成启动用例，接入真实签发和兑换。

**不涉及范围**　不让浏览器签发上下文或指定主体，不借启动标识取得文件读取权限。

## 验收条件

- [x] Integration Test · 桌面及小屏从 File Admin 进入助手，跳转仅携带不透明标识。核对文件名、可读版本号和仅选中资料范围，途中发布新版不改变选择。
- [x] Integration Test · 首次兑换限两分钟。到期未兑换、用户或租户替换、错误来源、目标或助手、版本失效和撤权均拒绝并提示重选。
- [x] Integration Test · 同主体同参数双标签并发或更换请求编号只建一个会话。重试复核当前资格，冲突参数拒绝，首次时限不影响已建立会话的合法访问。
- [x] Static Analysis · 单独登记启动用途、受信调用方和执行器。普通个人提问不能直接绕过受信启动公开选版能力。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[受信委派](../../../docs/iam/authorization/changes/0153-file-launch.md)、[File 选版](../../../docs/file/authorization/changes/0011-file-launch.md)及[助手兑换](../../../docs/ai/assistant/changes/0078-file-launch.md)完成隔离验证。FileSelectionTests 与 IAM 架构 6/6，在线及任务委派回归 2/2。以 NEXUS_BROWSER=1 和 NEXUS_AI_BROWSER=1 运行 FileLaunchBrowserTests 1/1，桌面和小屏经真实 File Admin、SSO、IAM、File 及 Node 助手站点进入 V3 单版会话。覆盖途中发布 V4、过时当前版、错误来源或目标及助手、双标签、换请求编号、冲突参数、换账号与撤权。独立 PostgreSQL 16 测试 1/1 覆盖两分钟边界、跨租户、版本失效、并发和已兑换重试。File Admin 许可回归 8/8，助手回归 1/1，Node 原有接口回归 7/7。受影响工程构建、两端类型、Node 依赖和启动清单检查通过。仅限单文件隔离启动，未开放生产、多选或正式提问。
