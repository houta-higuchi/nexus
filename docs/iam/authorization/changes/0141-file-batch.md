# 0141 File 批量任务授权接入

## 变更背景

[工单 41](../../../../.scratch/iam-authorization/issues/41-file-batch.md)按[批准范围](0002-implementation.md)接入 File 已有的异步批量操作。基线 `05b1594` 的站点会话和应用准入没有区分批量动作，持久化任务只有创建人，不能证明其仍有执行资格。

## 变更内容

按已发布用户 HTTP 操作分别核验网关和 File 服务的资格，提交时绑定[任务发起关系](../task-identity.md)。在首次执行、重试或重启时核验关系与当前授权，在本次执行内按同一范围限制条件选择和每项实际写入。保留失败计数和重试进度，限制错误详情。

## 变更范围

File 批量入口及 Worker、WebGateway/BFF、IAM 的公开决策协议、隔离集成夹具和接入文档。

## 不涉及范围

不改同步批量原子性、上传或大型目录删除，不决定目录、标签继承和跨目录写入，不做存量迁移或生产切换，不连接共享库。

## 影响分析

复用网关操作选择器、File 原有任务持久化与租约事务和 IAM 公开协议。受控路径依赖 IAM、独立执行器凭据和 File 本地受限适配器，无法验证时停止。未切换的部署保留原资格。新旧任务混跑不得把已受控任务降级到旧授权。

## 验证边界

依据[已确认测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T19 从真实 WebGateway HTTP 操作验证状态、后端到达、任务与文件结果，直连 File 补充目标独立校验。T17 从 Worker 和公开任务接口验证排队、同次执行与重试时点，使用隔离授权夹具和受控暂停点，不验证未定业务规则。T21 构建受影响项目并执行架构检查及专项回归。

## 最终实施结果

已按工单范围完成并验证。网关、File 服务和 Worker 分别核验已发布操作、真实用户和任务发起关系。沿用明细和短事务，只保存受保护的发起证明，不保存可重放的行许可。使用隔离的明确文件 ID 授权源，生产文件规则仍未启用。未改变同步批量原子性及目录删除路径。

### 验收用例

- T19 以 File 站点票据提交 JSON 批量操作。只有移动许可时，删除应返回 403、File 到达次数为 0、任务列表为空。移动应可排队。服务直连仍校验用户对应操作。
- T19 从文件列表、回收站、任务进度及失败列表观察匹配数量、实际写入及明细披露，混合合法与隐藏 ID 后仅重试失败项。
- T17 在启动 Worker 之前调整角色，并在第一批提交后撤权，分别验证排队后拒绝和同次执行继续。重试采用当前许可。

### 接入约定

- 与已部署操作逐项匹配。批量 HTTP 编码和操作为 `Batch.<动作>`，任务编码和操作为 `Run.<动作>`。两者按同一动作关联功能，不同动作不可共用。HTTP 顶层 `operation` 选择器最大 65536 字节，覆盖 1000 个标准 UUID 的请求。
- 网关和服务使用受众为 File、声明 UserHttp 的独立执行器。任务的提交端和消费端分别绑定具体任务 API。HTTP 和任务准入仅支持无资源用途的功能检查。File 的文件范围仍须在执行器内单独验证。
- 只有明确许可才可提供操作对应的文件集合，隔离夹具按发起人、动作和文件 ID 授权。不得将组织受限的授权自动推广到没有组织映射的 File 数据。

### 红绿记录

- T19 [网关用例](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Tasks/FileBatchAuthorizationTests.cs)在基线收到 202，预期 403。按真实用户、站点和发布清单接入网关预判后，通过 `--filter FullyQualifiedName~FileBatchAuthorizationTests.Move` 验证 1/1。仅有移动许可时，删除 403，目标收到 0 次请求，任务列表为空，移动 202。一次运行的筛选器漏写方法名前的点，返回无匹配，已改正并重新执行。

- T17 与 T19 共用一条任务生命周期。先按 `--filter FullyQualifiedName~FileBatchAuthorizationTests.Each` 复现有删除资格时提交、Worker 启动前撤权，实际仍为 Completed，预期 Failed。补充受保护发起关系、服务端复核、独立执行资格、动作范围及逐文件检查。File Worker 增加对现有 Nexus.HttpClients 技术库的直接引用，用于注册指定受信源的具名客户端，不依赖 IAM 业务实现。没有数据库迁移。
- 排队撤权断言通过后，测试夹具使用未规范化的回调地址导致直连登录失败。改用站点实际基地址生成回调。接着无权直连返回 500，将批量拒绝统一映射为 HTTP 403 和本地化错误码 `Nexus.File:BatchDenied`。重试和恢复先按存储的发起人与操作取得许可，持锁后核对原任务绑定，避免在远程决策时占用任务行锁。

### 验证结果

- 快进至 `8dfc502`。在 aspnet-core 下设置 `DOTNET_PROCESSOR_COUNT=2` 并清除 `Audit__RetentionDays`。执行 `dotnet test test/Nexus.Architecture.Tests -m:1` 通过 159/159，无跳过。
- IAM 集成工程 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 成功，含 IAM API、网关、File API 和 Worker，保留 PositionApiTests.cs:67 已有 CS8604。File 集成工程在上述生产项目已编译的情况下以 `--no-dependencies -m:1` 构建成功，无警告。没有修改前端。
- `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~FileBatchAuthorizationTests|FullyQualifiedName~IntegrationTests.Architecture'` 通过 7/7，无跳过。真实站点登录经过 AuthServer、Redis、WebGateway、IAM API、File API 与 Worker，使用独立 PostgreSQL。没有适配器时，移动可排队但执行失败，处理数为 0。直连无权删除和操作头不符都返回 403。
- 排队后撤权，任务 Failed，处理数 0，文件仍在。条件匹配三个同名文件，只有两个允许删除。以第二个文件的行锁暂停写入，第一批检查点提交后撤去功能和文件许可，同次仍处理 2 个并完成。仅有查看许可的另一个文件未删除。显式提交两个 ID 并重复其中一个，处理 2 个、失败 1 个，错误明细不含受限 ID。撤权后 retry 返回 403，重新授予失败项许可后重试一次，处理数仍为 2、失败数归零，回收站与活动文件清单一致。
- [File 批量回归](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tasks/MergeBatchTests.cs)在 `modules/file/test/Nexus.File.IntegrationTests` 以 `--filter 'FullyQualifiedName~MergeBatchTests.Batch_move_checkpoints|FullyQualifiedName~MergeBatchTests.Search_batch_deletes|FullyQualifiedName~MergeBatchTests.Matching_batch_resumes|FullyQualifiedName~MergeBatchTests.Accepted_batch_operations'` 通过 4/4，无跳过。覆盖未切换部署的原操作集合、移动失败重试、分页暂停恢复和取消、条件删除恢复。未跑全量或浏览器用例。
- 同步最新集成基线 `0a52f01` 后重新构建 IAM 集成工程，既有 CS8604 一项，错误 0。按 `--filter FullyQualifiedName~FileBatchAuthorizationTests` 复测 2/2 通过，无跳过。核对 9 份 Markdown 的 139 个相对文件链接，Ruby YAML 解析 File OpenAPI 3.0.3 成功，`git diff --cached --check` 通过。
