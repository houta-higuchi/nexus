Status: ready-for-agent
Blocked by: 01

# 02 独立通用架构检查

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q62–65、67、72 · [前置 01](01-baseline.md)

## test/Nexus.Architecture.Tests

**现有入口**　IAM IntegrationTests/Architecture/ArchitectureTests.cs，Nexus.slnx，docs/coding-conventions.md。

提取通用规则到 test/Nexus.Architecture.Tests。自动发现业务层和纯技术项目，按允许方向和实际需加载的模块核对引用。保留 IAM API 描述测试，同步调整旧的逐项注册、LINQ 和显式控制器规范，保留手写代码规范。

**验收示例**　纯 Core 无 Module 通过，Framework 引用 IAM 失败。

## 技术约束与不涉及范围

按项目性质建立规则，保留对未授权引用的失败断言。

**不涉及范围**　新增 Analyzer、放松现有业务隔离约束。

## 验收条件

- [x] Static Analysis 检出反向引用、跨模块实体、Application 引入 EF、契约泄露实体、服务定位器及重复发布。
- [x] Unit Test 正反例覆盖纯库、缺失 DependsOn、显式和约定式 API 的区别，现有 IAM 规则可追溯。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0003](../../../docs/dotnet/framework/changes/0003-architecture.md) 基于 01 集成版本 `a05f404`，核对 `b067117`、`ac45f34` 及 01 验收。通用检查迁入 [Nexus.Architecture.Tests](../../../aspnet-core/test/Nexus.Architecture.Tests/README.md)，IAM 保留六层依赖、权限、服务解析和真实 API 验收。
- 已分别复现技术项目误判、引用越界、纯库被强制要求模块、约定发布与手写控制器冲突、嵌套实体与查询对象泄露。提取后独测 111 项和真实扫描 3 项均通过，再移除 IAM 的通用规则副本。后续增加按键解析服务的反例。
- 在 aspnet-core 下使用 SDK 10.0.107 和 `DOTNET_PROCESSOR_COUNT=2` 运行下列命令。17 个项目构建 0 警告、0 错误，通用检查 115 通过，IAM 专项 4 通过，均为 0 失败、0 跳过。未选择浏览器或全量回归，保留给集成验收。日志和两份 TRX 位于 `/private/tmp/nexus-fw-02.xYvf53lq`。

```sh
out=/private/tmp/nexus-fw-02.xYvf53lq
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx --no-restore -m:1
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 --logger trx --results-directory "$out"
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Architecture' --logger trx --results-directory "$out"
```
- 本单集成提交 `1607911` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
