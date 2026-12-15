# test-evidence 测试指纹采集忽略构建产物目录

> 变更编号：ARCH-CHG-0011
> 状态：已完成（2026-12-15 人工批准并实施，工具自测与静态检查通过）
> 设计范围：修复 test-evidence 工具链的测试文件指纹采集缺陷——runner 运行前后调用 `common.collect_file_hashes` 按 manifest `fingerprints.include` 收集指纹时未忽略构建产物目录，`dotnet build`/`dotnet test` 在测试工程 `obj/` 下生成的 `.cs` 被计入指纹，导致 ARCH-CHG-0009 步骤 S-1 的绿测被 reducer 判 `FAIL`（`red/green test file fingerprints differ`），并会系统性影响后续 .NET 测试步骤。
> 前提约束：保留 ARCH-CHG-0006/0007/0010 建立的 manifest schema 与规范哈希、路径模式指纹覆盖、runner 唯一执行、reducer 裁决枚举与最终裁决规则、四类测试封闭集合、Full 五道门禁 / Lite 唯一 HITL、State 证据区格式与受保护区块；不修改 ARCH-CHG-0009 的测试用例文档、test-manifest、Plan、已批准哈希与证据；不新增任何 NuGet 包、测试框架或仓库顶层目录。

## 1. 基本信息

- 变更编号：ARCH-CHG-0011
- 变更名称：test-evidence 测试指纹采集忽略构建产物目录
- 变更类型：架构变更（AI 编码工作流 / 测试证据工具链指纹采集语义）
- 当前状态：已完成（2026-12-15 人工批准并实施，工具自测与静态检查通过）
- 创建时间：2026-12-15
- 关联变更：
  - ARCH-CHG-0006：建立 test-evidence 工具链（manifest/runner/reducer、adapter、运行结果快照、State 受保护证据区）。
  - ARCH-CHG-0007：测试类型收口为 Unit Test、Integration Test、Static Analysis、Build Verification 四类。
  - ARCH-CHG-0010：manifest 指纹覆盖改为路径模式匹配、reducer 允许混合 manifest 中 checks-only profile 空指纹、新增 `trx` adapter；本变更为同类工具缺陷修复。
  - ARCH-CHG-0009：IAM SSO 登录与管理系统；其步骤 S-1 绿测执行暴露本缺陷，当前暂停在 S-1（red checkpoint 已记录，green 待修复后重跑）。
- 关联架构决策（ADR）：无。本变更不新增 ADR，不修改既有 ADR。
- 已确认决策（2026-12-15 人工确认）：
  1. **S-1 绿测失败按工具缺陷处理**：manifest 指纹范围 `**/*.cs` 与已批准测试用例契约不变，不修订 manifest、不重走 Gate 5；新建本独立架构变更（ARCH-CHG-0011）修复工具链指纹采集，使测试指纹只覆盖测试源文件、忽略构建产物目录。
  2. **保持已批准哈希与既有证据有效**：ARCH-CHG-0009 的 Gate 5 批准规范 `manifest_sha256=ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726` 与冻结测试用例文档 SHA-256=`6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac` 不变；已记录的 S-1 red 结果（指纹为空 `{}`）在新规则下仍然成立，修复后仅需重跑 S-1 green 三个 profile。

## 2. 变更背景与原因

### 2.1 现状

`runner.py` 在每次 profile 执行前后调用 `common.collect_file_hashes(repo_root, manifest["fingerprints"]["include"])` 收集测试文件指纹并写入结果快照（`test_file_hashes_before` / `test_file_hashes`）；`reducer.py` 校验运行前后指纹一致、red/green 指纹一致、final 与 green 指纹一致。

`collect_file_hashes` 对每个 `fingerprints.include` 模式使用 `glob.glob(str(root / pattern), recursive=True)` 枚举磁盘文件并对全部命中文件计算 SHA-256，**不忽略构建产物目录**。

ARCH-CHG-0009 的 manifest 指纹范围为：

- `aspnet-core/modules/iam/test/Nexus.Iam.Tests/**/*.cs`
- `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/**/*.cs`

该范围按路径模式覆盖测试根下全部测试源文件（含 `Support/*.cs` 等辅助类），已随 Gate 5 批准（§6.1 的 `manifest.py` 路径模式校验正常通过）。

