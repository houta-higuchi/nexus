# test-evidence 工具 Gate 5 缺陷修复与 TRX adapter

> 变更编号：ARCH-CHG-0010
> 状态：已完成（2026-12-15 人工批准并实施，工具自测与静态检查通过）
> 设计范围：修复 test-evidence 工具链在 Gate 5 阻塞的两处缺陷（manifest 指纹覆盖按路径模式匹配、reducer 允许混合 manifest 中 checks-only profile 空指纹），并新增 `trx` adapter 接入 .NET 内置 `dotnet test --logger trx` 输出。
> 前提约束：保留 ARCH-CHG-0006/0007 建立的 manifest schema 与规范哈希、runner 唯一执行、reducer 裁决枚举与最终裁决规则、四类测试封闭集合、Full 五道门禁 / Lite 唯一 HITL、State 证据区格式；不新增任何 NuGet 包、测试框架或仓库顶层目录。
> 已确认决策（2026-12-15 人工确认）：① 两处工具缺陷新建独立架构变更修复，ARCH-CHG-0009 暂停在测试用例阶段（Gate 5 前）；② 不接受在测试工程内新增 `TestSupport/junit_evidence.py` 夹具；③ S-2～S-9 使用 .NET 内置 `dotnet test --logger trx --results-directory {{evidence_dir}}`，新增 `trx` adapter（registry + TRX `UnitTestResult` 解析 + 自测 + 文档），并入本变更；selector 沿用全局唯一方法名；④ 编译失败（`dotnet test` 非零退出且未产出 TRX）在 trx adapter 中按「profile 所需 cases 全部 failed」处理（详见 §6.3.4，随本记录评审确认）。

## 1. 基本信息

- 变更编号：ARCH-CHG-0010
- 变更名称：test-evidence 工具 Gate 5 缺陷修复与 TRX adapter
- 变更类型：架构变更（AI 编码工作流 / 测试证据工具链、adapter 注册与契约）
- 当前状态：已完成（2026-12-15 人工批准并实施，工具自测与静态检查通过）
- 创建时间：2026-12-15
- 关联变更：
  - ARCH-CHG-0006：建立 test-evidence 工具链（`manifest.py` / `runner.py` / `reducer.py`、`junit-xml` 与 `exit-code` adapter、运行结果快照、State 受保护证据区与最终校验）。
  - ARCH-CHG-0007：将测试类型收口为 Unit Test、Integration Test、Static Analysis、Build Verification 四类，并同步 manifest schema/lint 与测试代理/Skill。
  - ARCH-CHG-0009：IAM SSO 登录与管理系统；其测试用例阶段（Stage 6）在执行 `manifest.py freeze/lint` 时发现本记录 §2.2 的两处工具缺陷，并在 `.NET` 测试证据接入上需要 `trx` adapter。本变更完成并验证后，ARCH-CHG-0009 回到 Stage 6 修订测试用例与 manifest，重新 freeze/lint/hash 并进入 Gate 5。
- 关联架构决策（ADR）：无。本变更不新增 ADR，不修改既有 ADR。
- 已确认决策：
  1. **新建独立变更修复工具缺陷**：暂停 ARCH-CHG-0009，按变更管理新建本架构变更记录，修复 manifest 指纹覆盖与 reducer 空指纹判定，并补工具自测；验证通过后回到 0009 继续 freeze/lint/hash 与 Gate 5。
  2. **不接受 JUnit 证据夹具**：不在 `Nexus.Iam.Tests` / `Nexus.Iam.IntegrationTests` 中新增 `TestSupport/junit_evidence.py` 之类把 TRX 转成 JUnit 的脚本夹具。
  3. **新增 `trx` adapter**：S-2～S-9 的 `dotnet test` 通过 `--logger "trx;LogFileName=..." --results-directory {{evidence_dir}}` 直接产出 TRX；新增 `trx` adapter（注册 `adapters/registry.json`、解析 `UnitTestResult`、manifest 校验、runner 接线、自测与文档），并入本变更；selector 沿用全局唯一的测试方法名（如 `FailingTest_Returns401`），测试用例文档和 manifest 同步修订。
  4. **TRX 缺失且退出码非零时按失败合成**：`dotnet test` 编译失败不产出 TRX 且退出码非零；trx adapter 在该情形下为该 profile 的 `required_ids` 合成 `failed` 结果（附 `note` 与 `failure_digest`），使 TDD 红测编译失败可判为 `RED_OK`、绿测/终验编译失败判为 `FAIL` 而非 `BLOCKED`；TRX 存在时仍按真实结果严格解析。
- 备注：本记录于 2026-12-15 经人工批准（批准实施 T1–T5，含决策 4 的失败合成语义）；实施结果回填于 §10/§11。

## 2. 变更背景与原因

### 2.1 现状

test-evidence 工具链位于 `.claude/workflow/tools/test-evidence/`，包含：

- `manifest.py`：按 `.claude/workflow/schemas/test-manifest.schema.json` 校验 manifest，提供 `freeze`（写入 `source.test_cases_sha256`）、`lint`、`hash`（规范 `manifest_sha256`）。
- `runner.py`：唯一测试执行入口，按已批准的 profile `argv`/`cwd`/timeout 执行，收集运行前后测试文件指纹、artifact 哈希，经 adapter 解析为结果快照（`.result.json`）。
- `reducer.py`：唯一裁决来源，校验结果快照（required/extra id、expected、adapter 状态、artifact、指纹一致性）并生成 `evidence-summary.json`（`RED_OK` / `GREEN_OK` / `PASS` / `FAIL` / `BLOCKED` / `INCOMPLETE` 与 `FINAL_PASS` 等）。
- `adapters/`：已注册 `junit-xml`（cases）与 `exit-code`（checks）两个 adapter。

ARCH-CHG-0009 在 Stage 6 由 `test-case-design-agent` 产出测试用例文档与 manifest 时，按流程在 Gate 5 前执行 `manifest.py freeze/lint`，暴露出下列工具缺陷与能力缺口；设计代理如实返回 `needs_input` 而未伪造证据。

