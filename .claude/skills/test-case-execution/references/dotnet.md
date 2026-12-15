# .NET 测试执行参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `aspnet-core/` 没有 `.sln`、`.csproj` 或测试项目；当前不存在可执行的 `dotnet test`。
- 无工程时不得安装 SDK 包、创建项目或模拟测试输出。

## 执行规则

- 绿测/最终验证遇到 .NET 必需步骤且 manifest 无可用 profile/工程/命令时记 `BLOCKED`，不得 PASS。
- 仅通过 runner 执行已批准 profile；checks（Static Analysis / Build Verification / Integration check）核对 `exit-code` 结果，Integration check 须确认 `preconditions` 满足，不满足记 `BLOCKED`。
- 不修改文件；临时文件只写 `/tmp`。
- 指纹：无测试文件（checks-only）记 `N/A`；有测试文件由 runner 计算、reducer 核对，不手工计算。

## TODO

- [ ] 工程出现后补充 `dotnet test`、构建、集成测试与输出解析。
- [ ] 补充 ABP 模块测试与回归范围。
