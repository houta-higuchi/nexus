---
name: test-case-impl
description: 内部阶段参考（待完善）：测试实现与红测阶段的测试根、Bash 允许列表、四类测试红测/基线分类与测试文件指纹规则；由 test-case-impl-agent 读取。不是用户入口 Skill，权威规则在 Agent 文件与 workflow.md。
disable-model-invocation: true
---

# 测试实现与红测阶段参考（简版，待完善）

## 用途与读者

供 `test-case-impl-agent` 在单个 Plan 步骤内编写 Unit/Integration cases 测试代码、执行本步骤 red profile 并读取证据时参考。Agent 文件、已批准测试用例文档与 `workflow.md` 优先于本参考。

测试类型仅限 Unit Test、Integration Test、Static Analysis、Build Verification 四类：

- Unit/Integration `cases[]`：在授权测试根内编写测试文件与夹具，通过 runner 执行已批准 `red` profile，由 reducer 核对 `RED_OK`。
- Integration `checks[]`、Static Analysis、Build Verification：**不写测试文件或夹具**，只通过 runner 执行已批准的 `exit-code` red profile 记录基线（`expected.red` 可为 `fail / pass / not_applicable`），不得称为 TDD 红测。

## 栈参考选择

| 栈 | 参考文件 | 当前已知能力 |
| --- | --- | --- |
| .NET | `references/dotnet.md` | 无可构建工程，不得创建测试项目 |
| Python | `references/python.md` | 为空，不得创建 pytest 工程 |
| Vue | `references/vue.md` | 无应用单测，不得使用 Vben vendor 测试 |

## 红测规则

- 只通过 `.claude/workflow/tools/test-evidence/runner.py` 执行本步骤已批准的 red profile；不直接运行测试/构建命令，不运行 green/final、全量、其他步骤或非批准 profile。
- runner 负责运行前后测试文件 SHA-256、锁、超时、日志与 artifact 哈希；不要手工计算或修改证据。checks-only 步骤无测试文件，指纹在 summary 中为空/`N/A`。
- 运行后用 `reducer.py` 生成 `evidence-summary.json`；`red_ok` 只由本步骤 `red_verdict: RED_OK` 得出，不自行解析报告或自报 PASS。
- `RED_INVALID / BLOCKED / INCOMPLETE` 必须按 summary `blockers` 路由：测试实现缺陷才修复并重跑，设计/命令/预期/覆盖问题回测试设计；缺工程/命令/工具记 `BLOCKED`。
- Bash 只用于 runner/reducer 与只读查看证据；禁止安装、锁文件、快照、发布、破坏性命令；不得执行或补造四类之外的测试（含手工）。

## TODO（待完善）

- [ ] 补齐各栈测试根、文件命名、fixture 与 runner 约定。
- [ ] 补齐 Unit/Integration 红测与 checks 基线的分类示例及重试边界。
- [ ] 增加真实测试实现案例。
