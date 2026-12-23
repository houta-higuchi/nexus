# 0024 IAM 按 ABP 模块分层

- 背景与评审：应用服务、领域规则和数据库实现集中于 EF 项目。用户已批准按六层项目、模块依赖及分层测试方案重构。
- 内容与范围：拆分 IAM 生产与测试项目，明确应用契约和持久化边界，将管理 API 从宿主迁入 HttpApi，补齐 ABP 模块声明、项目说明、开发规范和架构测试。
- 补充确认：远程应用服务采用 ABP 接口和具名 DTO，控制器与应用实现共享契约，预留后续 HttpApi.Client 接入。本次不生成代理或客户端项目。
- 不涉及范围：前端功能、认证策略、数据库结构、历史迁移、外部 API 契约、部署拓扑及其他业务模块。
- 影响分析：增加同模块程序集与 ABP 包引用，需校验容器装配、项目依赖方向、迁移模型、请求授权及完整浏览器链路。沿用现有数据库提供程序，不更新业务库。

## 实施结果

- IAM 生产代码分为 Domain.Shared、Domain、Application.Contracts、Application、EntityFrameworkCore 和 HttpApi。解决方案共 16 个项目，各自声明 AbpModule、DependsOn 及 README。宿主负责装配，管理控制器归入 HttpApi。仓储抽象位于 Domain，EF Core 负责数据访问。
- 用户、角色、应用与客户端注册、会话、审计五组服务接口继承 IApplicationService。ApplicationService 实现提供可拦截的虚方法，控制器通过构造函数注入同一接口。使用 ABP API 描述验证接口可发现性。登录、令牌及后台协作仍使用本地接口。含密码和密钥的 DTO 属性禁用 ABP 参数审计。
- 测试分为 Domain.Tests、Application.Tests、EntityFrameworkCore.Tests、IntegrationTests，共用 TestBase。保留原有业务用例，补充分层、契约解析、模型快照和服务装配验证。
- 引入 ABP 10.7.1 的分层、授权和 MVC 等包。因 ABP AspNetCore 传递依赖导致 NU1605，将 Microsoft.AspNetCore.Authentication.OpenIdConnect 从 10.0.10 对齐至 10.0.11。未新增迁移，未操作部署数据库。
- 回归中修复测试宿主认证客户端配置覆盖、Redis 异常包装、MVC 状态码映射和 Identity 并发唯一键冲突。共享 EF Core 拦截器统一处理唯一键冲突。测试宿主按启动逆序停止后释放。

## 验证

- `dotnet build Nexus.slnx --no-restore` 通过，0 警告、0 错误。
- 核对 Nexus.slnx 所列 16 个项目的模块声明及 README 链接，`git diff --check` 通过。
- 在 aspnet-core 目录运行 `DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 dotnet test Nexus.slnx --no-build -- xunit.parallelizeTestCollections=false`。Domain.Tests 3 项、Application.Tests 7 项、EntityFrameworkCore.Tests 2 项、IntegrationTests 43 项，合计 55 项通过，0 失败、0 跳过。
- 全量运行时，改密测试关闭 Chrome 后 Playwright 驱动进程滞留，终止该驱动后测试正常结束。使用相同构建单独重跑 `NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter FullyQualifiedName~ProfileTests`，2 项均通过，进程自行退出。
- 本次分层及服务端契约改造已完成。实际 RPC 代理调用留待 HttpApi.Client 接入时验证。