### 2.2 问题

1. **构建产物进入测试指纹，S-1 绿测被误判 FAIL（阻塞）**：
   - `dotnet build aspnet-core/Nexus.Iam.sln`（`green:S-1:bv`）与 `dotnet test`（S-2～S-9 的 27 个 .NET case profile）在测试工程内生成 `obj/Debug/net8.0/*.cs`（`*.GlobalUsings.g.cs`、`*AssemblyInfo.cs`、`.NETCoreApp,Version=v8.0.AssemblyAttributes.cs`），这些文件被 `**/*.cs` 命中并计入指纹。
   - S-1 red 基线（2026-12-15）执行时测试根下无任何 `.cs`，red 结果指纹为 `{}`；产品实现后 `dotnet build` 生成上述 4 个 obj 文件，green 结果指纹包含它们 → reducer 步骤级比较 `red/green test file fingerprints differ`，S-1 被判 `FAIL`（三个 green profile 自身均为 `GREEN_OK`）。
   - 产品实现时 `dotnet build` 也可能在 `green:S-1:bv` 运行之前或期间生成 obj 文件：若运行前不存在，则 `before` 为空、`after` 含 obj 文件，触发 `test file hashes differ before/after the run` / `test_files_changed`，无论静态快照如何都必然失败。
2. **系统性影响后续 .NET 步骤**：S-2～S-9 的 `dotnet test` 同样在测试工程 `obj/` 下生成 `.cs`；即使清理构建产物，`dotnet test` 运行中仍会重新生成，同样触发 before/after 与 red/green 指纹不一致。S-10～S-14 为前端/文档步骤，其 manifest 指纹为空，不受影响。
3. **语义偏差**：`fingerprints` 的契约意图是「测试文件（测试源码/夹具）指纹」，用于发现测试源码在运行中被篡改；构建产物（编译生成物）不属于测试源文件，不应纳入指纹。

### 2.3 设计目标

- `collect_file_hashes` 只对测试源文件计算指纹：匹配到位于构建产物/依赖/隐藏目录下的文件一律跳过。
- 不修改 manifest schema、manifest 规范哈希与 `manifest.py` 路径模式覆盖规则；不修改 runner 主流程、adapter、reducer 裁决规则、结果/摘要 schema 与 State 证据区。
- 补充工具自测覆盖「测试根下存在 obj/bin 等构建产物目录」场景（collect 函数级 + runner 级 before/after 与 red/green/final 流程）。
- 同步工具 README 与流程文档中指纹采集语义说明；实施后不改变 ARCH-CHG-0009 的已批准契约与哈希。

## 3. 变更内容

- **`common.py`**：新增忽略目录判定并在 `collect_file_hashes` 中使用：
  - 目录段集合常量 `IGNORED_HASH_DIR_NAMES = frozenset({"bin", "obj", "node_modules", "dist", "__pycache__"})`。
  - 对 `glob` 命中的文件，其仓库相对路径（posix 形式）按 `/` 分段，**仅检查目录段**（`parts[:-1]`）：任一段以 `.` 开头（隐藏目录，如 `.git`、`.venv`、`.pytest_cache`）或属于 `IGNORED_HASH_DIR_NAMES` 时跳过该文件；否则照旧计算 SHA-256。
  - 文件自身的文件名不参与该判定（如 `foo.cs` 位于 `obj/Debug/net8.0/` 由 `obj` 目录段排除）。
- **`manifest.py`**：不修改。`_fingerprint_covered` 的路径模式覆盖校验仍仅针对 `cases[].test_file` 来源路径，保持纯模式匹配。
- **`runner.py` / `reducer.py` / `adapters/` / `state_evidence.py`**：不修改（runner 继续调用 `collect_file_hashes` 获得过滤后的指纹）。
- **工具自测**：新增 `tests/test_common.py`（`collect_file_hashes` 对 `obj`、`bin`、`node_modules`、隐藏目录、正常测试源与嵌套路径的过滤断言）；在 `tests/test_runner.py` 增加一个 runner 级测试：profile 命令在运行中生成测试根下 `obj/**/*.cs` 时不触发 `test_files_changed`、`before == after`，且 red/green/final 流程在 reducer 下仍得 `FINAL_PASS`；现有 85 个自测全部保持通过。
- **文档同步**：`.claude/workflow/tools/test-evidence/README.md`（简介加入 ARCH-CHG-0011；指纹/runner/reducer 语义补充忽略构建产物目录；自测数量）与 `docs/development/workflow.md`（测试指纹语义补充忽略构建产物目录）按需同步；不修改测试用例文档、manifest、Plan 与历史变更记录。

