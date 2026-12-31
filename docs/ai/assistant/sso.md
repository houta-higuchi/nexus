# 个人会话的隔离登录与授权

[工单 10](../../../.scratch/ai-assistant/issues/10-personal-chat.md)在独立回环环境使用 AuthServer 登录两个普通用户。受控模型只处理合成问题。没有生产部署、企业资料、组织数据、共享会话、任务执行、文件来源或委派。

## 准入与操作

按[第三应用指南](../../iam/login/third-client.md)注册应用 `Assistant`、独立 HTTPS 根地址、`assistant-web`、登录回调 `bff/callback`、站点根登出地址及 `openid offline_access`。浏览器只拿本站票据，网关和目标服务分别向 Issuer 验证当前用户及应用受众。应用准入 `Assistant.Access` 不能替代角色功能 `Assistant.Personal`。

[Personal 首发清单](Assistant.json)和[HTTP 契约](openapi.yaml)在本场景只开放下列用户操作。每项的 API 编码与业务操作相同。其余 API、任务与内部入口均未接入。每次订阅和重连独立决策。仅合成 BFF 在用户响应中显式返回 `demo=true`，真实登录页隐藏历史管理、任务、资料选择与反馈等未登记操作。

| 页面 | 方法和实际路由 | API 及操作 | 业务检查 |
| --- | --- | --- | --- |
| 选择助手与模式 | GET /api/ai/assistants | Personal.List | 限当前可用助手与模型 |
| 新建 | POST /api/ai/conversations | Personal.Create | 仅接受 requestId、assistantId、temporary，服务端绑定当前用户和允许的助手 |
| 刷新 | GET /api/ai/conversations/{id} | Personal.Read | 仅所有者 |
| 提问 | POST /api/ai/conversations/{id}/messages | Personal.Ask | 仅接受普通提问，校验所有者、助手、模式与请求幂等 |
| 观察回答 | GET /api/ai/runs/{id}/events | Personal.Events | 仅所属会话所有者 |

Personal.Ask 的请求只可提交 `requestId`、`intent=ask`、`text`、`scope={"mode":"auto"}`、可选的 `model` 和追问用的 `parentMessageId`。网关按路由预判，目标服务复核操作并在创建 Run 前拒绝编辑、重新生成、重新分析、资料、技能和其他未登记字段。个人站点不装配检索或工具。合成 BFF 的演示用途不随此操作开放。

本次功能清单的 `uses` 为空。隔离进程只有用户自己的合成输入、回答和预设助手，无 IAM 可配置的业务数据范围或字段授权。所有者校验仍在个人会话用例执行，越权读取和订阅返回 404。不得据此开放资料、检索、受控字段或组织角色。若需此类能力，须另行登记用途、匹配数据计划并验证执行器。

## 隔离装配

参考[统一授权部署](../../iam/authorization/deployment.md)与[注册](../../iam/authorization/registration.md)。新库独立发布者仅能提交 `Assistant/Personal`，基线为 `0`。首次发布默认只关联全新功能，尚无角色持有该功能。管理员经目录确认清单、覆盖与版本后独立授权。禁止在已有目录直接覆盖。网关和服务的 `Authorization__MachineExecutors__<名称>__` 配置分别使用独立随机凭据的 `Sha256`，`Application=Assistant`、`UserHttp=true`、`Stage=gateway` 或 `Stage=service`。不复用发布密钥或用户凭据。

- WebGateway 除站点、Issuer 和 Redis 外配置 `Assistant__Api`、`Assistant__Authorization__Authority`（IAM API 的 HTTPS 根地址）、`Assistant__Authorization__Revision` 及 `Assistant__GatewayCredential`。网关剥离外部身份和操作头，按方法和目录匹配路由并预判。
- Node 宿主使用[HTTPS 入口](../../../nodejs/services/ai-api/src/chat-main.ts)。`ASSISTANT_ISSUER` 为认证中心，`ASSISTANT_AUTHORITY` 为 IAM API，另传 `ASSISTANT_SERVICE_CREDENTIAL`、`ASSISTANT_REVISION`、`ASSISTANT_CERT` 和 `ASSISTANT_KEY`。服务按实际路由独立请求 service 决策，核对协议、操作、版本及空计划。只接受同一已核对目录的修订，目录变化后须重新核对并同步更新两端配置。失配或授权故障时停止请求，不自动重放写入。