### 2.2 问题

1. **manifest 指纹覆盖校验依赖磁盘文件存在（阻塞）**：
   - `manifest.py` 的 `_fingerprint_covered` 用 `glob.glob(str(repo_root / pattern), recursive=True)` 遍历磁盘上实际存在的文件，再与 `test_file` 比较。
   - 按工作流约定，测试文件只由 `test-case-impl-agent` 在 Gate 5 批准后编写；Gate 5 前磁盘上不存在任何测试文件。因此只要 manifest 有 cases，`lint` 必然报 `fingerprints.include does not cover test_file ... of case ...`，`freeze/lint/hash` 无法完成，Gate 5 永远无法到达——流程死锁。
   - 指纹覆盖校验的设计意图是对「路径模式是否覆盖测试文件路径」做静态校验；文件是否存在与运行期指纹采集由 runner/reducer 负责。
2. **reducer 空指纹拦截过宽（阻塞）**：
   - `reducer.py` 中 `if not after and manifest.get("cases"): errors.append(_error("blocked", "no test file fingerprints recorded"))` 以「manifest 是否含 cases」为条件，而不是以「当前 profile 的 required 项是否包含带 `test_file` 的 case」为条件。
   - 混合 manifest（同时含 cases 与 checks）中，checks-only profile（如 Plan 步骤 S-1 的静态检查/构建检查，或任何只执行 `exit-code` checks 的 `static_analysis` / `build_verification` / `integration` check profile）没有测试文件，`test_file_hashes_before` / `test_file_hashes` 合法为空对象 `{}`，却会被判为 `BLOCKED`。
   - 期望语义：只有当前 profile 的 required 项引用了带 `test_file` 的 case 时才要求指纹非空且文件齐全；checks-only profile 允许空指纹。
3. **.NET 测试证据无可用 adapter（能力缺口）**：
   - 已注册 adapter 仅 `junit-xml`（cases）与 `exit-code`（checks）。`.NET` 的 `dotnet test` 原生不产出 JUnit XML；引入 JUnit 转换夹具被人工否决（§1 决策 2）。
   - `.NET` 内置 TRX logger（`dotnet test --logger "trx;LogFileName=<name>.trx" --results-directory <dir>`）可零依赖产出 TRX XML（根元素 `TestRun`，命名空间 `http://microsoft.com/schemas/VisualStudio/TeamTest/2010`，`Results/UnitTestResult` 携带 `testName` / `testId` / `outcome` / `duration` / `Output/ErrorInfo`，`TestDefinitions/UnitTest/TestMethod` 提供 `className` / `name`），需要新 adapter 解析并接入 runner/reducer。
4. **编译失败语义未定义（能力缺口）**：
   - TDD 红测阶段，C#/xUnit 测试代码引用尚未实现的产品 API，测试工程通常**编译失败**：`dotnet test` 退出码非零且**不创建** results 目录与 TRX 文件。
   - 若无专门语义，trx adapter 会因 artifact 缺失抛 `AdapterError`，runner 标记 adapter 失败，reducer 判 `BLOCKED` 而不是 `RED_OK`，红测无法推进；同样情形在绿测/终验应判 `FAIL`（测试证明失败）而非 `BLOCKED`，且绝不能被误判为通过。
   - 按已确认决策 4，需要为「TRX 缺失 + 退出码非零」定义确定性的失败合成语义，并保证产物哈希、artifact 校验与 reducer 规则不被绕过。

### 2.3 设计目标

- 解除 Gate 5 前 `freeze/lint/hash` 的死锁：指纹覆盖改为纯路径模式匹配，不依赖测试文件已存在于磁盘，同时保留路径越界防护。
- 让混合 manifest 中 checks-only profile 的空指纹在 red/green/final 均合法；仅对引用带 `test_file` case 的 profile 强制指纹存在且一致。
- 新增可注册、可校验、可测试、有文档的 `trx` adapter：直接消费 `dotnet test` 原生 TRX；按 profile `required_ids` 限定上报范围；保留未知 selector 严格报错；定义 TRX 缺失且退出码非零时的失败合成与占位 artifact 规则。
- 不改变既有门禁、审批、裁决枚举、最终裁决规则、`junit-xml` / `exit-code` 语义与 State 证据格式；工具自测全部通过并新增覆盖。

## 3. 变更内容

### 3.1 `manifest.py`：指纹覆盖按路径模式匹配

- 将 `_fingerprint_covered(repo_root, patterns, test_file)` 从磁盘 `glob` 枚举改为纯路径模式匹配：
  - `test_file` 与每个 `fingerprints.include` 模式先按既有 `_safe_relative` / `_safe_join` 规则规范化并做越界校验（绝对路径、`..` 越界仍拒绝）。
  - 将相对路径按 `/` 分段匹配：段为 `**` 时可匹配零个或多个路径段；其他段以 `fnmatch.fnmatchcase` 逐段匹配（`*`、`?`、`[...]` 不跨 `/`）；大小写敏感；不访问磁盘。
  - 示例：`Nexus.Iam.Tests/**/*.cs` 覆盖 `Nexus.Iam.Tests/Foo.cs`（零层目录）与 `Nexus.Iam.Tests/TestSupport/TrxTestRunner.cs`；`tests/*/*.py` 不覆盖 `tests/a.py`；`other/*.py` 不覆盖 `tests/test_sample.py`。
- `validate_manifest` 中指纹覆盖调用点与报错文案保持不变；`test_file` 是否存在于磁盘不再是 lint 条件（运行期由 runner 采集、reducer 校验指纹）。
- 移除 `manifest.py` 不再使用的 `glob` 导入，新增 `fnmatch` 导入。
- `_validate_profile` 增加 `trx` 的 adapter/类型耦合校验：`trx` profile 的 `required_ids` 只能引用 cases（Unit/Integration），否则报错 `trx profile <id> must require cases only`。

### 3.2 `reducer.py`：checks-only profile 允许空指纹

- 在 profile 结果校验中先计算当前 profile 的 required case 测试文件集合：

  ```python
  required_test_files = {
      item.get("test_file")
      for item in manifest.get("cases", [])
      if item.get("case_id") in profile["required_ids"] and item.get("test_file")
  }
  ```