## 4. 变更范围

### 4.1 涉及范围

- 涉及模块：AI 编码工作流 / 测试证据工具链（`.claude/workflow/tools/test-evidence/`）。
- 涉及文件（预计）：
  - `.claude/workflow/tools/test-evidence/common.py`
  - `.claude/workflow/tools/test-evidence/tests/test_common.py`（新增）
  - `.claude/workflow/tools/test-evidence/tests/test_runner.py`
  - `.claude/workflow/tools/test-evidence/README.md`
  - `docs/development/workflow.md`
  - `docs/architecture/changes/0011-test-evidence-fingerprint-ignore-build-output.md`（本记录）
- 涉及组件：`collect_file_hashes` 指纹采集。
- 涉及 API：无外部 API；Python 工具函数签名不变（`collect_file_hashes(root, patterns)`）。
- 涉及数据库：无。
- 涉及基础设施：无（不新增依赖、不新增顶层目录）。

### 4.2 不涉及范围

- 不修改 `manifest.py`、`reducer.py`、`runner.py`、`state_evidence.py`、`adapters/**`、`adapters/registry.json`、`.claude/workflow/schemas/**`、`.claude/workflow/templates/**`。
- 不修改 ARCH-CHG-0009 的测试用例文档、test-manifest、Plan、features/spec/api-contract/test-plan、变更记录正文、证据目录（`evidence/` 既有 result/summary 不改动、不删除）与 State（不创建 `ARCH-CHG-0011` 的 State，也不修改 0009 的 State）。
- 不修改任何产品代码（`aspnet-core/**`、`apps/**`、`fast-api/**`）与历史变更记录/ADR。
- 不调整 manifest 指纹范围、不重走 Gate 5、不修改已批准的 `manifest_sha256` 与测试用例文档 SHA-256。
- 不引入新的忽略规则配置入口（如 manifest 中的 exclude 字段），不新增测试框架/依赖/仓库顶层目录。

## 5. 影响分析

- **架构影响**：test-evidence 工具链指纹采集语义局部收紧（排除构建产物/依赖/隐藏目录），不改变 manifest schema、规范哈希算法、结果/摘要 schema、裁决枚举（`RED_OK`/`GREEN_OK`/`PASS`/`FAIL`/`RED_INVALID`/`BLOCKED`/`INCOMPLETE`/`FINAL_PASS`）与门禁/审批流程；不修改受保护 `TEST-EVIDENCE` 区块格式。
- **模块依赖影响**：无产品模块依赖；仅工具链内部 `runner -> common.collect_file_hashes`，签名不变。
- **API 兼容性影响**：命令行接口、JSON schema 与 State 证据区格式均不变；既有证据（result/summary）字段与哈希校验逻辑不变。
- **数据结构及数据迁移影响**：无数据迁移。
- **现有功能影响**：
  - 有 cases 的 profile 指纹仍覆盖测试根下全部测试源文件（含 `Support/*.cs` 辅助类），仅不再计入 `bin`/`obj`/`node_modules`/`dist`/`__pycache__` 及隐藏目录下的文件；`dotnet build`/`dotnet test` 的构建产物不再引起 before/after 差异、`test_files_changed` 或 red/green/final 指纹不一致。
  - checks-only profile（无测试文件）仍为空指纹 `{}`；混合 manifest 中 checks-only 与 cases profile 并存的行为不变。
  - 既有测试文件变更检测能力不变：若测试源文件（非忽略目录）在运行中被修改或 red/green 间变化，仍会被 runner/reducer 检出并按既有规则判 FAIL。
