# .NET 测试实现参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `aspnet-core/` 没有 `.sln`、`.csproj`、测试项目或测试配置。
- 不存在可用的 `dotnet test` 目标；不得创建解决方案、项目、xUnit/NUnit/MSTest 或测试配置。

## 实现规则

- 当前 .NET 步骤没有 Unit/Integration cases 测试根，不写测试文件；若本步骤只有 checks（Static Analysis / Build Verification / Integration check），不写文件，只通过 runner 执行已批准 `red` profile 记录基线。
- 若已批准映射要求 .NET 行为验收（`TC-U-*` / `TC-I-*` cases）但无可用测试工程，返回 `blocked`，由 Skill 回退测试设计/Plan；不得新建工程或测试脚手架。
- 不得安装 NuGet 包、修改锁文件或生成脚手架。
- 红测/基线证据按 Agent 输出契约返回；无测试文件时指纹记 `N/A`。

## TODO

- [ ] 工程出现后补充测试根、项目布局、fixture、ABP/EF 集成测试与红测命令。
- [ ] 补充测试文件哈希与共享测试项目规则。
