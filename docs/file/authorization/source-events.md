# 隔离来源变更通知

按[联合评审 D 组](../../ai/assistant/file-qa-review.md)和[范围接口及通知格式](file-qa.draft.yaml)运行。仅供已批准的单租户隔离资料。启动、缺口及定期对账见 [Knowledge 对账](../../ai/knowledge/design.md#隔离来源事件消费)。指定文件问答独立核权。

## 授权与角色

按 [IAM 注册流程](../../iam/authorization/registration.md)以独立发布者逐模块读取基线，核对现有覆盖、角色影响、路由冲突与准入，逐项确认后在首次发布前启用所需操作。以下模板默认关闭。发布和角色授权分开执行，禁用操作不能靠发布升级重开。无公网、用户或普通网关路由。每个客户端只用独占全局角色，机器种类 service，范围 all，各项字段须明确授予 plain，成员的 name 可单独设为 hidden。仅在实际命中的版本许可也有名称权时才返回名称。任一必要功能、字段、用途、强制条件或身份无法确认就拒绝。

| 应用与模块 | 机器及入口 | 授予 |
| --- | --- | --- |
| File / [FileSourceJobs](file-source-jobs.json) | File 所属发布机，FileSource.Dispatch | 同名任务功能和 File.Access |
| File / [FileSource](file-source.json) | 同一发布机，FileSource.Send | 同名功能，SourceScope Read / FileSource.Send，id、tenant、scopeId、kind、revision |
| File / FileSource | [05 索引机](index-machine.md)，FileRead.Revision | IndexRevision，SourceScope Read / index，revision、authorizationVersion |
| File / FileSource | 同一索引机，FileRead.Members | IndexMembers，另加 fileId 及 sort、name、type、origin、directories、tags、versions、current、formal |
| Assistant / [KnowledgeJobs](../../ai/knowledge/knowledge-jobs.json) | Assistant 所属同步机，Knowledge.Sync | 同名任务功能和 Assistant.Access |
| Assistant / [KnowledgeSync](../../ai/knowledge/knowledge-sync.json) | 同一同步机，Knowledge.Consume | 同名功能，SourceScope Edit / Knowledge.Consume，scopeId、revision、members 另授 write |
| Assistant / KnowledgeSync | 同一同步机，Knowledge.Reconcile | 同名功能，SourceScope Edit / Knowledge.Reconcile，scopeId、revision、members 另授 write |

索引机沿用 VersionIndex 和 File.Access，与范围操作在同一角色。已授权的 IndexMetadata、IndexContent 仅对指定版本有效。索引机不能用于用户问答、预览和下载。发布机与同步机各自只持有本方表列任务和数据功能。详见 [IAM 机器绑定](../../iam/authorization/machine-identities.md#来源同步专机)。

## 订阅与投递

1. 在独立 File 数据库运行 [SourceNotifications 迁移](../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261226154501_SourceNotifications.cs)。默认没有订阅。仅支持一份隔离目录作为受控范围，订阅覆盖该目录内变更，成员还要逐版本匹配机器角色的 index 许可。不允许在共享租户库或需要进一步细分变更可见范围的目录启用。
2. 停止写入后，由受信部署端在 File 的 source_subscription 登记新 scope（不可复用的随机 UUID）、tenant、client（索引机 clientId）及 enabled。建账后再恢复写入。既有资料须先做 25 完整对账。变更绑定时停旧订阅，另建新范围，禁止覆盖历史绑定或重置修订。源事务中的 PostgreSQL 触发器覆盖创建、换版、名称、标签、目录关联、子树、删除、还原与资源许可。每个受影响范围串行推进，待发记录同事务写入。一个事务可产生多个连续修订，回滚全部取消。
3. 每个范围预建持久 direct 交换机，名称为 File.SourceChanged.v1、点号和小写无连字符 scope UUID，路由键固定 File.SourceChanged.v1。绑定一条专属持久队列。独立 RabbitMQ 用户只能写该交换机，另一用户只能读该队列，两者都无配置权限。隔离回环可用 AMQP，其他地址要求 AMQPS。禁止在地址、队列名或日志中附带文件名、文件 ID 或内容。
4. File API 和 Worker 均使用受信 Issuer、File:Authorization 下的 Authority、Revision、IndexClientId 以及 File:Source:Tenant。Worker 在 File:Source 配置 ScopeId、Broker、ClientId、Secret、Admission、Data 和 Enabled=true，敏感值由密钥服务注入。按 File:Worker:PollMilliseconds 调度。先按待发 ID 通过任务准入，再复核发送操作和订阅绑定，按修订先后发布五字段事件。使用 RabbitMQ.Client 的 mandatory、持久消息及逐条发布确认。确认后才清除对应待发记录。队列未绑定、中断、重启或确认不明时保留记录重发。重复到达由 [Knowledge](../../ai/knowledge/design.md#隔离来源事件消费)处理。
5. 回退先停止调度和消费，再撤销执行器及机器授权，关闭入口。保留未确认事件、授权审计、历史范围及消费状态。订阅仍启用或存在待发通知时禁止回滚迁移。

## 权威读取

仅受信 HTTPS 直调，目标按实际方法、范围、机器及用途重新决策。复用 05 的独立 File 受众令牌和 IndexMachine 凭据。GET `/internal/file/index-scopes/{scopeId}/revision` 读取来源修订和授权指纹。POST `/internal/file/index-scopes/{scopeId}/members` 必须带同一 expected，可带由服务签发的 cursor。两分钟内游标仅用于同一租户、机器、作用域和双修订下的指定页及起点。多副本须共享受保护的 ASP.NET Core Data Protection 密钥环。

先按有效 index 许可筛选，再按 fileId 升序每页最多 100 项。仅返回获准版本，不可见的当前版省略。File 暂无正式版指针，省略 formal。版本类型冲突或必要目录不完整则停读。普通列表、统计和浏览器入口不能使用本协议。重读只提供候选成员，不能据此回答用户或确认版本永久删除。