两站点只接受 [Decision](../../iam/authorization/openapi.yaml) 的八个必填字段，`plans` 必须为空数组。未知字段、行预览或工厂专用字段均导致 503。Node 对成功会话及待解析的决策响应设 65,536 字节上限，按实际读取的字节累计，分块超限也立即取消。

## 复验

先安装 [Node 工程](../../../nodejs/README.md)指定版本及 [IAM 集成测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)所需的 .NET、Chrome、开发证书和 Docker。使用隔离容器与随机端口。以下命令从仓库根执行。

```sh
set -e
for site in sso iam-admin ai-assistant; do
  (cd apps/"$site" && pnpm install --frozen-lockfile && pnpm build)
done
(cd nodejs && pnpm install --frozen-lockfile && pnpm --filter @nexus/ai-api build && node --test services/ai-api/test/iam.test.mjs)
(cd aspnet-core && unset Audit__RetentionDays && DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter FullyQualifiedName~AssistantSsoTests)
```

[Chrome 场景](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/AssistantSsoTests.cs)仅用初始管理员登记应用、分配角色和核查审计。两个浏览器上下文分别使用普通用户，先登录 IAM 再免登助手。测试通过管道向独立 Node 进程发送临时凭据和证书，按路径缓存本次实际转发的用户证明用于服务直调验证。请勿记录或持久化凭据。

同一用户打开第二个标签页重试，验证同参返回原 Run、异参返回 409。经网关和服务直调提交未开放用途后读取快照，确认仍只有原 Run。向网关收到的决策注入额外字段，核对 503 且服务未收到请求。这里只验证工单 10 对应的 T06 子集。

## T06 单独验证历史与任务返回

[历史场景](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/AssistantHistorySsoTests.cs)与首发场景分别启动。按上文构建后，将测试筛选器替换为 `FullyQualifiedName~AssistantHistorySsoTests`。浏览器用两个普通用户登录真实 SSO，通过助手站点的同源 HTTP 与 SSE 操作合成数据。历史和任务操作从浏览器内发起 API 请求，首发 UI 仍隐藏相应入口。

独立的回环测试库按基线 `0` 发布 [Assistant / History 清单](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/TestData/assistant-history.json)，在核对目录后单独授予 `Assistant.History`。全部为用户操作，仍需 `Assistant.Access`。[测试宿主](../../../nodejs/services/ai-api/test/history.mjs)按实际路由复核操作，网关和服务各有独立执行凭据。范围仅限本人合成内容，无组织数据和受控字段，`uses` 为空。查询和写入在会话用例校验所有者。测试清单和首发清单使用部分相同路由，禁止同时发布。

| 操作与 API 编码 | 方法与路径 | 检查 |
| --- | --- | --- |
| History.List | GET /api/ai/assistants | 当前助手与模型 |
| History.Search | GET /api/ai/conversations | 本人的活动或归档会话，按标题和正文搜索 |
| History.Create | POST /api/ai/conversations | 当前用户和助手，允许临时会话，禁止启动上下文 |
| History.Read | GET /api/ai/conversations/{id} | 仅本人会话和分支 |
| History.Delete | DELETE /api/ai/conversations/{id} | 仅本人，删除后旧链接失效 |
| History.Change | POST /api/ai/conversations/{id}/changes | 本人重命名、置顶、归档 |
| History.Ask | POST /api/ai/conversations/{id}/messages | 仅自动范围，校验编辑、追问、重生成和重新分析的原消息 |
| History.Events | GET /api/ai/runs/{id}/events | 仅所属会话所有者 |
| History.Tasks | GET /api/ai/tasks | 仅本人合成等待项，撤权后网关和服务均拒绝 |

测试模型依据收到的合成提问区分祖先分支。临时会话验证输入隔离和跨会话父节点拒绝，未装配记忆。原回答缺少可复用证据时，重生成返回 `409 reanalyze`，重新分析创建独立分支。本场景没有授权文件、检索和工具。带证据的成功重生成另见[工单 29 合成验证](changes/0033-29-regeneration.md)及独立的[指定版会话](file-answer.md#重新生成与重新分析)。

单独的 PostgreSQL 16 容器保存会话和等待项。提交指定合成问题后关页，再由任务列表返回原会话，核对同一 Run 的 `WaitingForTask`。不接入任务执行器、委派、真实文件、完成通知或生产数据。

[指定版本可信启动](file-launch.md)使用独立的 FileQa 入口、授权和持久绑定。个人会话和合成演示的请求范围保持不变。