- 将原「空指纹即 `BLOCKED`」条件由 `manifest.get("cases")` 收窄为 `required_test_files`：
  - `if not after and required_test_files:` → `blocked: no test file fingerprints recorded`。
  - 随后逐项校验 `required_test_files` 中每个文件都在 `after` 中（缺失仍 `blocked: test file fingerprint missing: <file>`）。
- `before != after` 的 `failure` 校验、`latest green/final` 指纹比较与最终裁决逻辑均不变。
- 效果：混合 manifest 中 checks-only profile 的 `test_file_hashes_before` / `test_file_hashes` 为空对象 `{}` 时 red/green/final 正常裁决；引用 case 的 profile 指纹为空仍 `BLOCKED`。

### 3.3 新增 `trx` adapter 与注册

- 新增 `.claude/workflow/tools/test-evidence/adapters/trx.py`，接口形态与 `junit_xml.py` 一致：
  - `parse(artifact_path, cases, required_ids=None, exit_code=None)` 返回 `{"cases": [...], "checks": [], "issues": [...]}`；case 结果项字段 `case_id`、`raw_selector`、`status`、`duration_ms`、`retries`、`failure_digest`，失败合成项额外含 `note`。
  - `AdapterError` 用于 artifact 缺失（非合成条件）、XML 非法、根元素非 `TestRun` 等错误。
- `adapters/registry.json` 注册第三个 adapter：`adapter_id: "trx"`、`adapter_version: "1"`、`input_format: "trx"`、`produces: ["cases"]`、`selector_scheme: "trx"`、描述其输入与用途。
- `.claude/workflow/schemas/test-manifest.schema.json`：仅更新 case `kind` 描述中「executed by junit-xml」等表述以包含 trx（不改变字段、枚举与必填约束）。
- `.claude/workflow/schemas/test-run-result.schema.json`：`caseResult` 增加可选 `note`（string）字段说明（加法，不改变既有字段）。
- 解析与结果语义详见 §6.3；runner 接线详见 §6.3.5。

### 3.4 runner 接线

- `runner.py` 导入 `trx` adapter；`_adapter_result` 对 `adapter_id == "trx"` 调用 `trx_adapter.parse(primary_path, manifest["cases"], required_ids=required_ids, exit_code=exit_code)`；异常捕获列表加入 `trx_adapter.AdapterError`。
- 当 trx adapter 成功返回但主 artifact 文件不存在（仅失败合成路径）时，runner 在主 artifact 路径写入说明性占位文件（含退出码与 stdout/stderr 摘要），使既有 artifact 哈希采集与 reducer 的 artifact 存在性/哈希校验保持一致；不新增特殊分支到 reducer。
- 其他 adapter（`junit-xml`、`exit-code`）的分发、argv 替换、锁、超时、日志与快照写入行为不变。

### 3.5 工具自测

- `tests/test_manifest.py`：新增不存在磁盘文件的 case `test_file` 被模式覆盖即通过 lint 的用例；`**` 零层/多层匹配；跨目录 `*` 不匹配；`trx` profile 仅 cases 约束（引用 check 被拒、引用 case 通过）。
- `tests/test_adapters.py`：新增 `TrxAdapterTests`（通过/失败/未执行/未知 selector、错误信息摘要、duration 解析、参数化结果聚合与 retries、required_ids 限定、TRX 缺失+非零退出合成失败、TRX 缺失+退出码 0 抛错、非法 XML / 非 `TestRun` 根抛错、无定义回退）。
- `tests/test_reducer.py`：新增混合 manifest 中 checks-only profile 空指纹在 red/green/final 均通过并达 `FINAL_PASS` 的用例；新增引用 case 的 profile 空指纹仍 `BLOCKED` 的用例；既有用例保持通过。
- `tests/test_runner.py`：新增 `trx` profile 命令非零退出且未产出 TRX 时 runner 完成、cases 全部 `failed` 含 `note`、占位 artifact 存在并被哈希/列入 artifacts、reducer 判 `RED_OK` 的用例。

### 3.6 文档同步

- `.claude/workflow/tools/test-evidence/README.md`：目录树加入 `trx.py`；adapter 现状表加入 `trx`；manifest 要点与 lint 说明更新（指纹覆盖按路径模式匹配、trx 仅 cases、profile `required_ids` 限定上报、TRX 缺失失败合成语义与占位 artifact）；自测数量更新。
- `docs/development/workflow.md`、`docs/development/plan-contract.md`：adapter 列表/规则处补充 `trx`（cases）与路径模式指纹说明。
- `.claude/agents/test-case-design-agent.md`、`.claude/skills/test-case-design/SKILL.md`、`.claude/skills/coding-workflow-full/SKILL.md`、`.claude/workflow/templates/test-cases.md`：cases adapter 表述由 `junit-xml` 更新为 `junit-xml` / `trx`（`exit-code` 规则不变）；指纹覆盖表述同步为路径模式匹配。
- 不修改 `AGENTS.md` 与历史变更记录/ADR 正文。

## 4. 变更范围

### 4.1 涉及范围

- `.claude/workflow/tools/test-evidence/manifest.py`（指纹匹配、`trx` 校验）
- `.claude/workflow/tools/test-evidence/reducer.py`（空指纹条件收窄）
- `.claude/workflow/tools/test-evidence/runner.py`（`trx` 分发与占位 artifact）
- `.claude/workflow/tools/test-evidence/adapters/trx.py`（新增）
- `.claude/workflow/tools/test-evidence/adapters/registry.json`
- `.claude/workflow/tools/test-evidence/tests/test_manifest.py`、`test_adapters.py`、`test_reducer.py`、`test_runner.py`
- `.claude/workflow/tools/test-evidence/README.md`
- `.claude/workflow/schemas/test-manifest.schema.json`、`.claude/workflow/schemas/test-run-result.schema.json`（描述与可选 `note` 字段）
- 当前有效流程文档与模板中的 adapter/指纹表述：`docs/development/workflow.md`、`docs/development/plan-contract.md`、`.claude/agents/test-case-design-agent.md`、`.claude/skills/test-case-design/SKILL.md`、`.claude/skills/coding-workflow-full/SKILL.md`、`.claude/workflow/templates/test-cases.md`
- 运行 `.claude/workflow/tools/test-evidence/tests/` 自测与静态检查

