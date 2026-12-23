# 0006 领域约定、错误与本地化

## 背景和行为基线

[工单 05](../../../../.scratch/dotnet-framework/issues/05-domain.md) 基于 03 集成提交 `bd1d82d`，包含 04 的 `f128dc2`。已核对结构收口 `b067117`、main `ac45f34`、01 `a05f404` 和 02 `1607911`。IAM 的业务应用按五个字段相等，统一会话更新返回新实例。管理端 12 个业务错误中 10 个有中文资源，InvalidRequest 和 Missing 返回无正文的 400、404。禁止删除系统管理员角色时返回 409 和 Nexus.Iam:ProtectedRole。

## 变更内容和范围

通过 HTTP 验证角色操作和已发布错误，通过领域测试验证相等性与会话边界。抽取可复用的资源查找、参数及回退机制，在 IAM 注册并接入管理过滤器。静态检查错误码命名及唯一性，测试示例展示 ABP 聚合及不可变值对象。

## 影响分析

新增纯 .NET 库 Nexus.Domain.Shared 与独立 Nexus.Domain.Tests。IAM Domain.Shared 引用该库并负责模块资源注册。纯库无 ABP 入口，不新增模块依赖。测试工程直接使用集中版本的 Volo.Abp.Ddd.Domain 10.7.1、测试 SDK 与 xUnit。业务层和协议层分工不变。

## 不涉及范围

不改公开 API、HTTP 状态、错误码、数据库模型、迁移、事务与同步撤权。保留 LoginOutcome、UserResult 及按用例的映射，不引入通用结果类、分布式消息或无行为的实体基类。

## 最终实施结果

- [错误资源](../../../../aspnet-core/framework/src/Nexus.Domain.Shared/README.md) 使用 ResourceManager 的文化回退和 .NET 复合格式。缺失键或无法格式化时返回稳定错误码。IAM 在 Domain.Shared 注册资源，AdminFilter 使用构造注入，移除原静态 ResourceManager。HTTP 复核了空 400、404，以及角色重复、禁止改权及禁止删除时的 409、错误码和中文提示。接入前角色测试在后续分页查询收到 503，接入后原场景完整通过，未放宽断言或超时。
- [静态检查](../../../../aspnet-core/test/Nexus.Architecture.Tests/Rules/ErrorCodeRules.cs) 对所有生产程序集的公开 *ErrorCodes 字符串常量检查格式和重复。真实模块装配验证 12 个稳定错误码及 10 条带正文的中文消息。业务应用五字段相等、会话返回新实例的回归通过，EF 模型无待迁移差异。
- 与设计清单的差异是暂不单建 Nexus.Domain 项目。IAM 模型无法直接改为按键比较的通用聚合，现有 ABP 能满足普通领域模型需求。[Product 示例](../../../../aspnet-core/framework/test/Nexus.Domain.Tests/Products/ProductTests.cs) 直接使用 BasicAggregateRoot 和 ValueObject，展示不可变值按组成值比较及非法更名保留原状态。业务类型自行定义相等和哈希，不增加空包装。
- 24 项目构建成功，0 警告、0 错误。按各组最后一次有效验证计 145 通过、0 失败、0 跳过。详细命令、早期失败与 TRX 路径见工单 05。浏览器和全量回归留在工单 19。
