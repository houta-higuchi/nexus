# 0035 统一登录技术项目和测试资源路径

## 变更背景

[工单 09](../../../../.scratch/dotnet-structure/issues/09-paths.md) 基于 `c526102`。五个技术项目直接放在所属目录下，Desk 示例页留在集成测试根目录。需要让工程、部署命令及测试资源遵循同一套目录约定。

## 变更内容与范围

将 Nexus.Bff、Nexus.WebGateway、Nexus.AuthServer、Nexus.DbMigrator 和 Nexus.Iam.HttpApi.Host 迁入所属目录的 src，更新解决方案、项目引用、运行命令和当前文档。核对 IAM 分层测试和共享夹具，将 Desk 示例页归入 TestData，更新构建复制项及浏览器夹具。

## 不涉及范围

保留站点配置、网关隔离、部署拓扑、业务行为、现有测试项目和数据库模型。不建空项目，不改历史记录及 ADR。

## 影响分析

无新增依赖。仓内命令、跨项目相对链接和第三站点静态资源需要同步更新。静态检查核对目录、路径和引用，构建解决方案并发布四个宿主，使用架构检查、隔离迁移、双站点网关和浏览器集成测试验证真实宿主与资源。

## 最终实施结果

按计划迁移五个生产项目，更新解决方案虚拟目录、项目引用、启动及部署示例、后端规范和四份前端 README 的链接。技术目录未发现独立测试工程。IAM 测试已按业务或职责分组，夹具已在 Fixtures，沿用当前路径。将 [Desk 页面](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/TestData/Desk/index.html) 移至 TestData/Desk，调整输出复制和 BrowserFixture 的 Web 根目录。

### 验证结果

- Static Analysis 首次检查发现五个项目不在 src，19 个活动文件引用旧项目路径。迁移后检查解决方案与项目文件，16 个项目和 25 条依赖关系保持不变，虚拟目录与物理路径一致。当前配置、脚本、命令和文档均未发现旧项目或 Desk 路径，所涉文档本地链接有效。所有生产 C# 源文件内容保持不变。
- Build Verification 第一次构建后输出目录缺少 TestData/Desk/index.html。同步资源路径并重新构建后源文件与输出逐字节相同，旧位置不再输出。解决方案 0 警告、0 错误。四个宿主均成功发布到本地 Release 验证目录，核对了运行时配置与依赖清单中的 Nexus 程序集。
- Integration Test 通过 5 项架构检查、3 项网关测试、1 项隔离空库迁移与重复初始化、2 项真实浏览器集成。合计 11 项通过，0 失败、0 跳过。浏览器通过 HTTPS 启动认证中心、IAM API 与网关，覆盖 IAM 和 File 登录隔离、Desk 页面加载和深链返回。前端复用已核对版本的三个 dist。其余浏览器回归由工单 10 执行。

离线命令从新启动路径列出了全部五条迁移。本机 EF CLI 8.0.8 提示低于运行时 10.0.11，未更改工具版本。空库测试日志仍出现迁移前 AbpPermissionGroups 缺失的 42P01，与[工单 03 的记录](0029-structure-ef.md)一致，初始化断言通过。ThirdClientTests 中 Chrome 退出后 Playwright 驱动滞留，多次确认本工作树、父进程及无子进程后单独释放该驱动，测试进程报告成功。

### 验证命令

在 aspnet-core 下运行。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -m:1 --no-restore
tests=modules/iam/test/Nexus.Iam.IntegrationTests
cmp "$tests/TestData/Desk/index.html" "$tests/bin/Debug/net10.0/TestData/Desk/index.html"
for project in services/src/Nexus.DbMigrator services/src/Nexus.Iam.HttpApi.Host services/src/Nexus.AuthServer gateways/src/Nexus.WebGateway; do
  dotnet publish "$project" -c Release --no-restore -m:1 -o "obj/publish/$(basename "$project")"
done
dotnet ef migrations list --no-connect --no-build --context IamDbContext --project modules/iam/src/Nexus.Iam.EntityFrameworkCore --startup-project services/src/Nexus.DbMigrator
dotnet test "$tests" -m:1 --no-build --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~GatewayTests|FullyQualifiedName~BootstrapTests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
for suite in ThirdClientTests FileSsoTests; do
  NEXUS_BROWSER=1 dotnet test "$tests" -m:1 --no-build --filter "FullyQualifiedName~$suite" --logger 'console;verbosity=normal'
done
```