### 4.2 不涉及范围

- 不修改任何产品代码与产品工程：`aspnet-core/**`、`apps/**`、`fast-api/**`；不新增 .NET/Vue/Python 工程、测试工程、NuGet 包、npm 依赖或测试框架。
- 不在本变更内修订 ARCH-CHG-0009 的测试用例文档、manifest、Plan、设计、变更记录或其 State（0009 回退 Stage 6 由测试用例设计流程修订，使用本变更交付的 `trx` adapter 与修复后的 lint/reducer）。
- 不改变五道人工门禁、State 文件/阶段/审批规则、`state_evidence.py` 与 State `TEST-EVIDENCE` 受保护区块格式。
- 不改变 runner 的执行模型（`shell=False`、argv 精确匹配、锁、超时、前后指纹采集、日志命名）与 reducer 的裁决枚举、最终裁决规则、指纹一致性规则。
- 不改变 `junit-xml` 与 `exit-code` 既有解析语义、`manifest_version` / 结果快照 / summary 的既有字段与哈希算法；不新增 `trx` 之外的 adapter。
- 不解析 TRX 中与测试结果无关的内容（如附件、部署设置、测试列表）；不支持 VSTest console/HTML 等其他输出。
- 不修改历史变更记录（0001～0009）与已批准 ADR；不创建 `.claude/workflow/state/ARCH-CHG-0010/` 或证据目录。
- 不处理 ARCH-CHG-0009 的前端浏览器 UI 验收边界与前端测试框架缺失（已另行接受边界），不修复与上述两项工具缺陷无关的问题。

## 5. 影响分析

- **架构影响**：test-evidence 工具链契约小幅演进——manifest 校验不再要求测试文件预存在磁盘（静态路径模式匹配）；reducer 空指纹守卫按 profile 的 required case 收窄；adapter 集合从 2 个扩展为 3 个（`junit-xml`、`trx`、`exit-code`）。信任边界、审批语义、裁决权威均不变。
- **模块依赖影响**：仅使用 Python 标准库（`fnmatch`、`xml.etree.ElementTree`、`hashlib`）；无新增第三方依赖或跨模块引用；不影响 `aspnet-core`、`apps`、`fast-api`。
- **API 兼容性影响**：`manifest_version: 1`、结果快照与 summary 格式不变；新增 adapter id `trx`；case 结果新增可选字段 `note`（加法）。既有合法 manifest 与结果快照保持有效；原先因测试文件未创建而 lint 失败的 manifest 现在可通过（即修复目标）；`trx` profile 校验新增 cases-only 限制。
- **数据结构及数据迁移影响**：无数据存储变更，无迁移；历史证据目录与结果快照无需改写。
- **现有功能影响**：
  - `junit-xml`、`exit-code` 解析与 runner 既有分支行为不变。
  - reducer 对引用 case 的 profile 仍强制指纹非空且一致（仅对 checks-only profile 放行空指纹）。
  - 最终裁决（`FINAL_PASS` 需各步骤 green、final 晚于最新 green 且指纹可比）不变；混合 manifest 场景修好后可达 `FINAL_PASS`。
- **权限与安全影响**：不改变审批/授权边界；TRX 解析以 ElementTree 读取不可信证据文件文本，不作为指令执行；`argv` 仍 `shell=False`；所有 manifest 路径与 test_file 继续经 `_safe_relative` / `_safe_join` 越界防护（`**` 模式也先规范化）。
- **性能影响**：路径模式匹配为分段递归（路径段数极少），可忽略；TRX 解析为一次 XML 遍历，复杂度与结果数线性；`required_ids` 过滤减少结果项。
- **风险与缓解**：
  1. *失败合成可能掩盖基础设施错误*：仅当 TRX 主 artifact 不存在、退出码非零且 profile 提供 `required_ids` 时触发；每条合成结果带 `note` 与 `failure_digest`，runner 仍保存 stdout/stderr 日志并写占位 artifact；命令不存在等执行前错误不会进入 adapter；绿测/终验中合成结果为 `failed`，不会被判为通过（`PASS` 要求 `pass`）。
  2. *路径模式语义与 shell glob 存在细微差异*（如 `*` 按 `fnmatchcase` 会匹配点文件、大小写敏感）*：在 README 记录语义并通过自测固定；测试文件路径均为常规 `.cs`/`.py`/`.ts` 文件，不涉及点文件。
  3. *required_ids 过滤未覆盖的 TRX 结果*：匹配到 manifest cases 但不在 `required_ids` 内的结果被静默忽略（同一测试工程跨步骤多次全量运行时必需）；匹配不到任何 manifest case selector 的 TRX 结果仍记为 `unknown_selector` issue，保持与 junit adapter 一致的严格性。
  4. *TRX 结构版本差异*：解析按本地名去命名空间，兼容 `TeamTest/2010` 默认命名空间；对 outcome 枚举之外的取值一律按 `failed` 保守处理。

## 6. 设计方案

### 6.1 manifest 指纹模式匹配（`manifest.py`）

```python
def _glob_match(relative: str, pattern: str) -> bool:
    path_parts = [part for part in relative.split("/") if part]
    pattern_parts = [part for part in pattern.split("/") if part]

    def match(pattern_index: int, path_index: int) -> bool:
        if pattern_index == len(pattern_parts):
            return path_index == len(path_parts)
        part = pattern_parts[pattern_index]
        if part == "**":
            if match(pattern_index + 1, path_index):
                return True
            return path_index < len(path_parts) and match(pattern_index, path_index + 1)
        if path_index == len(path_parts):
            return False
        return fnmatch.fnmatchcase(path_parts[path_index], part) and match(
            pattern_index + 1, path_index + 1
        )

    return match(0, 0)


def _fingerprint_covered(repo_root: Path, patterns: Sequence[str], test_file: str) -> bool:
    _safe_join(repo_root, test_file)
    relative = _safe_relative(test_file)
    for pattern in patterns:
        if _glob_match(relative, _safe_relative(pattern)):
            return True
    return False
```