- **权限与安全影响**：指纹用于保证「测试实现独占」与发现测试源被改动；忽略目录为固定封闭集合（5 个常见构建/依赖目录名 + 隐藏目录约定），不忽略普通测试源目录，不提供配置绕过入口。测试文件不得位于这些目录内（ARCH-CHG-0009 的测试文件路径均位于测试根顶层或 `Security/`、`Configuration/`、`Validation/`、`Host/`、`Support/`、`Seed/`、`Auth/`、`OAuth/`、`Users/`、`Apps/` 等普通目录）；若未来有测试源放在忽略目录，manifest 的 `test_file` 覆盖校验与 Gate 5 仍需人工注意。
- **性能影响**：轻微减少指纹计算量（跳过构建产物）。
- **对 ARCH-CHG-0009 推进的影响**：已批准的 manifest 哈希 `ae70e3d6…2726`、测试用例文档 SHA `6032d127…1c2aac` 与 S-1 red checkpoint 保持有效；修复并验证后仅需重新执行 S-1 green 三个 profile（`green:S-1:sa1`/`green:S-1:sa2`/`green:S-1:bv`）并由 reducer 生成新 summary，预期 `steps.S-1.status: GREEN_OK`、`green_verdict: GREEN_OK`、`errors: []`，red/green 指纹均为 `{}`。

## 6. 设计方案

### 6.1 忽略目录规则（`common.py`）

```python
IGNORED_HASH_DIR_NAMES = frozenset({"bin", "obj", "node_modules", "dist", "__pycache__"})


def _is_ignored_hash_path(relative: str) -> bool:
    parts = relative.split("/")
    for part in parts[:-1]:
        if part.startswith(".") or part in IGNORED_HASH_DIR_NAMES:
            return True
    return False
```

- 输入为相对于仓库根、posix 风格的路径（与现有 `relative = path.resolve().relative_to(root.resolve()).as_posix()` 一致）。
- 仅目录段（`parts[:-1]`）参与判定；文件名段不判定（避免误杀名为 `.foo.cs` 的文件；隐藏目录已由目录段前缀规则覆盖）。
- 规则为大小写敏感精确匹配目录段名（与 glob/路径匹配同一风格）。
- `collect_file_hashes` 在 `path.is_file()` 与 relative 计算之后、`sha256_file` 之前加入：
  ```python
  if _is_ignored_hash_path(relative):
      continue
  ```
- 其余逻辑（模式遍历、排序、缺省省略）不变。

### 6.2 边界与兼容

- 忽略规则是工具内固定策略，不写入 manifest/schema，避免改变 manifest 规范哈希与 Gate 5 批准对象；未来如需扩展忽略目录名，走新的工具变更记录。
- `manifest.py` 的 `_fingerprint_covered` 不感知忽略规则：它只校验 `cases[].test_file` 是否被 `fingerprints.include` 模式覆盖，测试源路径不在忽略目录，语义保持。
- `reducer.py` 不重新扫描磁盘，只比较结果快照中的 `test_file_hashes_before` / `test_file_hashes`；新 runner 产出的快照中不包含被忽略目录路径，既有红色基线快照（`{}`）与之天然一致。
- 旧结果快照保留原样（不回写、不删除），reducer 以同一 profile 最新 `started_at` 结果裁决。

### 6.3 自测设计

- `tests/test_common.py`（新增）：
  - `collect_file_hashes` 命中 `tests/test_sample.py` 与 `tests/Support/helper.cs`（正常测试源被纳入，含多层普通目录）；
  - `tests/obj/Debug/net8.0/Generated.cs`、`tests/bin/Debug/Gen.cs`、`tests/node_modules/pkg/x.cs`、`tests/dist/a.cs`、`tests/__pycache__/a.pyc`、`tests/.hidden/h.cs` 均被忽略；
  - 文件名为隐藏/点前缀但目录正常（如 `tests/.env.cs`）不被目录规则误杀（按文件名段不判定）；
  - 不存在文件省略、结果按路径排序等既有语义保持。
- `tests/test_runner.py`（新增 1 个测试）：
  - 构造含 `tests/obj/Debug/net8.0/Generated.cs` 生成行为的 profile（命令运行中在测试根 `obj/` 下写入 `.cs`），运行 red/green/final 后：`result["test_files_changed"]` 为 False、`before == after`、`test_file_hashes` 不含 obj 文件、summary 为 `FINAL_PASS`。
