# .NET 测试设计参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `aspnet-core/` 只有空的 `AGENTS.md`，没有 `.sln`、`.csproj`、测试项目或测试配置。
- 不得假设 `dotnet test`、xUnit/NUnit/MSTest、集成测试宿主或 Testcontainers 存在。
- 技术栈规划为 C# / .NET / ABP / EF Core / RabbitMQ，但当前无可构建工程。

## 设计规则

- 无工程时不得虚构 `TC-U-*` / `TC-I-*`（cases）、`TC-SA-*`、`TC-BV-*` 的可执行命令；不新增解决方案、项目、框架、依赖或测试脚手架。
- 行为验收需要 Unit/Integration 覆盖但当前无可用设施且需新增测试框架/工程时，返回 `needs_input`，不得用 Static Analysis / Build Verification 替代行为验收。
- 任务目标若依赖真实运行且无可用命令/前置环境，在测试用例文档披露为 `BLOCKED` 缺口，不虚构命令与预期。

## TODO

- [ ] 工程出现后补充四类测试的项目布局、命名、fixture、集成测试与 `dotnet test` / `dotnet build` 命令矩阵。
- [ ] 补充模块边界与 ABP 测试约定。
