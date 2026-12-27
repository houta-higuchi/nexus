Status: ready-for-agent
Blocked by: 04, 07

# 10: 首个个人会话

**What to build**

通过 SSO 登录，发问并收到流式回答，重复提交只执行一次。按[双端设计](../../../docs/ai/assistant/h5.md)建立同一助手工程，共用路由、会话状态及 HTTP 和 SSE 客户端。工单 49 集成移动对话，工单 52 验收跨设备任务接续。

Phase 1 · 规格用户故事 17、27、28、46、73 · 验收 T04、T06、T08

**不涉及范围**　共享会话、正式文件检索与长期记忆。

## 验收条件

- [x] Integration Test · 用户通过 SSO 进入助手，选择获准助手和模型模式，创建个人会话并逐段收到回答。第二名用户无法读取或订阅该会话。
- [x] Integration Test · 两标签页重试同一请求只得到一个 Run，异参复用或同会话独立并发请求返回冲突。刷新不重新提交。
- [x] Integration Test · 临时会话不读写长期记忆，普通会话保留助手绑定，未授权模型不可通过直接提交选用。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `ca0c751`。按[运行说明](../../../apps/ai-assistant/README.md)构建独立前后端。在 `nodejs/` 运行 `node --test modules/assistant/core/test/personal.test.mjs services/ai-api/test/assistant.test.mjs`，验证创建去重、助手绑定、按模式授权、双请求竞争、单次模型调用、临时会话上下文与跨主体访问。工作区构建、类型、依赖检查和测试通过。

在 `apps/ai-assistant/` 运行 `pnpm test`，Chrome 以 1280 与 375 像素宽的独立上下文登录，分段显示回答、第二标签重试取得原 Run、刷新无 POST，跨用户查询和订阅均返回 404。

真实 SSO 验收 **BLOCKED**，尚缺登记的 Assistant 应用、网关站点和相应凭据、证书。仅提供受信 HTTPS 入口和独立本地 BFF 合成验证，未使用真实资料。长期记忆接口未启用。详见[实施记录](../../../docs/ai/assistant/changes/0014-10-personal-chat.md)。

基线 `aa62be91`，合入 `7cc828ce`。按[隔离 SSO 说明](../../../docs/ai/assistant/sso.md)构建三个前端及 Node AI API，执行 `NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~AssistantSsoTests`。两个普通用户从 IAM 免登助手。写作助手深度模式收到分段回答，刷新不重复发问。另一用户不能读取或订阅，撤权后下一次请求在网关和服务均被拒绝，目录版本不匹配停止转发。真实 SSO 阻塞解除。模型和问题均为隔离合成样本，无企业数据或生产部署。详见[复验记录](../../../docs/ai/assistant/changes/0055-10-sso.md)。

2026-12-26 · 基线 `79c6b770` 的[复审回归](../../../docs/ai/assistant/changes/0059-review.md)在[个人站点](../../../docs/ai/assistant/sso.md)同一登录的第二标签页重试，原请求返回同一 Run，异参复用返回 409。经网关与服务直调提交选定资料、编辑、重新生成、重新分析或技能，均返回 403，快照仍只有原 Run。网关收到额外成功决策字段时返回 503，不转发。五个入口的证据仅覆盖本票对应的 T06 范围。
