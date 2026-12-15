---
name: test-case-design
description: 内部阶段参考（待完善）：测试用例设计阶段如何按四类测试（Unit Test、Integration Test、Static Analysis、Build Verification）与栈选择测试策略、命令与测试实现映射；由 test-case-design-agent 读取。不是用户入口 Skill，权威规则在 Agent 文件与 workflow.md。
disable-model-invocation: true
---

# 测试用例设计阶段参考（简版，待完善）

## 用途与读者

供 `test-case-design-agent` 在 Gate 5 前参考：按技术栈核对真实测试能力，设计四类用例/检查、预期初始结果与测试实现映射。Agent 文件、`docs/development/workflow.md`、`plan-contract.md` 与已批准文档优先于本参考。

## 四类测试与编号

| 类型 | TC 编号 | manifest 载体 | adapter | 说明 |
| --- | --- | --- | --- | --- |
| Unit Test | `TC-U-*` | `cases[]`（`kind: unit`） | `junit-xml` 或 `trx` | 写测试代码，TDD 红测 |
| Integration Test | `TC-I-*` | `cases[]`（`kind: integration`）或 `checks[]`（`kind: integration`） | `junit-xml`/`trx` 或 `exit-code` | cases 写测试代码；check 为单一命令、不写代码，须披露 `preconditions` |
| Static Analysis | `TC-SA-*` | `checks[]`（`kind: static_analysis`） | `exit-code` | 不写测试代码；typecheck / lint / 静态契约与文档一致性 |
| Build Verification | `TC-BV-*` | `checks[]`（`kind: build_verification`） | `exit-code` | 不写测试代码；编译 / 构建 / 打包 |

正向/负向/边界/回归/一致性只作为覆盖意图标签（`functional / negative / boundary / regression / consistency`），不是类型。不存在手工用例、`UNVERIFIED` 结论或四类之外的测试。

## 栈参考选择

| 栈 | 参考文件 | 当前已知能力 |
| --- | --- | --- |
| .NET | `references/dotnet.md` | `aspnet-core/` 无可构建工程 |
| Python | `references/python.md` | `fast-api/` 为空 |
| Vue | `references/vue.md` | 仅 `typecheck` / `build`，无应用单测 |

## 阶段要点

- 每个 Plan 步骤至少一个 TC：Unit/Integration cases 或 checks，`docs` 步骤至少一个 `TC-SA-*`（文档/链接/一致性检查），可构建步骤映射 `TC-BV-*`。
- 行为验收只能由 Unit Test 或 Integration Test 覆盖；不得用 Static Analysis / Build Verification 替代行为验收。四类无法覆盖的必需验收/`FS-*`/步骤（如无可用 Unit/Integration 设施且需新增框架/工程）返回 `needs_input`，不得进入 Gate 5。
- Full 的追踪矩阵必须包含 `FR/AC/FS` 维度：每个 `FS-*` 至少有四类之一的 TC 覆盖；Lite 无功能拆分，写「不适用」。
- 新行为 case 预期 `fail`；回归/特征化 case 预期 `pass`；check 的 red 可为 `fail / pass / not_applicable`（red 只记录基线）；green/final 一律 `pass`；基础设施阻塞记 `BLOCKED`。
- 测试实现映射必须逐步骤写测试根、测试文件（checks-only 为 N/A）、夹具、覆盖类型、red/green/final profile、adapter、artifact、预期与指纹范围；命令只在 manifest 中维护。
- 每个 Plan 步骤至少定义 red、green profile；final profile 覆盖全部 required 四类 TC。同一 profile 的 required 项 `kind` 必须一致；只使用已注册 adapter（`junit-xml` / `trx` 仅 cases、`exit-code` 恰好一个 check）。`.NET` 栈使用 `trx` adapter 对接 `dotnet test --logger trx`，selector 用全局唯一方法名。
- `cases[].test_file` 必须被 `fingerprints.include` 按路径模式覆盖（不要求测试文件已存在）；checks-only 的 manifest 允许 `fingerprints.include: []`。`preconditions` 需写清环境/服务/端口/数据前置，不满足执行代理记 `BLOCKED`。
- 测试文件不得与 Plan 产品文件重叠；不得新增框架、依赖或测试工程；无真实命令时不得虚构。
- 写 `<NNNN-slug>.test-manifest.json` 时 `source.test_cases_sha256` 留空；Skill 运行 `manifest.py freeze/lint/hash`，批准哈希写入 test-cases State 审批记录。不得伪造哈希。

## TODO（待完善）

- [ ] 补齐各栈测试根、文件命名、fixture 与 checks-only 示例。
- [ ] 补齐 Unit/Integration/Static Analysis/Build Verification 四类命令矩阵与示例。
- [ ] 增加真实变更的测试用例设计案例。
