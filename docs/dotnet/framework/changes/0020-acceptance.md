# 0020 首期全量回归与文档收口

## 背景与基线

[工单 19](../../../../.scratch/dotnet-framework/issues/19-acceptance.md) 复核 [01 兼容基线](../../../../aspnet-core/docs/framework/baseline.md) 与 [18 隔离示例](../../../../aspnet-core/docs/framework/getting-started.md)。结构收口 `b067117` 和 main `ac45f34` 已包含在集成历史中。18 的 `59ad7bf` 与 17 的 `f7db432` 已合入，以后者建立独立工作树。IAM 五组共 23 个远程操作、迁移与快照、统一会话及两个站点的隔离为兼容基线。新模块通过公开装配入口和标准仓储实现读写与只读两条路径。

## 内容与范围

核实现有依赖图、接入步骤、扩展边界和测试入口，回填工单集成提交与回退依据。按[测试规范](../../../../aspnet-core/docs/testing.md)执行架构规则、示例、默认全量及含浏览器全量测试，发布并从发布目录启动四个宿主。

## 不涉及范围

不改变代码、前端、协议、数据库、生产部署或历史记录。发布仅用于本机隔离验证，不分发包或上线服务。P1/P2 保留触发条件。

## 影响分析

仅更新现行文档、工单与本记录。无项目、包版本、模块依赖或部署入口变更。临时数据库和缓存由 Testcontainers 管理，验证不连接共享数据。

## 验收版本与回退

验收提交为 `628b1c1f9b7b32efd6fcd82d78592f0f6b9a790a`。与 `f7db432` 的差异仅有 Markdown。各单按集成顺序列出实现与集成提交。表中集成提交和上一行之间的净差异是本单增量，含并行合并时对共享文件的处理。第一行以前的规格版本为 `38066fd`。

| 工单 | 实现 | 集成 |
|---|---|---|
| [01 冻结结构重构后的兼容基线](../../../../.scratch/dotnet-framework/issues/01-baseline.md) | `a05f404` | `a05f404` |
| [02 独立通用架构检查](../../../../.scratch/dotnet-framework/issues/02-architecture.md) | `1607911` | `1607911` |
| [04 统一时间、ID 和纯技术解析](../../../../.scratch/dotnet-framework/issues/04-core.md) | `f128dc2` | `f128dc2` |
| [03 提取通用测试装配和容器](../../../../.scratch/dotnet-framework/issues/03-test-base.md) | `d4256ee` | `bd1d82d` |
| [05 领域约定、错误与本地化](../../../../.scratch/dotnet-framework/issues/05-domain.md) | `e1ab50f` | `e1ab50f` |
| [11 统一出站 HTTP 客户端](../../../../.scratch/dotnet-framework/issues/11-http-client.md) | `612b653` | `e882f48` |
| [14 Redis 连接与 BFF 接入](../../../../.scratch/dotnet-framework/issues/14-redis.md) | `36f6824` | `f9c0de6` |
| [07 通用 DbContext、仓储与映射发现](../../../../.scratch/dotnet-framework/issues/07-ef-registration.md) | `9e367ad` | `89fc3cd` |
| [15 统一 Data Protection 装配](../../../../.scratch/dotnet-framework/issues/15-data-protection.md) | `ea059b0` | `ea059b0` |
| [06 通用分页契约与参数校验](../../../../.scratch/dotnet-framework/issues/06-contracts.md) | `dec6139` | `8a09e36` |
| [09 应用服务、查询与输出映射](../../../../.scratch/dotnet-framework/issues/09-application.md) | `ecd1e1c` | `ecd1e1c` |
| [08 持久化异常、事务与迁移](../../../../.scratch/dotnet-framework/issues/08-ef-persistence.md) | `3c7fb4d` | `5ae3eaf` |
| [12 宿主启动与默认请求管道](../../../../.scratch/dotnet-framework/issues/12-web-pipeline.md) | `f284363` | `90d76d3` |
| [16 周期任务与审计清理迁移](../../../../.scratch/dotnet-framework/issues/16-workers.md) | `3abf98c` | `0ad5535` |
| [10 统一授权元数据与操作审计](../../../../.scratch/dotnet-framework/issues/10-authorization.md) | `6f9273f` | `39e9e0f` |
| [13 HTTP 发布、错误与契约边界](../../../../.scratch/dotnet-framework/issues/13-http-api.md) | `e5dde5a` | `e5dde5a` |
| [18 独立 Product 与 Category 开发体验验收](../../../../.scratch/dotnet-framework/issues/18-sample.md) | `59ad7bf` | `59ad7bf` |
| [17 IAM 与宿主联合兼容性复验](../../../../.scratch/dotnet-framework/issues/17-iam-integration.md) | `4c2a41e` | `f7db432` |
| [19 首期全量回归与文档收口](../../../../.scratch/dotnet-framework/issues/19-acceptance.md) | `628b1c1` | `37bf452` |

