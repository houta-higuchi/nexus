# Nexus.Iam.IntegrationTests

ABP 模块入口为 [NexusIamIntegrationTestsModule](NexusIamIntegrationTestsModule.cs)。

本项目用 xUnit 验证 IAM 的公开行为，覆盖数据库初始化、认证中心、IAM 管理 API、网关和浏览器跨站登录。测试通过项目引用启动宿主，使用 Testcontainers 创建隔离的 PostgreSQL、Redis 和 Nacos 实例。无需启动日常开发数据库或预览服务。

## 选择测试范围

在 `aspnet-core/` 下使用 .NET 10 SDK。运行集成测试前启动 Docker，确保可获取容器镜像。

```sh
dotnet build modules/iam/test/Nexus.Iam.IntegrationTests/Nexus.Iam.IntegrationTests.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~BootstrapTests
dotnet test Nexus.slnx
```

默认运行会跳过使用 [BrowserFactAttribute](Fixtures/BrowserFactAttribute.cs) 标记的浏览器用例。要验证完整登录流程，先按[部署指南](../../../../../docs/iam/login/deployment.md)构建 SSO、IAM Admin、File Admin 的 `dist`，安装 Google Chrome 并确认本机有开发 HTTPS 证书。回到 `aspnet-core/` 执行以下命令。

```sh
dotnet dev-certs https --check
NEXUS_BROWSER=1 dotnet test Nexus.slnx --filter FullyQualifiedName~DeliveryTests
NEXUS_BROWSER=1 dotnet test Nexus.slnx -m:1 --logger trx
```

[xUnit 配置](xunit.runner.json) 关闭本工程测试集合并发。最后一条还限制 MSBuild 并发并输出 TRX 明细，可按开始和结束时间核对串行执行情况。检查失败数和跳过数均为零。使用 `--no-build` 前必须确认当前配置的项目已重新构建。

[Inspection](Fixtures/Inspection.cs) 在测试工作单元内创建带构造函数依赖的夹具。业务测试按场景选用身份、审计、种子或管理夹具。[架构测试](Architecture/ArchitectureTests.cs) 核对项目、C# 源码、模块依赖及服务边界。检查范围和例外见[测试说明](../../../../docs/testing.md)。

[Desk 示例页](TestData/Desk/index.html) 随项目复制到输出目录下的 `TestData/Desk/`。[BrowserFixture](Fixtures/BrowserFixture.cs) 在第三个站点启动时将该目录作为 Web 根目录。

## Nacos 配置与审计清理

[真实服务测试](Configuration/NacosIntegrationTests.cs)通过 [NacosFixture](Fixtures/NacosFixture.cs) 启动 `nacos/nacos-server:v3.2.4` 和 `postgres:16-alpine`。使用本机 Docker，Nacos 只向回环地址映射随机端口。夹具启用鉴权，用临时管理员发布配置，IAM API 只持有目标文档的只读账号。运行前清除终端中的 `Audit__RetentionDays` 覆盖。首次运行需拉取镜像。Nacos 只启用配置服务。两个测试容器各自使用临时内存盘存放 Derby 和 PostgreSQL 数据，退出时删除。

在资源受限的 Docker 环境中，Nacos 首次初始化可能较慢。夹具默认等待 5 分钟就绪，测试进程可设置 `NEXUS_NACOS_WAIT_MINUTES`（正整数）。单次就绪探测最多 15 秒，容器中途退出会报告退出码。仅本组真实服务测试将 Derby 连接和夹具管理操作时限各设为 5 分钟，并通过 `Nacos:TimeoutSeconds` 为 IAM API 登录与读取配置预留总计 180 秒。宿主默认值仍为 10 秒，超时行为由 [NacosStartupTests](Configuration/NacosStartupTests.cs) 验证。

在 `aspnet-core/` 下运行以下命令，可同时核对原有审计行为。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~NacosIntegrationTests|FullyQualifiedName~AuditTests'
# Docker 环境启动较慢时单跑真实配置中心用例
NEXUS_NACOS_WAIT_MINUTES=45 DOTNET_PROCESSOR_COUNT=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~NacosIntegrationTests'
```

[审计断言](Fixtures/AuditFixture.cs)从同一个 IAM API 宿主作用域调用安全历史服务。以未来的固定清理时点构造两条记录，避免宿主启动时的清理任务抢先删除测试记录。管理员在清理前后按请求 ID 查询，验证 7 天策略只保留 6 天前的记录。

夹具通过 Nacos 客户端 API 确认发布和删除可见，随后再启动 IAM API。用例检查匿名读取与只读身份删除均被拒绝，在其他命名空间、分组和 Data ID 放入不同保留期，验证删除目标后宿主启动失败。断网用例在发布新版本后暂停容器，检查现有宿主仍读到旧值，再恢复容器并重启宿主，检查新值生效。

## 定位失败

| 场景 | 建议先看 |
| --- | --- |
| 文件、目录、模块与 HTTP 签名的正反例 | [StructureRuleTests](Architecture/StructureRuleTests.cs) |
| 分层依赖、接口解析与远程 API 描述 | [ArchitectureTests](Architecture/ArchitectureTests.cs) |
| IAM 模块映射解析与两种应用输出 | [ApplicationMappingTests](Applications/ApplicationMappingTests.cs) |
| 空库迁移、重复初始化 | [BootstrapTests](Bootstrap/BootstrapTests.cs) |
| 用户软删除唯一索引、业务应用并发冲突 | [DatabaseConstraintTests](Bootstrap/DatabaseConstraintTests.cs) |
| 授权码、PKCE、回调和登录保护 | [AuthorizationTests](Authentication/AuthorizationTests.cs)、[ProtectionTests](Authentication/ProtectionTests.cs) |
| 用户与角色管理 | [UserManagementTests](Users/UserManagementTests.cs)、[RoleTests](Roles/RoleTests.cs)、[RoleBrowserTests](Roles/RoleBrowserTests.cs) |
| 注册应用和客户端 | [RegistrationTests](Registration/RegistrationTests.cs)、[RegistrationBrowserTests](Registration/RegistrationBrowserTests.cs) |
| 管理端授权、个人登录记录归属、审计清理提交与回滚 | [AdminFixture](Fixtures/AdminFixture.cs)、[AuditTests](Auditing/AuditTests.cs) |
| 深链、跨站免登与退出 | [BrowserFixture](Fixtures/BrowserFixture.cs)、[DeepLinkTests](Gateway/DeepLinkTests.cs)、[FileSsoTests](Gateway/FileSsoTests.cs) |
| 管理员首次改密、创建用户、分配角色与撤权 | [DeliveryTests](Administration/DeliveryTests.cs) |
| 动态接入第三个应用 | [ThirdClientTests](Gateway/ThirdClientTests.cs) |

若只运行了常规测试，先检查 `NEXUS_BROWSER`。若浏览器页面缺失或仍展示旧内容，检查三个前端的构建产物。排查容器启动问题时先用 `docker info` 确认当前用户可以连接 Docker 引擎。