- 现有 85 个自测全部保持通过；总测试数以实际运行结果写入 §10。

### 6.4 文档同步清单

- `.claude/workflow/tools/test-evidence/README.md`：简介加入 ARCH-CHG-0011；fingerprints/runner/reducer 语义与自测数量同步「忽略构建产物/依赖/隐藏目录」。
- `docs/development/workflow.md`：测试指纹相关约束处补充测试源指纹忽略构建产物目录（`bin`/`obj`/`node_modules`/`dist`/`__pycache__` 及隐藏目录）。
- 其余文档（`plan-contract.md`、agent/skill 文档、模板、schema）仅在措辞直接涉及指纹采集实现时按需同步；不得改写 0009 文档或历史记录。

## 7. 约束与兼容性要求

- 必须保留的现有能力：manifest freeze/lint/hash 与路径模式覆盖；runner 唯一执行、结果快照/artifact 哈希/锁/超时；reducer 全部裁决与最终性规则；四类测试类型封闭集合；State 证据区渲染/校验与受保护区块；现有 85 个自测。
- 不允许修改的模块或接口：产品代码（`aspnet-core/**`、`apps/**`、`fast-api/**`）；ARCH-CHG-0009 的测试用例文档、manifest、Plan、证据与 State；`.claude/workflow/state/**`；历史变更记录与 ADR；既有证据目录内文件。
- 向后兼容要求：工具函数签名、CLI、result/summary 与 manifest schema 不变；不要求重新执行已通过步骤的 red 基线（S-1 red 指纹 `{}` 仍符合新规则）。
- 必须遵循的架构决策：ADR-0001（不动 vendor/vben）；ARCH-CHG-0006/0007/0010 的工具链契约。
- 其他技术约束：不新增依赖/测试框架/仓库顶层目录；工具自测仅用标准库 `unittest`；变更完成后回填本记录 §10/§11 并更新状态为「已完成」。

## 8. 实施任务

| 任务 | 内容 | 交付物 | 验收标准 |
| --- | --- | --- | --- |
| T1 | `common.py`：新增 `IGNORED_HASH_DIR_NAMES` 与 `_is_ignored_hash_path`，`collect_file_hashes` 跳过忽略目录下文件 | `common.py` 改动 | 规则如 §6.1；`py_compile` 通过 |
| T2 | 自测：新增 `tests/test_common.py` 与 `tests/test_runner.py` runner 级用例 | 新增/修改测试文件 | `python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` 全部通过（原 85 + 新增） |
| T3 | 文档同步：README、`docs/development/workflow.md` | 文档改动 | 指纹语义与自测数量一致；范围外文档未动 |
| T4 | 验证与回填：运行自测、`py_compile`、范围核对，回填 §10/§11 与状态 | 本记录 §10/§11 | 自测全绿；改动仅在 §4.1 范围；0009 哈希未变 |

依赖：T1 → T2 → T4；T3 可与 T2 并行，T4 需 T1–T3 完成。

## 9. 验证方案

1. **单元测试（Unit Test）**：在仓库根执行
   `python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v`
   —— 现有 85 个加本变更新增测试全部通过；实际测试数与结果写入 §10。
2. **静态检查（Static Analysis）**：
   - `python3 -m py_compile` 对 `common.py`、`tests/test_common.py`、`tests/test_runner.py` 通过；
   - 核对 `git status`/`git diff --stat` 仅涉及 §4.1 文件，无产品代码、无 0009 文档/manifest/证据改动、无历史记录/ADR 改动；
   - 核对 `docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json` 规范 `manifest_sha256` 仍为 `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`，测试用例文档 SHA-256 仍为 `6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`（不被本变更触碰）。
3. **行为核对**：
   - `collect_file_hashes` 在测试根含 `obj/Debug/net8.0/*.cs`、`bin/**`、`node_modules/**`、隐藏目录时不纳入指纹，测试源文件仍被纳入；
   - runner 运行时命令在 `tests/obj/` 下生成 `.cs` 不触发 `test_files_changed` 与 before/after 差异，red/green/final 仍得 `FINAL_PASS`。
