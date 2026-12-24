# 0017 双存储、多实例与故障恢复回归

## 背景与变更内容

[工单 19](../../../../.scratch/file-management/issues/19-resilience.md) 在 18 合入后的 e844030 上串联[传输清单](../design.md#需要用联调验证的场景)。功能级补充真实浏览器与多实例回归、修复复现出的链路故障，记录逐项结果。

## 变更范围与影响分析

File 测试、必要的登录网关测试夹具和验证说明。复用隔离 PostgreSQL、Redis、回环站点、磁盘及 SeaweedFS。占用临时空间和测试时间，不增加生产模块依赖。不涉及范围包括权限设计、生产部署、工单 20 容量指标及 10 GiB 载荷。

## 验收与测试边界

| 验收 | 公开边界与覆盖 | 未覆盖 |
| --- | --- | --- |
| 1 Integration Test | 1～4、7～8、11～14、16～17、19～23 的上传下载 HTTP、版本与请求重放，磁盘和 S3 真实传输，21 各实传 1 GiB。5～6、9～10、18、24 的管理 API、Worker、归档和存储生命周期。15 的 File Admin、网关、登录、文件夹选择及中断续传 | 其他对象存储实现、浏览器兼容矩阵 |
| 1 Unit Test | 工单 03 的分片编号与两种长度上限 | 10 GiB 实传 |
| 2 Integration Test | 两个 API 和 Worker 共库共享存储，修订、失联接管、重试、取消与清理交错，以下载、版本、任务、目录来源检查 | 宿主机断电 |
| 3 Build Verification | 解决方案、前端生产产物，结合空库迁移、再迁移和宿主 Integration Test | 生产发布 |
| 4 Static Analysis | 依赖、控制器、OpenAPI 操作与引用、文档链接目录 | 不据此断言运行结果 |

## 最终实施结果

File 集成测试扩展到隔离 S3，新增服务重启、提供程序尾读、进程终止后跨实例恢复。IAM 测试项目仅增加对 File API 和 Worker 可执行宿主的测试引用，复用 BrowserFixture。生产模块、数据库模型、OpenAPI 和前端实现保持不变。

开发时先复现登录后请求标签返回 404，原登录夹具未设置 File API 地址。为测试站点装配真实 API 后验证分片中断恢复。排空测试首次在 S3 环境读到 Disk，已在用例初始化时选择目标存储并按实例确认提供程序。

在临时库为新增版本设置触发器，等到子进程已提交 Merged、正等待版本插入时将其终止。另一 API 查到 Merged，任务仍处于运行态时重试返回 202。随后重命名规则引用的标签、提交并取消删除任务，使旧会话到期，启动接管 Worker 并运行清理。最初误把自动发布当作成功条件，实测接管返回 UploadConflict。试验性自动发布虽能让该断言通过，但与[并发完成约定](../design.md#并发完成与冲突修正)冲突，已撤回。最终测试要求客户端明确重试前只有 V1，并保留可查的完成错误。两台 API 同时提交后结果相同，只有 V1 和 V2，均可下载。手动来源和新规则来源各一条，删除任务保持已取消。另以 Matching_batch_resumes 验证处理到一半再取消保留已提交批次。

两种存储均通过以下 24 个场景。File 常规回归 93 项在独立复跑后均有成功记录，S3 后端 43/43，通过同源网关的浏览器恢复在两种存储上均通过。测试库首次连接出现过 SSLRequest 异常，详见[工单结果](../../../../.scratch/file-management/issues/19-resilience.md#comments)。未修改连接策略。工单 03 的长度和分片边界已复跑，10 GiB 的 1,280 片均有效，两种上传均拒绝上限多一字节。构建、宿主、迁移和契约回归通过。

### 场景与验证依据

场景编号对应[设计清单](../design.md#需要用联调验证的场景)。表中列出可在 TRX 按前缀搜索的用例，命令见[工单评论](../../../../.scratch/file-management/issues/19-resilience.md#comments)。每个集成用例均使用独立 PostgreSQL，磁盘列使用临时目录，S3 列使用独立回环 SeaweedFS。场景 20、24 的备用实例均为另一空目录。

- 匿名 HTTP 由测试客户端直连允许匿名上传的 File API。响应丢失用丢弃首次成功结果、重新发起请求来模拟。断点由确认部分分片后更换客户端并重启 API 模拟。
- 管理 HTTP 使用受控认证中心会话响应，连接真实 API、数据库及对应存储。异步操作启动实际 Worker。场景 13 另用 `Only_live_lease` 在 PostgreSQL 任务队列层核对旧租约的更新和写入被拒绝，队列测试与存储类型无关。
- File Admin 使用 Chrome、生产构建、WebGateway、认证中心和 Redis，匿名上传关闭，IAM 与 File 分库。测试不拦截浏览器响应。故障仅由测试 API 在第 2 片首次到达时主动断开连接引入。

| 场景 | 客户端 | 输入和故障点 | 预期与实测行为 | 磁盘 | S3 | 测试方法前缀 |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 匿名 HTTP | 无凭据提交 report.bin，归档暂不消费 | 返回 V1 和文件 ID，Pending 任务的文件 ID 相同 | 通过 | 通过 | `Restart_after_publication` |
| 2 | 匿名 HTTP | 乱序发 128、2、4、3 后重启 API，按会话查询 | 收到 2～4 和 128，只补 124 片，合并摘要一致 | 通过 | 通过 | `Parallel_parts_survive` |
| 3 | 匿名 HTTP、管理 HTTP | 丢弃普通上传结果后同标识重放，另发独立同名文件 | 重放结果相同，四路重试收敛，独立上传产生两个 ID，各自 V1 | 通过 | 通过 | `Ordinary_replay`、`Restart_after_publication`、`Simultaneous_ordinary`、`Independent_uploads_keep` |
| 4 | 匿名 HTTP、管理 HTTP | 缺片、全零摘要、取消和到期 | 无不完整发布，清理后只保留活动会话的片 | 通过 | 通过 | `Missing_or_corrupt`、`Cleanup_removes` |
| 5 | 管理 HTTP | 两文件共用 shared，永久删除其一 | 另一份仍可下载 shared，Blob 仍有引用 | 通过 | 通过 | `Reuse_cancels` |
| 6 | 管理 HTTP | 不存在的一级标签，新增分类值 A/B | 创建先返回 404，有效分类归档到 A%2FB | 通过 | 通过 | `Uploads_validate_root`、`History_and_upload_worker` |
| 7 | 匿名 HTTP | 两种上传分别在登记 Merged 和业务提交前触发 PostgreSQL 异常，另测等长篡改 | 四组均先 503、未发布，篡改返回 400，复原后空正文重试及重放结果一致 | 通过 | 通过 | `Completion_retry` |
| 8 | 匿名 HTTP | 普通上传后按原标识查结果，提交失败时重启再查会话 | 已完成直接返回相同结果，未完成能查到并继续提交 | 通过 | 通过 | `Ordinary_replay`、`Completion_retry` |
| 9 | 匿名 HTTP | 普通上传成功立即重启 API，另一文件只传片未提交 | Worker 能领取且只能领取已发布文件，另一会话仍为 Uploaded | 通过 | 通过 | `Restart_after_publication` |
| 10 | 管理 HTTP | 待清理时重新引用，锁定 Blob 后并发永久删除及重新上传 | 重新引用撤销待清理，并发后新版本仍可读 | 通过 | 通过 | `Reuse_cancels`、`Concurrent_purge` |
| 11 | 管理 HTTP | 会话及映射期限前移 8 天，完成请求再前移 23 天 | 第 8 天按会话 404、按标识仍有结果，第 31 天同标识产生新会话及新文件 | 通过 | 通过 | `Cleanup_removes` |
| 12 | 匿名 HTTP | 重复提交第 2 片、改写为逆序内容，另发错误完整摘要 | 相同片 204 不续期，异片 409，原片未变，错误摘要不发布 | 通过 | 通过 | `Part_replay`、`Missing_or_corrupt` |
| 13 | 匿名 HTTP、管理 HTTP | 5 次完成、重启、两 Worker 竞争，另测进程丢失和租约接管 | 合并仅一次，原租约不能再提交，双 API 重试只追加一个版本 | 通过 | 通过 | `Concurrent_completion`、`Two_apis_resume` |
| 14 | 匿名 HTTP、管理 HTTP | 两个会话同以 V3 为基础，另测完成前删除目录 | 一个 V4、另一个 409，改基础后得到 V5，目录可重选，两者均未重传 | 通过 | 通过 | `Concurrent_appends`、`Upload_target` |
| 15 | File Admin | 选择含两个文件的文件夹，统一标签“报告”，API 首次收到第 2 片断连，刷新重选 | 仅该片重发，共 4 个 PUT，Reports 与 Reports/WO/001 各一份 V1，下载 SHA-256 一致 | 通过 | 通过 | `Folder_recovers` |
| 16 | 管理 HTTP、提供程序 | 下载 1234567890 的末三字节，再从偏移 7 读取 3 字节到 EOF | 两者均为 890，S3 出站 bytes=7-9 收到 206 和 3 字节 | 通过 | 通过 | `Provider_exposes`、`Range_resume` |
| 17 | 管理 HTTP | 读完 abcd 后追加，带原 ETag 续读 | 当前入口 200 返回完整新内容，原版入口 206 返回 efghij | 通过 | 通过 | `Range_resume` |
| 18 | 管理 HTTP | 咨询锁挂起 A 的历史重算，上传 B 和正在删除路径下的 C | 独立组完成 B 且只有一个来源，A 未提交，C 等待重试 | 通过 | 通过 | `Concurrent_uploads_archive` |
| 19 | 匿名 HTTP、管理 HTTP | 普通和分片追加，省略或过期基础版本 | 依次 400、409，成功写入 V2 和 V3，原名、描述及 device 属性保留 | 通过 | 通过 | `Both_uploads_require` |
| 20 | 管理 HTTP | 10 片中的 9 片完成后排空，尝试转只读，补齐并停用 | 未排空返回 409，旧会话完成后只读可下载，停用拒绝读写 | 通过 | 通过 | `Drain_allows` |
| 21 | 匿名 HTTP | 实传 1,073,741,824 字节，每片用片号填充 | 128 × 8 MiB，回读存储 SHA-256 和长度一致 | 通过 | 通过 | `Parallel_parts_survive` |
| 22 | 匿名 HTTP、管理 HTTP | 取消与过期，清理后用旧标识重放和补片，再换新标识 | 终态可查，旧提交、修改、写片均 409，新标识获得独立会话 | 通过 | 通过 | `Terminal_request`、`Cleanup_removes` |
| 23 | 匿名 HTTP | 将 old 改为 new，重放原请求，再以同一标识发不同参数 | 原请求取得同一会话，改参 409，最终文件名 new | 通过 | 通过 | `Metadata_correction` |
| 24 | 管理 HTTP | 可写备用盘存在，默认不可写，随后显式切换 | 普通与分片各 503，备用目录不存在且对象数为 0，显式切换后两种均成功 | 通过 | 通过 | `Drain_allows` |