语义：

- `test_file` 必须通过 `_safe_join` 路径安全检查；模式与路径均规范化为 `/` 分隔的相对路径。
- `**` 单独成段时匹配零个或多个路径段；`**` 与其他字符混在同一段时按普通 `fnmatchcase` 处理（不做跨段通配）。
- 其他段用 `fnmatchcase` 单段匹配，`*`、`?`、`[...]` 不跨越 `/`。
- 大小写敏感，不访问文件系统。

### 6.2 reducer 空指纹判定（`reducer.py`）

在 profile 结果校验中，先计算 `required_test_files`（`manifest["cases"]` 中 `case_id ∈ profile["required_ids"]` 且声明了 `test_file` 的项），再执行：

```python
if not after and required_test_files:
    errors.append(_error("blocked", "no test file fingerprints recorded"))
for test_file in sorted(required_test_files):
    if test_file not in after:
        errors.append(_error("blocked", "test file fingerprint missing: %s" % test_file))
```

其余不变：`before`/`after` 缺失或非 dict 仍 `blocked`；`before != after` 仍 `failure`；checks-only profile 的空指纹不触发 `blocked`。

### 6.3 `trx` adapter

#### 6.3.1 注册与 manifest 耦合

- `adapters/registry.json` 新增：

  ```json
  "trx": {
    "adapter_version": "1",
    "input_format": "trx",
    "produces": ["cases"],
    "selector_scheme": "trx",
    "description": "Visual Studio TRX (dotnet test --logger trx): UnitTestResult -> cases; profile required_ids 限定上报；TRX 缺失且非零退出时合成 required cases 失败。"
  }
  ```

- `manifest.py` `_validate_profile`：`adapter_id == "trx"` 时要求 `required_ids` 全部属于 `cases`，否则报错 `trx profile %s must require cases only`。

#### 6.3.2 输入约定（消费方参考）

- 测试用例/Plan 约定命令形式：`dotnet test <test.csproj> --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}`，`cwd`、`artifact`、`timeout_seconds` 由 manifest profile 声明，主 artifact 位于 `{{evidence_dir}}/<artifact>.trx`。
- selector 为全局唯一的方法名（如 `FailingTest`）或 `ClassName::MethodName`，与 manifest case 的 `selectors` 对齐。

#### 6.3.3 解析规则（TRX 存在时）

- 根元素本地名必须为 `TestRun`，否则 `AdapterError("invalid TRX XML: root element is not TestRun")`；XML 解析失败抛 `AdapterError("invalid TRX XML: ...")`。
- 定义表：遍历 `TestDefinitions/UnitTest`，以 `@id` 为键记录 `TestMethod/@className` 与 `TestMethod/@name`。
- 结果遍历 `Results/UnitTestResult`（按本地名遍历，忽略 XML 命名空间前缀）：
  - `testName` 原文；通过 `testId` 查定义表获得 `className`/`methodName`；无定义时回退为 `testName` 去掉参数括号后取最后一段作为 `methodName`。
  - selector 候选顺序：`testName`、`className::methodName`、`className.methodName`、`className#methodName`、`methodName`（去重）。首个命中 manifest case `selectors` 映射的候选生效，写入 `raw_selector`。
  - 匹配不到任何 case 的结果记 `{"kind": "unknown_selector", "raw_selector": <首个候选>, "test_name": <testName>}` issue，继续解析其余结果。
  - 提供 `required_ids`（runner 总是提供）时：匹配到 case 但其 `case_id` 不在 `required_ids` 中的结果直接忽略（不计结果、不计 issue）；`required_ids=None` 时上报全部匹配 case。
  - 状态映射：`outcome` 去空白转小写后，`passed` → `passed`；`notexecuted`、`inconclusive`、`pending` → `skipped`；其余（`failed`、`error`、`timeout`、`aborted`、`disconnected`、`notrunnable`、`warning`、`passedbutrunaborted` 等）→ `failed`。
  - `duration` 形如 `hh:mm:ss[.fffffff]` 解析为毫秒（四舍五入）；缺省或非法记 0。
  - 失败文本：取 `UnitTestResult` 下 `ErrorInfo/Message` 与 `ErrorInfo/StackTrace` 文本拼接，`failure_digest = sha256(失败文本)`；无失败文本时为 `None`。
- 同一 `case_id` 多条结果（如 `[Theory]` 多行）聚合规则与 `junit_xml.py` 一致：状态优先级 `failed > skipped > passed`，`retries = 结果条数 - 1`，`duration_ms` 求和，`failure_digest` 取失败结果的摘要。
- 输出：`{"cases": [...], "checks": [], "issues": [...]}`；每个 case 项含 `case_id`、`raw_selector`、`status`、`duration_ms`、`retries`、`failure_digest`。

#### 6.3.4 TRX 缺失语义（编译/执行失败合成）

- `parse` 首先检查主 artifact 文件是否存在：
  - **不存在且** `required_ids` 非空且 `exit_code is not None` 且 `exit_code != 0`：判定为构建或测试宿主失败，为 profile 的每个 `required_ids` 合成失败结果：
    - `status: "failed"`、`duration_ms: 0`、`retries: 0`、`raw_selector` 取该 case 的首个 selector（缺省用 `case_id`）、`failure_digest = sha256("TRX artifact was not produced; dotnet test exited with code <exit_code>")`（按 case 维度生成）、`note: "TRX artifact was not produced; command exited with code <exit_code>; failures synthesized for required cases"`。
    - 顺序按 manifest `cases` 声明顺序（若 `required_ids` 含 manifest 中不存在的 id，也为其合成结果，保证结果 id 集合与 `required_ids` 完全一致，避免 reducer 报缺失）。
    - 返回 `issues: []`、`checks: []`。
  - **不存在且不满足上述条件**（无 `required_ids`，或 `exit_code` 为 `None`/`0`）：抛 `AdapterError("TRX artifact does not exist: <path>")`，由 runner 标记 adapter 失败、reducer 判 `BLOCKED`。
