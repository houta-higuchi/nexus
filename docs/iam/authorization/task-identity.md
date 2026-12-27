# 后台任务身份与重试

[调用身份](integration.md) · [机器身份](machine-identities.md) · [生效时点](policy-engine.md) · [工单 34](changes/0134-task-identity.md)

## 任务边界

用清单发布 `entryKind=task`，路由为空。每个任务操作使用独立的 API 编码与操作编码，功能要求由 `linkedFeatures` 和 `requiredFeatures` 指定。用户入口指定 `mode=feature` 和 `subjects=["user"]`。系统清理指定 `mode=service` 和 `subjects=["service"]`。不要把任务入口登记成 HTTP 路由。

任务准入入口只接受空的 `uses`。[私有附件与受控统计](assistant-scopes.md)中的 Attachment.Run、Attachment.Purge、FileAttachment.Expire 和 FileStatistics.Expire 在各自同模块另有受控资源的情况下仍遵循该约束。它确认任务的发起人和执行资格，不授予任何数据访问权。需要数据的任务另行声明受控资源用途，由业务执行器在回调开始时核验，再用同一份行和字段快照执行各批。缺少相应用途的适配器时停止。

提交服务使用来自当前请求的真实用户访问令牌。IAM 复核会话、应用受众和资格后签发受保护的发起关系。服务端在同一持久任务记录中保存任务 ID、来源、操作、不可被外部改写的参数和发起关系。队列消息只带任务 ID，执行器从受限存储读取记录。访问令牌、执行器凭据、发起证明和快照均禁止进入普通日志、消息正文、URL 或前端。禁止持久化可重放的放行结果。

开始执行时重新检查发起关系、用户和最新授权。只有同次执行可以沿用快照。中途撤权无需打断之前已获准的各批次。进程重启、失败重试、重新执行、跨服务调用和结果下载均需独立鉴权。不得自动重放写入，业务任务自行维护幂等键、并发校验和已提交进度。

代用户任务的授权决策产生 `TaskAllowed` 或 `TaskDenied` 事件。共享决策组件也用于显式接入的 File 和 [AI 用户 HTTP 入口](../../ai/assistant/sso.md)，对应 `ApiAllowed` 或 `ApiDenied`。修正标签前的历史事件保留原值，排查时须结合当时的决策快照与业务结果。

## 任务执行器

使用 HTTPS 专用 HttpClient，基地址为 IAM API 的受信任地址。按 [Nexus.HttpClients](../../../aspnet-core/framework/src/Nexus.HttpClients/README.md) 配置受信源、超时、禁用重定向、日志和 Cookie 隔离。用例从宿主注入各自的执行器，禁止从入站请求或队列参数读取凭据、目标地址、操作或版本。

在 IAM API 的 `Authorization__MachineExecutors__<标识>__` 下设置以下键。沿用[机器凭据约定](machine-identities.md)，每个执行器用独立高熵凭据，`Sha256` 保存该凭据的摘要。各端应用、任务 API 必须与本地部署和清单相符。

| 执行器标识示例 | Stage | Application | TaskApi | 绑定 |
| --- | --- | --- | --- | --- |
| submit | service | IAM | Jobs.Run | Worker 为 worker |
| worker | task | IAM | Jobs.Run | Source 为 submit |

调用 `POST /authorization/v1/decisions`，Bearer 传执行器凭据，`X-Nexus-Task-Id` 传任务标识。提交选择 `stage=service, mode=user`，`X-Nexus-Subject-Proof` 传用户令牌。执行选择 `stage=task, mode=onBehalfTask`，该头传提交成功时返回的 `X-Nexus-Task-Proof`。IAM 使用不同的保护用途隔离来源、执行器、目标应用、任务 ID、API 与操作。每次启动重新读取当前生效的任务清单及角色。响应中的 `X-Nexus-Task-Actor` 仅限受信任调用方在任务上下文使用。

对应 [TaskAuthorization](../../../aspnet-core/framework/src/Nexus.Application/Authorization/TaskAuthorization.cs) 调用示意如下。提交与执行通常在不同进程。宿主应为每次执行创建独立依赖作用域。

```csharp
var submit = new TaskAuthorization(iam, submitCredential, "IAM", "Jobs.Run", "Jobs.Generate", "r1");
var proof = await submit.SubmitAsync(taskId, userToken, ct);
// 保存受保护的发起关系。出队时用任务 ID 重新读取。
var worker = new TaskAuthorization(iam, workerCredential, "IAM", "Jobs.Run", "Jobs.Generate", "r1");
await worker.RunUserAsync(taskId, proof, async () =>
{
    var actor = worker.Current!.Actor;
    await generateAsync(actor, ct);
}, ct);
```

## 取得业务用途范围