4. **不适用项**：本变更不涉及产品代码，不需要 `.NET`/Vue/Python 产品构建或产品测试；ARCH-CHG-0009 的 S-1 green 重跑在修复完成后由执行代理按原批准 manifest 执行，其结果另行记录到 0009 流程（不在本记录 §10 中替代）。
5. 未通过项不得标记完成；如测试或范围检查失败，修复后重跑并如实记录。

## 10. 最终实施结果

2026-12-15 按 §8 T1–T4 完成实施并通过 §9 验证。

### 10.1 实施完成情况

| 任务 | 状态 | 实际改动 |
| --- | --- | --- |
| T1 | 已完成 | `common.py`：新增 `IGNORED_HASH_DIR_NAMES = frozenset({"bin", "obj", "node_modules", "dist", "__pycache__"})` 与 `_is_ignored_hash_path(relative)`（仅检查目录段 `parts[:-1]`：`.` 开头或属于忽略目录名集合即跳过）；`collect_file_hashes` 在 `path.is_file()` 与 relative 计算之后、`sha256_file` 之前加入 `if _is_ignored_hash_path(relative): continue`，并更新 docstring。 |
| T2 | 已完成 | 新增 `tests/test_common.py`：`IgnoredHashPathTests` 2 个用例（忽略目录判定；正常测试源/嵌套 `Support/helper.cs`/文件名的点号前缀/目录自身不被误判）+ `CollectFileHashesTests` 3 个用例（`tests/**/*.py` 与 `tests/**/*.cs` 只纳入正常测试源，忽略 `obj`/`bin`/`node_modules`/`dist`/`__pycache__`；显式 `tests/.hidden/*.py` 模式被忽略；单层模式同样忽略 `obj`/`bin`）。`tests/test_runner.py` 新增 `test_build_outputs_under_test_root_are_ignored_by_fingerprints`：三个 phase 的命令运行中在 `tests/obj/Debug/net8.0/Generated.cs` 生成文件，断言 `status=complete`、`test_files_changed=False`、`before == after`、指纹只含 `tests/test_sample.py`、文件确实生成、summary `steps.step-1.status=GREEN_OK` 且 `final_verdict=FINAL_PASS`。详见 §10.3 差异说明。 |
| T3 | 已完成 | 同步 `.claude/workflow/tools/test-evidence/README.md`（简介加入 ARCH-CHG-0011、reducer 指纹校验与 Manifest 要点补充忽略目录规则、自测数量 85 → 91 与覆盖描述）与 `docs/development/workflow.md`（manifest 规则与 Test Manifest 两处补充指纹采集跳过隐藏/构建产物/依赖目录；见 §11）。 |
| T4 | 已完成 | 运行工具自测、`py_compile`、`git status` 范围核对，核对 0009 manifest 规范哈希与测试用例文档 SHA-256 未变；回填本记录 §10/§11 与状态。结果见 §10.2。 |

### 10.2 验证结果

1. **工具自测（Unit Test）**：`python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v` → `Ran 91 tests in 2.364s`，`OK`（基线 85 + 本变更新增 6：`test_common.py` 5、`test_runner.py` 1）。
2. **静态检查（Static Analysis）**：
   - `python3 -m py_compile` 对 `common.py`、`tests/test_common.py`、`tests/test_runner.py`、`tests/support.py` 通过（`COMPILE_OK`）。
   - `manifest.py lint --manifest docs/architecture/changes/0009-iam-sso-login-and-management.test-manifest.json --repo-root .` → `status: success`；`manifest.py hash` → `ae70e3d68406478be7114b75cc8f2fa0f23d055ec14a5a83502d9b39eee22726`（未变）；测试用例文档 SHA-256 仍为 `6032d1278dc098bc18401a92a771da3efd8029c3e823ab5cc799b24ef81c2aac`；manifest 文件 SHA-256 仍为 `8fcc752f521ba74b91642288d9aa9e7c76b88011fc54cd0e4bf06172aecba8e3`。
   - `git diff --stat` 本变更新触及的跟踪文件 5 个：`.claude/workflow/tools/test-evidence/README.md`、`common.py`、`tests/support.py`、`tests/test_runner.py`、`docs/development/workflow.md`（+90/−12）；新增未跟踪文件 `tests/test_common.py` 与本记录。工作区中其余已修改的 `.claude/agents/**`、`manifest.py`、`reducer.py`、`runner.py`、schema/template 等为 ARCH-CHG-0010 已完成产物，本变更未触碰；未修改 `aspnet-core/**`、`apps/**`、0009 文档/manifest/Plan/证据/State 或历史记录/ADR。