- 该语义使：红测阶段测试工程编译失败 → 所有 required case `failed` → 期望 `fail` 时 `RED_OK`；绿测/终验同样情形 → `failed` 与期望 `pass` 不符 → `FAIL`（绝不为 `pass`）。命令本身无法启动（如 `dotnet` 不存在）由 runner 在调用 adapter 之前按执行错误处理，不进入本分支。
- 失败合成结果附带 `note` 字段（schema 可选字段），reducer 已有字段校验不受影响；runner 随后写入占位 artifact（§6.3.5），artifact 哈希与存在性校验保持有效。

#### 6.3.5 runner 接线（`runner.py`）

- `_adapter_result` 增加 `trx` 分支，传入 `manifest["cases"]`、`required_ids=required_ids`、`exit_code=exit_code`。
- adapter 异常捕获加入 `trx_adapter.AdapterError`。
- 成功构建 case/check 结果列表后、标记 `adapter_status = "complete"` 前：若 `profile["adapter"] == "trx"` 且主 artifact 路径不存在，写入占位文件，内容包含退出码与 stdout/stderr 摘要（"TRX artifact was not produced ..."）。既有 `artifact_paths` / `_artifact_hashes` 逻辑自然将其纳入 artifacts 与哈希。
- 其余流程（argv 模板替换、`{{evidence_dir}}`、stdout/stderr 日志 `<artifact>.stdout.log`/`.stderr.log`、前后指纹、`test_files_changed`、锁、超时）不变。

#### 6.3.6 schema 与结果模型

- `test-manifest.schema.json`：case `kind` 描述改为「executed by junit-xml or trx」（或等价表述）；不改变校验约束。
- `test-run-result.schema.json`：`caseResult.properties` 增加 `"note": {"type": "string", "description": "Optional adapter note, e.g. synthesized failure when TRX artifact was not produced."}`；不新增 required。

### 6.4 自测设计

- manifest：不存在磁盘文件的 `test_file` 被 `tests/**/*.py` 覆盖通过 lint；`**` 匹配零层与多层；`tests/*/*.py` 拒绝 `tests/a.py`；`trx` profile 引用 check 被拒、引用 case 通过。
- adapters（`TrxAdapterTests`）：XML 命名空间无关解析；`Passed`/`Failed`/`NotExecuted` 映射与 `unknown_selector`；`ErrorInfo` 摘要；duration 毫秒；`[Theory]` 多结果聚合、`retries`、状态优先级；`required_ids` 过滤其他 case 且不产生 issue；`required_ids` 下未知 selector 仍 issue；缺失 artifact + 非零退出合成 required cases（含限定数量与非 manifest id 情形）；缺失 artifact + 退出码 0 / 无 exit_code 抛 `AdapterError`；非法 XML 与非 `TestRun` 根抛 `AdapterError`；无 `TestDefinitions` 时回退方法名匹配。
- reducer：混合 manifest 追加 checks-only profile（`exit-code`，空 before/after 指纹），按时间顺序构造 case red/green/final 与 check red/green/final 快照，断言 checks-only profile 为 `RED_OK`/`GREEN_OK`/`PASS`、步骤 `GREEN_OK`、`final_verdict == FINAL_PASS`；默认 manifest 的 case profile 空指纹仍 `BLOCKED`。
- runner：manifest 改为 `trx` 后，red profile 命令为立即 `exit 1` 的 `python3 -c`，断言运行 `status == complete`、`adapter_status == complete`、结果 `[("TC-001", "failed")]`、含 `note`、占位 `red.trx` 存在且在 artifacts、reducer 判 `RED_OK`。

### 6.5 文档同步清单

| 文件 | 更新点 |
| --- | --- |
| `.claude/workflow/tools/test-evidence/README.md` | 目录树、运行机制、manifest 要点、adapter 现状表、TRX 语义、自测数量 |
| `docs/development/workflow.md` | 四类测试/anchor 规则、manifest 规则（170～200 行附近）与 evidence 说明（450～545 行附近）中的 adapter 列表与指纹覆盖表述 |
| `docs/development/plan-contract.md` | 第 87 行附近 manifest 审批约束中的 adapter 与指纹表述 |
| `.claude/agents/test-case-design-agent.md` | 类型表、profile 规则、已注册 adapter 列表 |
| `.claude/skills/test-case-design/SKILL.md` | 类型表、adapter 规则 |
| `.claude/skills/coding-workflow-full/SKILL.md` | manifest 校验要点与 Gate 5 说明中的 adapter 列表 |
| `.claude/workflow/templates/test-cases.md` | 示例表、manifest 规则、执行载体与 adapter 填写示例 |
| `.claude/workflow/schemas/test-manifest.schema.json` | case kind 描述 |
| `.claude/workflow/schemas/test-run-result.schema.json` | `caseResult.note` 可选字段 |

## 7. 约束与兼容性要求

- 只能修改 §4.1 列出的文件；不得触碰产品代码、ARCH-CHG-0009 文档/State/证据与历史记录/ADR。
- Python 仅用标准库；保持 `manifest.py` / `runner.py` / `reducer.py` 既有 CLI 参数、退出码与输出格式兼容。
- 既有 69 个工具自测必须全部保持通过；新增测试覆盖 §6.4 各场景；测试只能通过 `python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` 运行。
- `manifest_version: 1`、`registry_version: 1` 不变；新增 adapter 后必须通过 registry 校验；manifest 校验错误文案保持可诊断。
- 失败合成仅在 §6.3.4 严格条件下生效，结果必须显式带 `note`，不得将缺失 TRX 解释为通过。
- 同步更新 §6.5 所列当前有效文档，不改写历史记录；文档链接格式与目录结构符合 `AGENTS.md` 第 6 节。

## 8. 实施任务

