# 本人私有附件的隔离站点

[批准范围 A](remaining-review.md) · [用户与回查 OpenAPI](private-attachments.yaml) · [默认关闭清单](attachment.json) · [IAM 执行器](../../iam/authorization/assistant-scopes.md) · [File 许可](../../file/authorization/assistant-scopes.md)

只允许独立单租户隔离环境中使用合成资料。按两应用当前修订发布完整清单，复核现有覆盖和角色，分别启用入口、准入、功能、字段、行范围和 File 本人及机器许可。每一站点、Worker、回查与清理身份均须独立，禁止将凭据放入前端或日志。停用时先关闭入口、提交和调度，撤销对应绑定，保留清理、防重和审计。普通问答、指定文件、统计和索引站点均不启用此入口。

## 页面入口

按 [WebGateway 配置](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)设置 Assistant 用户站点及当前目录修订。仅在全部契约可用时启用 `Assistant__Authorization__PrivateAttachments=true`。GET /bff/user 的 permissions 仅在本次 IAM 网关预判通过后包含 Attachment.Upload。回退时关掉开关并撤销相应授权。配置本身不替代网关对每次请求的检查，也不授予目标服务访问权。

[助手首页](../../../apps/ai-assistant/README.md#私有附件问答)允许选择、拖放或粘贴单个 TXT，独立站点不依赖 Personal 授权。成功后浏览器仅以 `?attachment=<conversationId>` 恢复。History 复核，依照服务端 `X-Nexus-Actions` 分别提供 Ask、Result、Replay、Cancel、Reuse、Preview 和 Download。回放读取有限快照，等待期间查询 Result。退出后重新登录回到原地址，需重新核权。到期或拒绝时清空页面，不把答案及附件正文写入本地存储。

## 装配

使用 [Node 工作区](../../../nodejs/README.md)的构建产物，从 `@nexus/ai-api` 导入下列入口。各进程独立打开同租户受保护的 Assistant PostgreSQL 库，配置不同的最小权限数据库用户。禁止采集绑定变量、模型载荷或请求正文。仅提供 HTTPS，限定可信回环接入。

| 调用 | 受信配置和运行方式 |
| --- | --- |
| `openAttachments(database, now?)` | 返回 store，database 为连接串，默认使用系统毫秒时钟。仅测试可注入时钟。迁移身份先执行 `await store.migrate()`。各进程退出执行 `await store.close()` |
| `await createAttachmentApp({store,config,site,online,submit,https,audit})` | NestJS/Fastify 用户站点。site 为站点执行器凭据，online 为委派服务，submit 为 Attachment.Run 提交凭据，https 传 key 和 cert 的 Buffer。audit 为受信交付审计接收函数。仅在助手网关映射 OpenAPI 的九个用户入口 |
| `registerAttachmentVerification(fastify,{store,config,credential,clientId,roleId})` | 独立内网 HTTPS 实例，仅 IAM 回查。credential 为 VerifyTask 执行器，clientId、roleId 为回查专机及独占角色。仅需读在途调用、租约和有效期 |
| `attachmentAnswerWorker({store,config,worker,data,issue,model,rerank?})` | worker 为 Attachment.Run 执行凭据，data 为 taskData，issue 为 Worker 委派服务，仅 Check 和 Content。model 传 [ModelOptions](../model/design.md) 的受控合成推理，rerank 只为隔离撤权测试传入。顺序消费 `await workerHost.pending()` 返回的消息，逐个 `await workerHost.wake(message)` |
| `await purgeAttachments({store,config,credential,clientId,secret})` | 独立清理进程定期调用。credential 为 Attachment.Purge 任务执行器，clientId 和 secret 为 Assistant 受众清理专机。失败时重试，成功返回本次清理的版本数 |

config 中 authority、issuer、file 分别为 IAM、颁发方和 File 的 HTTPS 根，sourceRevision、targetRevision 为 Assistant、File 全目录修订字符串。online 和 issue 各提供独立的 credential、clientId、secret，分别对应签发执行器、File 受众机器客户端及其密钥。回查仅比对指定任务、人员、客户端、目标、用途、版本和在途调用号，撤权、取消、超租或到期均拒绝。授权审计见 IAM 的用户、委派、机器和任务事件，以调用号关联双方操作和版本。

用户站点在响应结束或断连时向 audit 提交一条结构化事件。记录服务端生成的请求关联号、入口操作、状态和交付结果，按实际处理阶段附带已验证的主体、最近决策号、最近 File 调用号和版本号。本地拒绝也记录，尚未访问 File 时无调用号。审计不含文件名、正文、问题、答案、令牌和证明。禁止将审计标识送入普通日志和指标。

## 交付审计

附件与统计用户站点启动时都必须显式注入 audit 函数，缺失时拒绝启动。接收端负责持久化，仅允许获准的审计人员查询。写入失败须抛错或返回拒绝的 Promise。站点获知失败后，所有后续用户请求返回 503，仍尝试记录拒绝结果。已结束的响应无法撤回。修复接收端、按 IAM 与 File 记录核对缺口后重启站点，不将写入失败的事件计作已存证。

隔离联调进程在各自的私有夹具目录中独占新建 delivery-UUID.jsonl，权限为 0600，每条事件落盘后同步到磁盘，随夹具销毁。见[隔离接收端](../../../nodejs/services/ai-api/test/delivery-receiver.mjs)。该文件仅用于合成联调。

## 会话和任务

- 每次上传一份 1 至 1048576 字节的 UTF-8 TXT，绑定 File 首次成功提交的双 ID 和截止时间。仅提交人使用。绑定、复用和提问均有数据库唯一键。重试复核后返回同一结果，异参拒绝。取消只把等待中状态改为已取消，终态保持不变。原件摘要约束重试、解析输入和下载。
- 原版会话按 selectedOnly 使用，不合并其他资料或历史上下文。提问持久化到 assistant.private_runs。用 Run UUID 同时标识唯一处理任务，队列只传 taskId。每次恢复重新准入并检查原版，按本人、版本、解析器在当前执行内使用 Knowledge 的文本解析，不持久化解析副本、不写索引。示例原文为独占一行的“E001 上限为 75℃。”，可询问“E001 的上限是多少？”。
- 租约 60 秒，单次执行信号 50 秒，重排和推理另受单次 30 秒上限约束。Worker 定期复核租约、取消和到期，停止信号传入在途调用。模型发送前的暂时故障最多执行三次。未领取和超租任务由 pending 补扫。模型发送前持久预占，结果不明时禁止再次发送。写回事务先锁定任务，再核对租约、状态和文件期限，提交前复核时间。等待锁时到期、失租或取消均禁止发布。取消和终态清除证明和在途调用。退出登录不取消任务，取回答案需当前用户重新授权。
- 历史仅返回原选择和轮次，X-Nexus-Actions 取在线操作和版本 Check 的交集。Result 只交付已核验事实、缺证提示和有效引用。Replay 另查 Result 并交付一帧快照，重连重核。按[原文位置计量](evidence.md#原文摘录额度)，仅在交付时预占和确认，计量不获准或超限省略原句。预览与下载独立复核，均从已采纳引用定位。
- 到期前台和任务同步停用。Assistant Purge 将 assistant.private_files 的名称、摘要置空，按绑定删除 private_chats 和级联的任务、问题、回答、证明及原文。保留防重标识和独立的 file_disclosures 位置记录，只有 File 永久删除确认才能释放计量。File 自行运行 Expire，未成功绑定的原件也由其清理。

## 定向验证

在 nodejs 下，使用独立可丢弃的 PostgreSQL 16 并设置 PRIVATE_ATTACHMENT_DB。测试执行到期补扫，不得与其他站点共享该库。执行以下命令。宿主测试使用真实 PostgreSQL 和受控边界响应。跨服务验收按 [IAM 集成测试说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#选择测试范围)另跑真实 SSO、网关、IAM、Node、Worker 和 File。见[原 30 隔离联调](changes/0110-30-real.md)。

```sh
pnpm --filter @nexus/ai-api build
node --test --test-concurrency=1 modules/assistant/core/test/attachments.test.mjs services/ai-api/test/private-attachments.test.mjs
```
