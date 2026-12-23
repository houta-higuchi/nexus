Status: ready-for-agent
Blocked by: 02

# 04 统一时间、ID 和纯技术解析

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q40–41、47、49、61 · [前置 02](02-architecture.md)

## Nexus.Core 与模块装配入口

**现有入口**　NexusIamDomainModule，SessionManager，Application/Authentication/BrowserInfo.cs，LoginHandler。

Core 保持纯 .NET，装配放入消费模块。统一 TimeProvider 与 UTC 设置，普通实体接入适用的 ID 生成器。抽取无 Web 依赖的浏览器解析，保留两个调用方各自回退文案。

**验收示例**　替换测试时钟后精确推进至会话过期边界。

## 技术约束与不涉及范围

技术组件不依赖业务程序集，时钟默认注册允许测试替换。

**不涉及范围**　替换协议密钥、令牌、业务期限或把解析库绑定到 Web。

## 验收条件

- [x] Unit Test 覆盖空 UA、Edge 与 Chrome、30 分钟空闲和 8 小时总期限。
- [x] Static Analysis 验证 Core 无 ABP、Web、EF 或业务引用，Integration Test 验证时钟替换不被默认注册覆盖。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0005](../../../docs/dotnet/framework/changes/0005-core.md) 已核对 `b067117`、`ac45f34`、01 集成 `a05f404`、02 集成 `1607911` 及前置验收。从 02 版本建立独立工作树。新增纯库 [Nexus.Core](../../../aspnet-core/framework/src/Nexus.Core/README.md) 和独立单测，AuthServer 与 IAM Application 直接引用，无新增包版本或 ABP 模块依赖。
- SDK 10.0.107。先以会话和审计 HTTP 响应核对空 UA 的回退文字及 UUID v4，再复现替换时钟时两者时间不一致，修复后单项通过。解析单测 7 通过，解决方案 19 个项目构建 0 警告、0 错误，通用架构 115 通过，IAM 领域 10 通过，IAM 架构 4 通过，授权与登录 2 通过。核对五份 TRX 共 138 项，0 失败、0 跳过。未选择全量回归和浏览器。
- 命令从 aspnet-core 执行。还原日志在 `/private/tmp/nexus-fw-04.rHXXutxb`，其余日志和 TRX 对应下列结果目录。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx -m:1
dotnet test framework/test/Nexus.Core.Tests -m:1 --no-restore --logger trx --results-directory /private/tmp/nexus-fw-04.blp5iBoN
out=/private/tmp/nexus-fw-04.bY7WoUEd
dotnet build Nexus.slnx -m:1 --no-restore
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 --logger trx --results-directory "$out"
dotnet test modules/iam/test/Nexus.Iam.Domain.Tests --no-build -m:1 --logger trx --results-directory "$out"
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~Architecture' --no-build -m:1 --logger trx --results-directory "$out"
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --filter 'FullyQualifiedName~AuthorizationTests|FullyQualifiedName~SessionCreationTests' --no-build -m:1 --logger trx --results-directory "$out"
```
- 本单集成提交 `f128dc2` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