后台任务回调中只有已核验的 `Current.Actor`、任务、操作、决策和版本信息。不得接收任务参数里的任意用户 ID，不自动恢复浏览器会话，也不能将快照作为另一次服务请求的证明。

- 异步导出与 IAM 商品隔离示例同宿主时，受信任任务适配器先比对本地任务类型、清单操作和固定导出契约。仅在当前依赖作用域内，将已验证的用户主体通过 `ICurrentPrincipalAccessor.Change` 绑定至执行。依照 [AdminFilter](../../../aspnet-core/modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs) 使用 `IAdminOperationAccess.ExecuteEndpointAsync` 包住本次所有批次，传入固定的导出入口和任务创建时已绑定的组织选择。实际用途许可由服务按当前授权产生，仓储从 `AuthorizationExecution<RowAuthorization>` 读取快照，通过 `Filter` 和 `Project` 限定结果。必须在退出时恢复主体。不得根据外部方法名选择入口。
- File 批量任务只能使用对外协议或本地已接入的适配器，在首批之前按具体动作取得受限范围，并把所有批次放在该范围内。已有组织与归属映射时通过 `RowAuthorization.Filter` 指定真实资源、动作及用途。明确授权不可变 ID 时，直接在文件查询中对许可 ID 取交集。写入时检查并发与原行，重试重新进入任务边界。不得从 File 直接访问 IAM 内部实现、表或 IAM 的管理端身份。[批量接入](#file-批量任务)支持可信来源对不可变文件 ID 的明确许可，不定义 File 的业务继承策略。

版本冲突停止本次执行，先确认最新目录与部署实现相容。任何身份、用途或范围校验失败均不得开始业务写入。

## 异步导出

[工单 35](changes/0135-export-download.md)在隔离商品宿主中演示[用户任务执行](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/ProductExportQueue.cs)。`Jobs` 清单的任务 `IAM.Product.Generate` 要求 `Jobs.Export`，只负责确认任务准入，`uses` 为空。带资源的 `Goods` 清单要求每个入口都声明用途，因此另用 `Goods` 中的 `Export` 功能确认数据权限。执行器核验发起关系后，在新作用域内使用固定的 `IAM.Product.Export` 契约取得 `Product/Export/Download` 范围。只有生成成功、工作单元正常结束后才发布结果。队列和受限结果存储是进程内隔离示例，不提供生产队列或存储服务。

生成和下载使用独立授权。示例通过 `GET /api/iam/products/export?result=<任务 UUID>` 下载，同步导出和选列方式见[独立导出](field-permission.md#独立导出)。任务 ID 只定位受限记录。禁止直接公开文件地址或把受限结果写入共享响应缓存。

[范围比较](../../../aspnet-core/framework/src/Nexus.Application/Authorization/ExportScope.cs)只接受受信任投影产生的记录。对每个实际写入的单元格登记其行键、列名和掩码，明文用空掩码标记。示例将商品主键与生成时的 PostgreSQL 行版本一起作为行键。记录更新、删除或重建后，无法从原版本确认范围时，需重新导出。为保护原始内容，下载请求不按客户端新传入的列重算旧文件。

[下载验证](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/ExportDownloadTests.cs)覆盖以下情况。

- 仅持有任务标识、使用其他用户或失去发起人的导出资格，均无法取得结果。
- 下载端按原列和当前授权重新投影行键及字段权限，不重新读取敏感字段原值。主体、租户、操作、资源和用途必须一致，每个原单元格都要有同级或更高许可。明文可覆盖脱敏，脱敏只覆盖同一种掩码。明文降为脱敏、单行失去导出许可、组织收窄排除原行、项目关系无法确认都会拒绝整个文件。
- 当前授权变宽仍返回已生成内容，不补入其他组织的行，不把旧脱敏值升级为明文。未通过全部检查前不发送任何文件内容。

## 密钥与实例

在 IAM API 宿主启用用户任务执行器时，宿主启动会加载 [Nexus.DataProtection](../../../aspnet-core/framework/src/Nexus.DataProtection/README.md)，应用名固定为 `Nexus.Iam.UserTasks`。同一部署各实例和重启后需保留相同密钥环及解密证书，独立于 AuthServer、网关和其他环境。将 `Nexus__DataProtection__KeyDirectory` 指向受限的持久共享读写目录，配置带 RSA 私钥的 `Nexus__DataProtection__KeyCertificate` 和受保护的 `Nexus__DataProtection__KeyCertificatePassword`。非 Testing 环境缺项时启动失败。轮换须保留尚有在途任务的旧密钥与解密能力。配置调整须重启实例。密钥丢失时旧任务不能以用户 ID 重建发起关系，需重新提交。

Testing 环境使用内存密钥。各 IAM 宿主仅在测试显式注入相同 `EphemeralDataProtectionProvider` 时互认。

## 自动清理

另配 `Stage=task`、`TaskApi=Jobs.Cleanup`、`Application=IAM` 和 `ClientId=maintenance`。执行器不得有 `Source` 或 `Worker`。登记同名 OAuth 客户端对应的内部服务，显式授予目标应用准入与该任务功能。客户端凭据授权取得目标机器令牌后调用 `RunSystemAsync(taskId, machineToken, cleanupAsync, ct)`。决策请求的 `stage=task, mode=machine`，证明头传真实机器令牌。IAM 同时核验绑定客户端、身份种类、任务 API 与功能。只有通过后才执行回调，`Current.IsSystem` 为真，`Actor` 为机器 ID。用户任务失败直接结束，不能尝试系统入口。独立调度器从可信任务表选择处理器，禁止接受客户端指定的系统身份或清理回调。

## File 批量任务

[工单 41](changes/0141-file-batch.md)沿用 [File 的持久任务](../../file/organization/design.md#合并和批量任务接口)。只切换明确配置的批量入口，目录、标签和多目录写入仍按[暂缓决定](../../file/authorization/changes/0002-defer.md)处理。

为每个启用的动作分别发布 HTTP 和 task 两个入口。以 Delete 为例，两者都声明 `mode=feature`、`subjects=["user"]`、`linkedFeatures="Delete"` 和空 `uses`。HTTP 的 code 和 operation 为 `Batch.Delete`，路由为 `POST /api/file/tasks/batch`，selector 为 `{"source":"json","name":"operation","value":"Delete","maxBytes":65536}`。任务的 code 和 operation 为 `Run.Delete`，entryKind 为 task，路由为空。Move 等其他动作对应各自独立功能，查看许可不能代替删除许可。文件没有组织映射时，只采用全局功能资格。操作准入不产生任何文件范围。

IAM 在 `Authorization__MachineExecutors` 下为 File 配置四类独立执行器，Application 均为 File。按上文保存密钥摘要，互不复用。站点、File API 与 Worker 只取得自己使用的凭据。

| 位置 | Stage | 执行器绑定 | 调用方配置 |
| --- | --- | --- | --- |
| File 网关 | gateway | UserHttp 为 true | `File__GatewayCredential` |
| File API | service | UserHttp 为 true | `File__Authorization__Service` |
| File 提交 | service | TaskApi 为 Run.Delete，Worker 指向消费端 | `File__Authorization__Submit__Delete` |
| File Worker | task | TaskApi 为 Run.Delete，Source 指向提交端 | `File__Authorization__Worker__Delete` |

三端配置 `File__Authorization__Authority` 为 IAM API 的 HTTPS 根地址。服务和 Worker 配置 `File__Authorization__Revision` 为已部署清单的目录版本。File 网关使用原站点票据，经[操作选择器](api-permission.md#兼容入口的选择器)识别批量动作并按实际用户令牌预判。UserHttp 执行器仅允许用户模式、对应阶段和应用中的 HTTP 功能操作，不接收任务或机器证明。

[File API](../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Filters/FileBatchRequest.cs)在绑定前按本地部署重新识别同一操作。应用服务核对实际参数与已验证的请求，独立向 IAM 检查该 HTTP 操作，再申请任务证明。任务受保护的发起关系存入 FileTask 的 ExtraProperties，保留原有不可由外部修改的 Payload。受控任务的失败明细和控制操作仅限发起人。重试或恢复时，服务按持久化操作校验当前用户资格，不重签原始证明。

Worker 需要且仅接受一个 [IFileBatchGrants](../../../aspnet-core/modules/file/src/Nexus.File.Application/Tasks/IFileBatchGrants.cs) 实现。在已核验的任务回调中，用真实发起人和完整请求解析明确许可，复制去重后的 ID 集合供本次执行使用。参数含目录、标签或筛选条件时，适配器必须确认整个操作均获准，缺少依据时返回 null。每次条件查询先按动作许可收窄，再排序并取页。显式 ID 和重试失败项进入单文件事务后先核对同一许可，原有行锁、状态检查和租约校验仍然适用。ID 范围只适用于明确授权且文件标识不可复用的场景。不能用目录、组织或其他可变归属预先计算一次 ID 来替代实际写入时的检查。

仓库只在[隔离集成用例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/FileBatchAuthorizationTests.cs)提供有限许可。没有审批通过的来源时，Worker 终止受控任务。不要在生产环境启用测试授权。首次接入须同步更新 API 和 Worker 二进制、核对目录版本，并处理无证明的旧任务。只有未配置批量授权、未携带证明且未[退役旧路径](file-migration.md#分批启动)的旧任务保留原有流程。已退役的隔离副本由 API 与 Worker 共享磁盘标记。缺配置、缺证明或无法核实范围时拒绝执行。
