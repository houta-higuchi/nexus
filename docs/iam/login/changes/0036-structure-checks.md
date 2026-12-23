# 0036 统一登录架构约束和全量回归

## 背景和变更内容

[工单 10](../../../../.scratch/dotnet-structure/issues/10-checks.md) 基于工单 09 合入版本 `7785345`。现有架构检查覆盖 IAM 分层、模块装配和远程契约。补齐解决方案路径、跨模块引用、手写 C# 声明、职责归属和特殊 HTTP 签名检查，分别用正反例与真实工程验证。

## 变更范围和影响分析

在 IAM 集成工程使用测试专用的 Roslyn 分析 C#。保留既有程序集、DI 和 API 检查。新规则涉及全部 .NET 工程。Domain 仍有业务目录直属类型，按职责移入子目录并同步链接，保持文件内容和命名空间。配置 xUnit 串行运行集成测试，降低并发初始化开销。按测试说明执行包含浏览器的全量回归。

## 不涉及范围

不改变 HTTP、应用契约、领域规则、生产依赖、迁移、数据库模型及部署边界，不以文件名判断业务职责，不跳过必需测试。

## 最终实施结果

- 路径检查先暴露 13 个 Domain 业务目录直属文件。将 2 个实体、5 个领域服务、2 个仓储接口、2 个策略、LoginAttempts 值对象和 LoginResult 结果按职责移动。逐字节比对 13 个文件与基线一致，更新领域项目说明。
- 集成测试私有引用 Microsoft.CodeAnalysis.CSharp 5.0.0。用语法树取代源码文本匹配，检查公开顶级声明、命名空间、显式构造及属性、服务定位和技术类型归属。保留原 IAM 六层引用、程序集与模块反射检查、容器解析和 API 隔离检查。新增对每个控制器操作及所有项目模块入口和引用的检查。
- 首次解决方案扫描发现四个可执行项目的根 Program.cs 分别声明 WebGateway、AuthServer、IamHost 和 Bootstrap。为保留现有入口和公开类型名，文件名规则仅对程序集实际入口类型且文件内声明 static Main 时允许这一差异。已为该边界补充正反例。
- 集成项目通过 xunit.runner.json 关闭测试集合并发。[测试说明](../../../../aspnet-core/docs/testing.md) 记录检查范围和协议边界。

### 验证

- Unit Test 与 Static Analysis 共 65 项专项通过，0 失败、0 跳过。包括 62 个正反例，以及真实解决方案布局与依赖、分层反射、控制器逐操作检查。覆盖 16 个工程与 25 条项目引用。保留的服务解析和 API 描述等检查随全量运行。
- Build Verification 解决方案构建 0 警告、0 错误。前端复用工单 09 三个 dist，已核对 apps Git 树一致和开发 HTTPS 证书。未修改浏览器等待时限、测试断言或生产配置。
- Integration Test 首轮全量 146 项，145 通过、1 失败、0 跳过。应用层 20、领域层 10、持久化层 2 全部通过。集成 114 项中 113 通过。双网关会话续期场景在登录页导航尚未结束时等待用户名输入框超过 30 秒。使用同一构建和原超时设置单独复测 SessionTests，1 项通过。按 TRX 用例名去重，146 项均有通过结果，含全部 15 项浏览器场景，0 遗留失败、0 跳过。首轮集成 114 项的起止时间无重叠，未重现工单 08 的测试宿主崩溃。
- 本次原始日志与 TRX 保存在工单工作树的 aspnet-core/obj 下，未提交构建产物。测试日志中开发证书未受信任的提示不影响隔离浏览器验证，本次未修改操作系统信任设置。

在 aspnet-core 下执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
tests=modules/iam/test/Nexus.Iam.IntegrationTests
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -m:1 --no-restore
dotnet test "$tests" -m:1 --no-build --filter 'FullyQualifiedName~StructureRuleTests|FullyQualifiedName~Solution_projects|FullyQualifiedName~Every_http_action|FullyQualifiedName~Layer_references' --logger 'console;verbosity=normal'
export NEXUS_BROWSER=1
dotnet test Nexus.slnx --no-build -m:1 --logger 'console;verbosity=normal' --logger trx --results-directory "$PWD/obj/regression"
dotnet test "$tests" --filter 'FullyQualifiedName~IntegrationTests.Sessions.SessionTests' --no-build -m:1 --logger 'console;verbosity=normal' --logger trx --results-directory "$PWD/obj/session-retry"
```
