---
name: test-case-execution
description: 内部阶段参考（待完善）：测试执行阶段的 green/final 四类测试语义、测试指纹核对、前置条件与失败归属；由 test-case-execution-agent 读取。不是用户入口 Skill，权威规则在 Agent 文件与 workflow.md。
disable-model-invocation: true
---

# 测试执行与独立验证阶段参考（简版，待完善）

## 用途与读者

供 `test-case-execution-agent` 在 green（步骤绿测）与 final（最终独立验证）阶段参考。Agent 文件、已批准测试用例文档与 `workflow.md` 优先于本参考。

测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类：cases 逐用例核对并校验测试指纹；checks 核对单个 `exit-code` 检查（Integration check 还须确认 `preconditions` 满足）。

## 栈参考选择

| 栈 | 参考文件 | 当前已知能力 |
| --- | --- | --- |
| .NET | `references/dotnet.md` | 无可构建工程，相关必需步骤记 BLOCKED |
| Python | `references/python.md` | 无工程，相关必需步骤记 BLOCKED |
| Vue | `references/vue.md` | 应用根 typecheck/build；无应用单测 |

## 阶段要点

- 不执行红测；红测由 `test-case-impl-agent` 通过 runner 完成。
- 只通过 `.claude/workflow/tools/test-evidence/runner.py` 执行已批准 green/final profile，再用 `reducer.py` 生成 `evidence-summary.json`；不直接运行测试/构建命令。
- green：核对 red summary 与步骤裁决，运行 green profile；只有 summary `GREEN_OK` 才可 `green_ok`。指纹与 red/green 一致性由 reducer 校验；checks-only 步骤无测试文件，指纹记 `N/A`。
- final：独立运行全部 final profile；只有 summary `FINAL_PASS`（含 `latest_attempt_complete: true`、`progress.unverified == 0`、`progress.blocked == 0`）才可裁决 PASS。
- final 必须覆盖全部 required 的四类 TC 与 `test-plan.md` 映射到四类的回归项；缺必需覆盖、仅人工项或四类之外覆盖记 `BLOCKED` 并路由测试设计/上游，不得以 `UNVERIFIED` 或口头检查计通过。
- 前置条件不满足（如 Integration check 所需服务/数据）、缺工程/命令/adapter/profile 记 `BLOCKED`；未跑完记 `INCOMPLETE`；二者都不能 PASS。
- 失败归属：产品行为→产品代理；Unit/Integration cases 测试代码/夹具→impl；用例/命令/预期/覆盖→design；Plan 缺口→plan-agent；功能切片缺口→feature-agent + Gate 2；文档→Skill。

## TODO（待完善）

- [ ] 补齐各栈四类测试的 green/final 命令矩阵与输出解析。
- [ ] 补齐共享测试文件、快照与回归范围规则。
- [ ] 增加失败归属与恢复案例。
