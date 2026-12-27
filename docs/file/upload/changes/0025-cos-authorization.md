# 0025 File 网关和服务直调授权验证

## 变更背景

[#294](https://github.com/houta-higuchi/nexus/issues/294) 需在更换存储前验证[既有入口](../cos-spec.md#操作与权限)的授权边界。按[实施记录](0023-cos-implementation.md)登记功能验证。

## 变更内容与范围

使用真实 WebGateway 和 File API 对照 File Admin 的存储管理、上传和下载入口。保留服务独立准入、会话归属、版本归属和[隔离接管](../../../iam/authorization/file-migration.md)的明确文件范围，核对现有审计、错误及敏感内容保护。

## 不涉及范围

不改 IAM 模型、授权清单、发布、已有角色或生产配置，不接触真实云资源、部署或云账号策略。不改变存储协议、任务或 Worker 身份。

## 影响分析

仅复用测试宿主及隔离数据库和磁盘，无新增模块依赖。未接管入口仍沿用 File 应用准入。隔离接管不代表生产已切换，未支持的入口保持关闭。

## 已确认的测试边界

按[验收规格](../cos-spec.md#testing-decisions)执行。

- T04 Integration Test 通过 HTTP 响应、服务请求计数、持久化、对象和审计结果检查允许、拒绝、撤权和依赖故障。不能证明云端身份策略或网络路径。
- T08 Static Analysis 对照现有控制器、公开契约、清单和授权映射，检查路由及权限范围。不能证明生产已发布。
- T09 Build Verification 构建 .NET 解决方案，核对宿主与测试工程。运行时行为另由 T04 判断。

## 最终实施结果

### 入口、清单和映射（T08）

对照[上传与下载](../openapi.yaml)、[文件管理](../../organization/openapi.yaml)、[预览](../../explorer/openapi.yaml)和实际 File 控制器，去除路由模板中的 guid 和 int 约束后，23 项方法与相对路由全部一致。隔离 Transfer 清单中有关上传与下载的 10 项映射均匹配相应控制器。File Admin 经 WebGateway 访问，File 服务的 FileSessionFilter 独立复核。正式配置默认不开放匿名上传，测试用匿名例外仅限 Development 或 Testing 显式启用。实际映射见 [FileEntry](../../../../aspnet-core/modules/file/src/Nexus.File.HttpApi/Filters/FileEntry.cs) 与[隔离清单夹具](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/FileAuthorizationFixture.cs)。

| 现有入口 | 数量 | 未接管部署 | 隔离 Transfer |
| --- | --- | --- | --- |
| 实例管理、探测与默认切换 | 7 | File.Access | 关闭 |
| 普通上传和会话操作 | 8 | File.Access 和会话归属 | Upload 功能，File.Upload 下的 Upload、Create、Find、Get、UploadPart、Correct、Cancel、Complete，仅无目录与标签的新文件及本人会话 |
| 当前与指定版本下载 | 2 | File.Access 和版本归属 | Download 功能，File.Version.Download 与 DownloadVersion，按操作核对文件 ID |
| 版本恢复、预览、缩略图、回收、还原和永久删除 | 6 | File.Access 和相应用途约束 | 关闭 |

不新增应用入口、功能、角色、资源用途、云端身份或发布动作。上传合并、归档及清理的调用和任务身份保持原状。S3 SDK 仍由 File.Storage 引用。隔离机器令牌与 File 用户身份分开验证，未验证云账号策略。未接管的 File.Access 不提供独立的存储管理员角色隔离。

### 隔离验证

- T04 通过[授权矩阵](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileStorageAuthorizationTests.cs)逐项执行 23 个入口，分别经网关和服务直调验证未登录 401、原会话撤销 File 应用准入后下一次请求及后续无准入请求 403、会话依赖故障 503。有效机器令牌直调用户入口返回 401。获准路径验证成功状态和下载内容，预览未配置返回 PreviewDisabled，PDF 缩略图返回 415。核对网关拒绝时目标请求数不增加，跨用户会话及跨文件版本返回 404，业务表、操作记录和磁盘对象不变。校验授权撤回与拒绝审计、操作人、错误和日志，区分 SessionUnavailable 与存储停用的 UploadUnavailable。
- [Transfer 越界下载](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMigrationTests.cs)在网关和服务直调分别检查当前版本和指定版本。对未授权文件发起 Range 请求均返回 403，无响应正文、ETag、Content-Range 和下载文件名。已授权文件与另一文件版本组合返回 404，业务表、操作记录与磁盘对象均未改变。
- T09 在 aspnet-core 下执行 `DOTNET_PROCESSOR_COUNT=1 dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 -p:UseSharedCompilation=false`。37 个项目构建通过，零警告、零错误，含 WebGateway、File API、Worker 和测试工程。独立解决方案构建在主机高负载下中止，完整构建及通用架构测试在集成分支汇总。

Docker 虚拟磁盘空间耗尽，标准 Testcontainers 运行在数据库容器启动时中止。保留测试工程编译输出，另在临时副本将 TestEnvironment 的容器启动替换为回环 PostgreSQL 16.16 独立数据库和 Redis 7.4.7 独立进程，运行真实迁移。临时夹具直接编译时提示运行时程序集版本推断警告。未修改仓库的共享测试基础设施。首次并行构建与测试时两例都出现非预期 503，停止并行构建并按 `DOTNET_PROCESSOR_COUNT=2` 单独复跑，未改变产品超时或测试断言。两份 TRX 分别记录授权矩阵和 Transfer 越界下载各 1/1 通过，零跳过。已核对三个改动源文件的 SHA-256 与测试程序集 PDB 一致。标准容器运行方式见[集成测试说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。上述两例基于隔离磁盘与提交 6c0e0739 的生产代码。同步集成分支 15176602 后，标准 Testcontainers 复跑与完整解决方案构建由集成分支统一验证。
