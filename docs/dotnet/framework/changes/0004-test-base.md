# 0004 提取模块与集成测试装配

## 背景和行为基线

[工单 03](../../../../.scratch/dotnet-framework/issues/03-test-base.md) 从 02 集成提交 `1607911` 开始，已核对结构收口 `b067117`、main `ac45f34` 和 01 基线 `a05f404`。现有 IAM 测试通过 ModuleFixture 启动 ABP 和 Autofac、替换配置、创建作用域并关闭应用。多个登录与网关测试分别创建 PostgreSQL 16 和 Redis 7，登录、迁移、种子、权限及多站点流程由 IAM 安排。

## 变更内容与范围

将通用模块装配迁到 framework/test，验证回调异常和取消后的清理、配置与测试时钟隔离。为集成测试提取独立的容器与宿主生命周期，验证两次运行数据隔离及真实 IAM 登录。同步测试入口、工程清单与组件文档。

## 影响分析

Nexus.TestBase 替换无业务逻辑的 Nexus.Iam.TestBase，沿用 Volo.Abp.Core、Volo.Abp.Autofac 和 AbpAutofacModule。IAM 四个测试模块直接引用并依赖 NexusTestBaseModule。Nexus.Integration.TestBase 仅供集成测试，复用 ASP.NET Core 与 Testcontainers.PostgreSql、Testcontainers.Redis，无 ABP 模块。两库各设独立测试项目，沿用已配置的 xUnit 与测试 SDK。容器测试直接使用 StackExchange.Redis 和 Npgsql 读写，在 Directory.Packages.props 补列已有传递版本 Npgsql 10.0.3。宿主独测通过 Microsoft.AspNetCore.TestHost 启动。生产依赖不变。

## 不涉及范围

不引入共享业务数据，不改生产宿主、数据库结构、公开契约或登录规则。纯单元测试不依赖 Docker。

## 最终实施结果

- [模块夹具](../../../../aspnet-core/framework/test/Nexus.TestBase/Fixtures/ModuleFixture.cs) 以异步作用域运行回调。每次复制配置，按需注入可控 UTC 时钟。负对照确认未执行关闭时只释放了作用域，直接复用同一配置时改动会污染下一次运行。修复后异常与取消均保留原异常、先释放资源再关闭模块，配置与时钟不串用。
- [集成测试环境](../../../../aspnet-core/framework/test/Nexus.Integration.TestBase/Fixtures/TestEnvironment.cs) 按实例启动数据库、缓存和宿主，接受调用方提供的迁移回调，清理时逆序处理资源。两个同时存在的环境可使用相同表、相同 Redis 键读回各自写入的值。两个 TestServer 的 HTTP 请求和取消后的逆序关闭均已验证。
- IAM 的持久化测试成功解析仓储并核对迁移快照后移除旧基座。AdminFixture、BrowserFixture 与独立的认证、网关、初始化测试已接入。登录、授权码、锁定和网关等 8 项 HTTP 与初始化专项通过后移除旧时钟。业务种子与权限夹具仍由 IAM 项目维护。
- 详细命令及 TRX 目录见[工单记录](../../../../.scratch/dotnet-framework/issues/03-test-base.md#comments)。浏览器回归和完整解决方案的测试交由工单 19 统一执行，本单只核对前端版本、开发证书及 Chrome 环境。
- 先后验证模块基座 4 项、集成支持库 2 项、通用架构 115 项、IAM 领域 10 项、应用 20 项、持久化 2 项、HTTP 与初始化 8 项、IAM 架构 4 项，各通过轮均无失败和跳过。同步 04 后保留双方的项目和文档，将新增的会话测试改为使用 TestClock。22 个项目构建无警告和错误。复验通用方案检查 3 项与真实登录后的会话、审计时间一致性 1 项均通过。