| 任务 | 内容 | 产出 | 验收 |
| --- | --- | --- | --- |
| T1 | 修复 `manifest.py` 指纹匹配（路径模式、`**` 语义、保留路径安全），新增 `trx` profile cases-only 校验；更新/新增 `tests/test_manifest.py` | `manifest.py`、`test_manifest.py` | 新老 manifest 测试通过；不存在测试文件的 case 通过 lint；越界与错误模式仍拒绝 |
| T2 | 修复 `reducer.py` 空指纹条件（按 `required_test_files`）；新增混合 manifest 与 case 空指纹测试 | `reducer.py`、`test_reducer.py` | 混合 manifest 达 `FINAL_PASS`；case 空指纹仍 `BLOCKED`；既有 reducer 测试通过 |
| T3 | 新增 `adapters/trx.py`、注册 `registry.json`、`runner.py` 接线（传参、异常、占位 artifact）、结果 schema 可选 `note`；新增 adapter/runner 测试 | `adapters/trx.py`、`registry.json`、`runner.py`、schema、`test_adapters.py`、`test_runner.py` | §6.4 全部 TRX 场景通过；既有 adapter/runner 测试通过 |
| T4 | 同步 §6.5 所列 README、流程文档、代理、Skill、模板与 schema 描述 | 文档与 schema | 全仓 grep 无过时的「仅 junit-xml / exit-code」表述；文档自洽 |
| T5 | 运行完整工具自测与静态检查（JSON/schema 可解析、`py_compile`、`git diff` 范围核对） | 验证记录 | 自测全部通过、改动文件均在 §4.1；回填 §10/§11 |

## 9. 验证方案

1. **工具自测（Unit Test）**：在仓库根执行
   `python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v`
   —— 基线 69 个测试加本变更新增测试全部通过；记录实际测试数与结果到 §10。
2. **静态检查（Static Analysis）**：
   - `registry.json`、`test-manifest.schema.json`、`test-run-result.schema.json` 可被 JSON 解析，registry 含 `trx` 且 `produces == ["cases"]`；
   - 对修改的 Python 文件执行 `python3 -m py_compile`；
   - grep 校验流程文档/代理/Skill/模板中 adapter 与指纹表述已同步（`junit-xml`、`trx`、`exit-code`）；
   - 核对 `git status`/`git diff --stat` 仅涉及 §4.1 文件，无产品代码、无 0009 文档、无历史记录变更。
3. **行为核对**：
   - `manifest.py lint`（经 Python API 或测试夹具）对含不存在测试文件但被 `**` 模式覆盖的 manifest 通过；未被覆盖或越界路径拒绝；
   - 混合 manifest 在模拟结果快照下经 `reducer.py` 输出 `FINAL_PASS`；
   - `trx` adapter 以真实 `dotnet test` 输出结构（探针样本：`Passed`/`Failed`/`NotExecuted`、`[Theory]` 多行、无 TRX 编译失败）为夹具的测试通过。
4. **不适用项**：本变更不涉及产品代码，不需要 `.NET`/Vue/Python 产品构建或产品测试；产品工程验证属于 ARCH-CHG-0009 编码阶段。
5. 未通过项不得标记完成；如测试或范围检查失败，修复后重跑并如实记录。

## 10. 最终实施结果

2026-12-15 按 §8 T1–T5 完成实施并通过 §9 验证。

### 10.1 实施完成情况

| 任务 | 状态 | 实际改动 |
| --- | --- | --- |
| T1 | 已完成 | `manifest.py`：`glob` 导入改为 `fnmatch`；新增分段 `_glob_match`（`**` 匹配零或多层，其余段 `fnmatchcase` 且不跨 `/`）；`_fingerprint_covered` 改为纯路径模式匹配并保留 `_safe_join`/`_safe_relative` 越界校验，不再访问磁盘；`_validate_profile` 新增 `trx` 仅 cases 校验（`trx profile %s must require cases only`）。`tests/test_manifest.py` 新增 `test_trx_adapter_accepts_cases`、`test_fingerprint_patterns_cover_nonexistent_test_files`、`test_fingerprint_single_star_does_not_cross_directories`，并在 `test_adapter_and_item_kind_are_coupled` 增加 `trx` 引用 check 被拒断言。 |
| T2 | 已完成 | `reducer.py`：先计算 `required_test_files`（`case_id ∈ profile.required_ids` 且声明 `test_file`），空指纹 `blocked` 条件由 `manifest.get("cases")` 收窄为 `required_test_files`，逐文件缺失校验不变。`tests/test_reducer.py` 新增 `test_case_profile_with_empty_fingerprints_is_blocked`、`test_checks_only_profile_with_empty_fingerprints_in_mixed_manifest`（混合 manifest red/green/final 达 `FINAL_PASS`）。 |
| T3 | 已完成 | 新增 `adapters/trx.py`（本地名去命名空间解析、`UnitTestResult` 映射、`TestDefinitions` 定义表、selector 候选匹配、`required_ids` 限定、`[Theory]` 聚合、失败合成、`AdapterError`）；`adapters/registry.json` 注册 `trx`（`produces: ["cases"]`）；`runner.py` 导入并分发 `trx`、捕获 `trx_adapter.AdapterError`、缺失 TRX 成功后写入含退出码与 stdout/stderr 的占位 artifact；`test-manifest.schema.json` case kind 描述包含 `trx`；`test-run-result.schema.json` `caseResult` 增加可选 `note`。`tests/test_adapters.py` 新增 `TrxAdapterTests` 10 个用例；`tests/test_runner.py` 新增 `test_trx_missing_artifact_with_nonzero_exit_records_failed_cases_and_red_ok`。 |
| T4 | 已完成 | 同步 README、`docs/development/workflow.md`、`docs/development/plan-contract.md`、`.claude/agents/test-case-design-agent.md`、`.claude/skills/test-case-design/SKILL.md`、`.claude/skills/coding-workflow-full/SKILL.md`、`.claude/workflow/templates/test-cases.md` 的 adapter 列表与指纹覆盖表述（见 §11）。 |
| T5 | 已完成 | 运行工具自测、`py_compile`、JSON 解析与 grep/scope 核对，结果见 §10.2。 |

