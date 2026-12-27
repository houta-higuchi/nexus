# 0024 私有附件与受控统计的 File 端

## 背景与范围

[批准范围](../../../ai/assistant/changes/0105-remaining-approval.md)中的 A 和 B 需要 File 独立保护私有版本与冻结版本。按[评审稿](../../../ai/assistant/remaining-review.md)实施功能变更，分别登记 FileAttachment、FileStatistics 的内部操作、契约、隔离配置、持久化迁移、过期补扫与验证。

## 变更内容与影响分析

只在单租户隔离环境按真实方法、实参和来源委派复核。File 按当前双方角色、组织、字段和用途的交集检查本人私有附件或受控目录版本。依赖 IAM 的公开决定契约。新增入口默认关闭，独立发布与角色核权后才启用。新增存储隔离于普通文件和来源。回退先停入口，保留清理和请求防重。

## 不涉及范围

不修改共享上传、搜索、普通问答、生产部署、模型与 UI，不引入跨模块表依赖，不替换既有 ADR。

## 实施结果

- 按[内部 OpenAPI](../assistant-scopes.yaml)实现 FileAttachment 的 Create、Check、Content、Lines、Original 和 FileStatistics 的 Freeze、Page、Input、Check。通过显式 HTTPS 路由还原实参并独立调用 IAM，当次应用调用只可消费一次已核验决定。按[隔离配置](../assistant-scopes.md)复核主体、客户端、逐分配字段、角色组织、租户和用途。两份关闭的清单由 [IAM 0170](../../../iam/authorization/changes/0170-remaining-iam.md)统一登记。
- AssistantFiles 迁移在 File 库保存防重凭据。A 将私有原文与创建时的许可放入独立记录，不建立共享 Blob 引用或普通文件关系。B 在可重复读事务按准入双 ID、活动文件、实际当前版及两个目录冻结清单，分页时原子推进偏移。两组各自的 Expire 以独立任务准入补扫过期数据，A 在同一事务写入永久删除凭据。迁移回退保留防重和清理。
- 无跨模块代码引用，无生产切换。真实 SSO、网关、IAM、File 和 Assistant 的跨服务验收仍单独记录。以下 File 模块测试以 HTTP 边界替身提供 Issuer 和 IAM 的公开响应，不能证明这两组已全链路验收。

## 验证

在 aspnet-core 使用 DOTNET_PROCESSOR_COUNT=2 和 -m:1，数据库用例通过 DbMigrator 安装 File 迁移到独立 PostgreSQL。

- Unit Test 运行 modules/file/test/Nexus.File.Domain.Tests，20/20 通过，含空清单、双目录命中、重复文件、乱序和非法标识。
- Build Verification 构建 modules/file/test/Nexus.File.IntegrationTests 及 File API、Worker、迁移宿主，0 警告、0 错误。
- Integration Test 以 `--filter FullyQualifiedName~AssistantFileTests` 运行，4/4 通过。验证 HTTP 与应用契约直调拒绝、IAM 拒绝及依赖异常、字段越界、上传防重和冲突、本人原文与行预览、下载、同角色异人、Worker 限制、已有用途撤回和新增用途不扩大旧版资格。可控时钟核对到期前 1 毫秒与正好到期。统计验证两目录三次命中两份文件、越页冲突、第二页固定原版、新版未授时不退选与授权后新清单选择新版、已处理版本任一方失权和到期。模拟签发故障后重新补扫，清理任务分别删除 1 份附件与 3 份清单，再次执行均为 0。核对附件永久删除凭据。TestServer 不应用 Kestrel 请求包大小限制，未以此证明真实入口包络限制。
- Static Analysis 对照 9 个内部方法与路由、11 项默认关闭的操作、42 处 OpenAPI 内部引用、17 处本地链接、Git 空白及架构分层。核对详细测试日志无样本文本、原文编码和证明头。两份嵌入清单与合入的 a4de3a16 逐字相同。整仓架构测试由集成树统一执行。