3. **行为核对**：由 §10.2 第 1 项新增自测覆盖——`collect_file_hashes` 不纳入忽略目录文件、仍纳入正常测试源与多层普通目录；runner 运行中在测试根 `obj/` 生成 `.cs` 时 before/after 指纹一致、不触发 `test_files_changed`，red/green/final 经 reducer 得 `FINAL_PASS`。

### 10.3 与原计划差异

- 为实现 runner 级自测，额外修改了 `.claude/workflow/tools/test-evidence/tests/support.py`（未列入 §4.1 涉及文件清单）：在共享测试夹具 `EMITTER` 中新增可选参数 `--write <path>`，在写出 JUnit 报告后创建指定文件（用于模拟 profile 运行中在测试根 `obj/` 下生成构建产物）。该参数缺省不生效，既有测试命令未传 `--write`，全部 85 个原有用例行为不变。属于测试夹具辅助改动，不影响工具契约、manifest 或产品代码。
- `tests/test_common.py` 的用例事实组织为 2 个 `IgnoredHashPathTests` + 3 个 `CollectFileHashesTests`（§6.3 为场景清单，覆盖内容一致；对文件名点前缀用 `tests/.env.py` 验证，隐藏目录通过显式模式 `tests/.hidden/*.py` 验证）。
- 其余实现与 §6/§8 一致。

### 10.4 遗留问题

- 无未解决的工具缺陷；ARCH-CHG-0009 的 S-1 green 三个 profile 在本变更完成后按原批准 manifest 重跑，其结果记录在 0009 流程（不出现在本记录 §10）。

## 11. 文档更新记录

| 文件 | 更新内容 |
| --- | --- |
| `.claude/workflow/tools/test-evidence/README.md` | 简介加入 ARCH-CHG-0011 说明；reducer 指纹校验句补充忽略目录语义；Manifest 要点新增指纹采集忽略隐藏/构建产物/依赖目录规则（含文件名不受影响）；自测数量更新为 91 并补充新覆盖描述。 |
| `docs/development/workflow.md` | 测试用例阶段 manifest 规则与「Test Manifest」章节各补充一句：runner 采集测试指纹时跳过隐藏目录与 `bin`/`obj`/`node_modules`/`dist`/`__pycache__`，只覆盖测试源文件（ARCH-CHG-0011）。 |
| `docs/architecture/changes/0011-test-evidence-fingerprint-ignore-build-output.md` | 本记录：状态更新为已完成，回填 §10/§11。 |

## 12. 关联信息

- 变更记录：本文件 `docs/architecture/changes/0011-test-evidence-fingerprint-ignore-build-output.md`
- 关联变更记录：
  - `docs/architecture/changes/0006-test-evidence-run-results.md`
  - `docs/architecture/changes/0007-test-workflow-four-test-types.md`
  - `docs/architecture/changes/0010-test-evidence-gate5-fixes-and-trx-adapter.md`
  - `docs/architecture/changes/0009-iam-sso-login-and-management.md`（及同目录 `.test-cases.md`、`.test-manifest.json`、`.plan.md`；本变更修复后在 0009 流程中重跑 S-1 green）
- 工具与规范：
  - `.claude/workflow/tools/test-evidence/README.md`
  - `.claude/workflow/tools/test-evidence/common.py`
  - `docs/development/workflow.md`
- 工作流说明：本变更为工具链缺陷修复，按 ARCH-CHG-0006/0007/0010 同类方式以架构变更记录评审与实施，不创建 `.claude/workflow/state/ARCH-CHG-0011/`，不进入 Full/Lite 状态机；不修改 ARCH-CHG-0009 的 State（其步骤 S-1 保持 `in_progress`，红测证据不变）。