### 10.2 验证结果

1. **工具自测（Unit Test）**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` → `Ran 85 tests in 2.120s`，`OK`（基线 69 + 本变更新增 16：`test_manifest.py` 3、`test_adapters.py` 10、`test_reducer.py` 2、`test_runner.py` 1）。
2. **静态检查（Static Analysis）**：
   - `python3 -m py_compile` 对 `manifest.py`、`reducer.py`、`runner.py`、`adapters/trx.py`、`tests/test_{manifest,adapters,reducer,runner}.py` 通过（`PY_COMPILE_OK`）。
   - JSON 解析通过：`adapters/registry.json`、`test-manifest.schema.json`、`test-run-result.schema.json`；registry adapter 顺序 `['junit-xml', 'trx', 'exit-code']`，`trx` 的 `produces == ['cases']`。
   - grep 核对 `.claude/agents`、`.claude/skills`、`.claude/workflow/templates`、`docs/development` 中已无「仅 `junit-xml` 与 `exit-code`」等过时表述；仅剩示例行与历史语义说明保持 `junit-xml` 写法（模板示例行、README 示例片段与「与 `junit-xml` 一致」聚合规则描述）。
   - `git diff --stat`：17 个跟踪文件修改（+434 / −38），均属 §4.1 范围；新增未跟踪文件 `.claude/workflow/tools/test-evidence/adapters/trx.py` 与本记录。未修改任何 `aspnet-core/**`、`apps/**`、`fast-api/**`、0009 文档/manifest/Plan 或历史变更记录/ADR（工作区中 0009 文档与 `.claude/workflow/state/` 等未跟踪文件为前序阶段产物，本变更未触碰）。
3. **行为核对**：由 §10.2.1 新增自测覆盖——不存在磁盘测试文件的 `test_file` 被 `tests/**/*.py`、`.../Nexus.Iam.Tests/**/*.cs` 覆盖并通过 lint；`tests/*.py` 不跨目录；混合 manifest checks-only profile 空指纹经 reducer 达 `FINAL_PASS`；`trx` adapter 以探针所得 TRX 结构为夹具验证通过/失败/未执行/`[Theory]`/无定义回退/缺失 TRX 合成/非法 XML 等场景；runner 以 `trx` red profile 缺失 TRX + 退出码 1 验证 `RED_OK` 与占位 artifact。

### 10.3 与原计划差异

- `adapters/registry.json` 实际按现有 registry 的 list 结构追加 `{"adapter_id": "trx", ...}` 对象（§6.3.1 示意为 map 片段），字段与语义与设计一致，未新增 registry 字段。
- `runner.py` 占位 artifact 说明内容为退出码 + stdout/stderr 摘要，与 §6.3.5 一致；无其他偏离。
- 其余实现与 §6/§8 一致。

### 10.4 遗留问题

- 无本变更范围内遗留项。ARCH-CHG-0009 按决策 ① 回到 Stage 6 修订测试用例与 manifest（改用 `trx` adapter、移除 JUnit 夹具与相关指纹），重新 `freeze/lint/hash` 并进入 Gate 5。
- 前端浏览器 UI 验收边界（0009 已接受）不在本变更范围。

## 11. 文档更新记录

| 文件 | 更新内容 |
| --- | --- |
| `.claude/workflow/tools/test-evidence/README.md` | 简介与目录树加入 `trx.py`；manifest/lint 说明改为路径模式指纹与 `trx` cases-only；reducer 说明 checks-only 空指纹；adapter 表新增 `trx`；新增「trx adapter 语义」小节；自测数量更新为 85。 |
| `docs/development/workflow.md` | §3.6 测试类型/载体、adapter 列表、manifest 规则与限制说明补充 `trx`（cases）与路径模式指纹覆盖；混合 manifest checks-only 空指纹允许。 |
| `docs/development/plan-contract.md` | §7 测试实施契约约束：`junit-xml` / `trx` 仅 cases、`fingerprints.include` 按路径模式覆盖、checks-only 允许空指纹。 |
| `.claude/agents/test-case-design-agent.md` | 类型表 adapter 列、profile/adapter 规则、指纹规则与已注册 adapter 列表更新（含 `.NET` 使用 `trx` 与 selector 约定）。 |
| `.claude/skills/test-case-design/SKILL.md` | 类型表 adapter 列、adapter 约束与指纹覆盖规则同步。 |
| `.claude/skills/coding-workflow-full/SKILL.md` | 阶段 6 manifest 校验要点同步 `trx` 与路径模式指纹。 |
| `.claude/workflow/templates/test-cases.md` | 映射规则、manifest 约束、执行载体与 adapter 填写示例同步 `trx` 与路径模式指纹。 |
| `.claude/workflow/schemas/test-manifest.schema.json` | case `kind` 描述包含 `trx`。 |
| `.claude/workflow/schemas/test-run-result.schema.json` | `caseResult` 新增可选 `note` 字段。 |

## 12. 关联信息

- 变更记录：本文件 `docs/architecture/changes/0010-test-evidence-gate5-fixes-and-trx-adapter.md`
- 关联变更记录：
  - `docs/architecture/changes/0006-test-evidence-run-results.md`
  - `docs/architecture/changes/0007-test-workflow-four-test-types.md`
  - `docs/architecture/changes/0009-iam-sso-login-and-management.md`（及同目录 `.test-cases.md`、`.test-manifest.json`；本变更完成后回到其 Stage 6 修订并重新 freeze/lint/hash + Gate 5）
- 工具与规范：
  - `.claude/workflow/tools/test-evidence/README.md`
  - `.claude/workflow/schemas/test-manifest.schema.json`
  - `.claude/workflow/schemas/test-run-result.schema.json`
  - `.claude/workflow/evidence-summary.schema.json`（不修改）
- 工作流说明：本变更为工具链缺陷修复与 adapter 扩展，按 ARCH-CHG-0006/0007/0008 同类方式以架构变更记录评审与实施，不创建 `.claude/workflow/state/ARCH-CHG-0010/`，不进入 Full/Lite 状态机。