回退时先按 [Blocked by 依赖](../../../../.scratch/dotnet-framework/design.md#p0-工单与并行顺序) 找到依赖本单的后续工单，逆序撤回相关增量，核实共享项目表、包版本、模块装配和宿主入口仍保留其他功能。单独回退某项前复核实际项目引用。例如撤回 PostgreSQL 组件前先处理依赖它的持久化与样例。保留已有迁移、数据库、密钥环和变更历史。按受影响的消费者重跑架构、宿主与协议回归。

## 实际差异

- 从 01 的 16 个项目、25 条直接引用变为 44 个项目、84 条直接引用。在 17 对照的 43 个项目之外，18 增加了一个独立的 [Product 与 Category 测试工程](../../../../aspnet-core/framework/test/Nexus.Sample.IntegrationTests/README.md)。无新增生产部署单元。[项目依赖图](../../../../aspnet-core/docs/framework/dependency-graph.md) 按实际 ProjectReference 核对。
- 领域类型直接使用 ABP 和 Nexus.Domain.Shared，未另建空的 Nexus.Domain 库。出站客户端项目名为 Nexus.HttpClients。基础测试与真实容器分别放在 Nexus.TestBase 和 Nexus.Integration.TestBase。标准服务显式选择发布，IAM 保留手写控制器。协议、配置和追踪差异见 [17 的逐项对照](../../../../aspnet-core/docs/framework/baseline.md#框架接入后的差异)。
- 快速入门给出按程序集注册和实际宿主创建代码。隔离示例使用 TestServer 和自己的迁移。生产模块继续遵循六层规范。P1 模板、脚手架、Analyzer、缓存、锁、代理及 P2 消息与文件能力按[后续条件](../../../../.scratch/dotnet-framework/design.md#后续建设条件)另行评估。

## 最终实施结果

- **Build Verification** 44 个项目还原、构建成功，零警告、零错误。四个 Release 入口全部启动。使用 Production 配置、临时证书与隔离资源，迁移程序连续两次退出 0。认证发现、登录页、匿名 API、IAM 和 File 网关首页、匿名用户与错误 Host 共 9 项 HTTPS 检查通过。部署入口和页面内容与预期一致。
- **Static Analysis** 通用架构 127 项、IAM 架构 5 项、解决方案 ArchitectureTests 筛选 17 项均通过。相对链接、锚点与快速入门 5 个代码片段对照通过。IAM 迁移与模型快照保持不变。
- **Unit Test 与 Integration Test** 默认全量 341 项通过，按设计跳过 15 项浏览器测试。单独启用浏览器后同一套 356 项全部通过，零失败、零跳过。此前容器故障影响的四组工单均已由标准容器复验。应用注册场景的 Chrome 退出后，仅结束本轮滞留的 Playwright 驱动。该项在原轮次和独立复测中均通过，复测时驱动自行退出。
- [工单 19 的命令与产物](../../../../.scratch/dotnet-framework/issues/19-acceptance.md#comments)记录环境、前端来源、独立复测、默认跳过项和实际测试范围。
