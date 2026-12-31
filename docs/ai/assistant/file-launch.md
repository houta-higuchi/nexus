# 从 File Admin 启动指定版本问答

按[已批准的启动流程](file-qa-review.md)在隔离环境部署。这里只创建一个仅选中资料的空会话。另按[指定版文本问答](file-answer.md)启用提问。附件和原件交付保持关闭。旧的 [Personal 和 History](sso.md) 入口不接受外部版本，也不能读取文件会话。

## 选择范围

当前版列表只显示实际当前且获准的版本。仅有历史版问答许可时，在文件资源管理器中选中已可见的文件，点击“问答版本”。也可在文件问答页按已知文件 UUID 查询获准版本。此入口只调用原有 Versions。即使没有 Current，也可在获准的版本详情启动。不会向助手地址传递文件 ID。

列表和详情均按角色与组织配对限制数据。数据库在同一语句快照按版本去重、排序和分页，每页 50 项，最多多取一项判断后继。游标绑定当前用户、入口、范围、可见版本、元数据及许可。任何不匹配均需从首页重新加载。

可直接点击某一版本的“询问 AI”，也可依次从当前版本列表和版本详情加入资料。选择顺序与点击顺序一致，取消后再次加入排在末尾。同一文件的不同版本占不同位置，列表与详情中相同的版本只占一个位置。选满 10 项后可移除再加入。始终核对“已选资料”中的顺序、名称和版号后发起问答。

File 按同一读取快照核对每个原始选择，包括重复项。列表项必须仍为所见当前版，详情项固定在所见版。按文件 ID 和版本 ID 去重后限 1～10 项，保留首次出现顺序。反向委派与会话绑定只接受互异的组合。换序也属于变更参数。兑换和刷新时任一项失效均需重新选择，不返回部分结果。

受信签发时，若目标收到的启动参数与同一有效调用所绑定的参数不符，例如替换版本或增加文件，助手整组拒绝。File 返回 403 Operation 和关联号，不返回启动回执。

## 入口与授权

| 入口 | 操作、主体及用途 |
| --- | --- |
| File Admin 文件问答列表、版本详情 | GET /api/file/qa/files 和 GET /api/file/files/{fileId}/qa/versions，分别核对 File.Qa.Current 和 File.Qa.Versions、Launch 提示、File.Eligibility.Qa 和版本许可 |
| 询问 AI | POST /api/file/assistant-launches，File.Qa.Launch，当前用户，提交所见版本，服务端核对当前指针或原固定版 |
| 受信签发 | POST /internal/ai/file-launches，FileQa.Issue，File 专机代表用户申请，绑定服务端助手和固定双 ID |
| Assistant 登录后兑换 | POST /api/ai/file-qa/launches/redeem，FileQa.Redeem，本人启动标识，temporary 默认 false |
| 本人查看与刷新 | GET /api/ai/file-qa/conversations/{conversationId}，FileQa.Read，本人会话，逐版复核后只返回获准投影 |

按[统一接入指南](../../iam/authorization/integration.md)在两应用的当前目录基线上分别发布 [FileSelection](../../file/authorization/file-selection.json)、[FileQa](file-qa.json) 模板，只在隔离首次发布前显式开启上表操作。按[在线委派](../../iam/authorization/file-qa-online.md)另启 FileQa.DelegateQa 和 FileRead.Metadata。清单没有默认授权。核对已覆盖操作和角色，分别授予两个应用准入、功能、清单字段和适用范围。访问 File 的人员同时需要相应版本的 qa 许可。机器角色不得分配给用户或共用。逐次检查当前身份与权限。签发或兑换成功均不授予原件。

## 受信配置

- IAM 以 Authorization:MachineExecutors 登记互不混用的 Application、Stage、FileQaProfile 和 Sha256。File 和 Assistant 的 service / site 执行器 Operations 各自只允许上表用户站点操作。网关仍使用各自的 UserHttp、gateway 凭据和当前目录。File 为 service / issue，Assistant 为 service / target。受信内部签发不注册网关路由。
- Authorization:FileQa:Bindings:launch 使用 [04 的配置表](../../iam/authorization/file-qa-online.md#受信配置)，交换应用方向。Mode 为 delegated，Purpose 为 launch，Operations 只含 FileQa.Issue，AssistantId 固定，服务客户端归 File 且令牌受众为 Assistant。SourceRevision、TargetRevision 分别是 File、Assistant 目录版本。独占服务角色在 Assistant 授予 Assistant.Access 和 Assistant.FileQa.Issue、service、显式全局及清单字段。用户在 Assistant 以本人 self 范围分别授予 Assistant.FileQa.Issue、Assistant.FileQa.Redeem 和 Assistant.FileQa.Read。
- File 在 FileCutover 2.0.0 下使用 File:Authorization:Selection、VersionGrantUser 和 Launch 下的 Issue、ClientId、Secret、Revision、AssistantId、Api。Revision 是 Assistant 当前目录，Api 是服务端 HTTPS 根地址。File Admin 只取已登录用户应用目录中 Assistant 的 HTTPS 根地址，跳转不传来源或用户参数。站点与代理须关闭启动参数和请求正文采集。
- Assistant 以受信宿主配置固定租户及助手。调用 openFileLaunches 后先以迁移身份执行 migrate，再由最小权限运行身份装配 createAssistantApp 的 fileLaunches。传入 store、authority、issuer、file、revision、fileRevision、site、target、caller、callerRole 和 online。caller 和 callerRole 固定 File 来访客户端与角色。online 使用独立的 Assistant 到 File 的 credential、clientId 和 secret。[隔离宿主示例](../../../nodejs/services/ai-api/test/file-launch.mjs)通过测试管道注入凭据。默认宿主不装配此入口。

## 时限和重试

签发按租户、用户、来源、requestId 防重，异参拒绝。只传递 `?launch=<uuid>`，登录成功后立即清除地址参数。首次兑换需在服务端签发后严格小于 120 秒完成，按租户、当前用户、来源、目标、助手和所选版本核对。向 File 的元数据请求均使用新证明。已兑换重试重新授权并返回相同会话，换请求编号或双标签并发不重复创建。更改 temporary、冒用他人标识、撤权或选择失效均拒绝。删除标记保留绑定，不能用旧链接重新创建。用户刷新后通过会话标识复核，发布新版不改变固定版本。

回退时先关闭三条用户端 File 入口和助手入口，撤销独立绑定及机器资格，保留启动防重记录和审计。参见[隔离测试说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#单文件可信启动)。
