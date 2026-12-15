# 测试证据工具链（Test Evidence）

本目录实现 ARCH-CHG-0006 的 P1/P2：Gate 5 批准的测试 manifest、唯一测试执行入口 runner、JUnit/TRX/exit-code adapter、运行结果快照、确定性 reducer/summary，以及 State 测试证据区渲染与校验。ARCH-CHG-0007 将测试类型收口为 Unit Test、Integration Test、Static Analysis、Build Verification 四类，由 schema 与 `manifest.py` 强制校验。ARCH-CHG-0010 修复 Gate 5 前指纹覆盖死锁（按路径模式匹配）与混合 manifest 中 checks-only profile 空指纹被拦截的问题，并新增 `trx` adapter 接入 `.NET` 内置 `dotnet test --logger trx` 输出。ARCH-CHG-0011 使测试文件指纹采集忽略构建产物/依赖/隐藏目录（`bin`、`obj`、`node_modules`、`dist`、`__pycache__` 及点号开头目录），只覆盖测试源文件。

只使用 Python 3 标准库，不新增框架、依赖、CI 或业务代码；工具自身测试使用 `unittest`。

## 目录

```text
.claude/workflow/tools/test-evidence/
├── manifest.py              # manifest freeze / lint / hash
├── runner.py                # 唯一测试执行入口，写 <run_id>.result.json
├── reducer.py               # 校验结果快照，写 evidence-summary.json
├── state_evidence.py        # State 受保护证据区的渲染、写入与校验
├── common.py                # 标准库辅助函数
├── adapters/
│   ├── registry.json        # 已注册 adapter；未注册 adapter 在 lint 阶段拒绝
│   ├── junit_xml.py         # JUnit XML → cases
│   ├── trx.py               # Visual Studio TRX → cases
│   └── exit_code.py         # 退出码 → checks
├── tests/                   # 工具自测与临时 fixture
└── README.md
```

Schema 位于 `.claude/workflow/schemas/test-manifest.schema.json` 与 `test-run-result.schema.json`。运行态证据写入 `.claude/workflow/evidence/<change_id>/`，该目录由 runner 在运行时创建，不随本次实现预建，也不作为仓库文档。

## 工作流位置

1. **Gate 5 前（Skill）**：`test-case-design-agent` 写测试用例文档和 `<NNNN-slug>.test-manifest.json`，manifest 的 `source.test_cases_sha256` 先留空或 `null`；Skill 运行 `manifest.py freeze`，再运行 `manifest.py hash`，把输出 `manifest_sha256` 写入 `test-cases.state.md` 审批记录，供人工批准。Gate 5 同时批准测试用例文档与 manifest。
2. **红测（test-case-impl-agent）**：只通过 `runner.py` 执行本步骤已批准的 `red` profile，读取 `<run_id>.result.json` 与当前 summary；不得绕过 runner 直接执行测试或自报逐用例 PASS。
3. **绿测/最终（test-case-execution-agent）**：只通过 `runner.py` 执行 `green` / `final` profile，读取 reducer 生成的 summary 作为独立证据。runner 写证据目录不算执行代理修改仓库文件；代理仍不得直接 Write/Edit。
4. **State（state-agent）**：`record-implementation` / `record-test` 只接受 summary 与哈希；State 的 `TEST-EVIDENCE` 区块由 `state_evidence.py` 生成，state-agent 不得手改；`finalize` 用 `state_evidence.py --verify` 校验区块与 summary 哈希一致。
5. **部分进度**：一次运行结束后可显示 5/100 等结果，但必须等全部 `green` 与最终 `final` 才可能 `FINAL_PASS`；`test-cases.state.md` 只写最终裁决，不做逐用例实时更新，也不递归完成上游 State。

## 命令

以下命令均在仓库根目录执行；`<evidence>` 指 `.claude/workflow/evidence/<change_id>`。

### 1. freeze / lint / hash

```bash
python3 .claude/workflow/tools/test-evidence/manifest.py freeze \
  --manifest docs/architecture/changes/0006-...test-manifest.json --repo-root .

python3 .claude/workflow/tools/test-evidence/manifest.py lint \
  --manifest docs/architecture/changes/0006-...test-manifest.json --repo-root .

python3 .claude/workflow/tools/test-evidence/manifest.py hash \
  --manifest docs/architecture/changes/0006-...test-manifest.json --repo-root .
```

- `freeze`：计算 `source.test_cases_sha256`、写回 manifest、校验并输出规范 `manifest_sha256`。测试用例或 manifest 实质变化后必须重新 freeze，旧批准失效。
- `lint`：校验 ID/selector 唯一、引用完整、cwd 存在、adapter 已注册、路径安全、required 覆盖、四类测试类型枚举（cases 仅 `unit`/`integration`；checks 仅 `integration`/`static_analysis`/`build_verification`）、expected 组合、adapter 与类型兼容（`junit-xml`/`trx` 仅 cases，`exit-code` 恰好一个 check）、profile 内 required_ids 类型同质、每个 case 的 `test_file` 被 `fingerprints.include` 按路径模式覆盖（不要求测试文件已存在于磁盘；`**` 匹配零个或多个路径段，其余段 `*`/`?` 不跨 `/`）、无未知字段，并校验测试用例文档哈希。修改中的 manifest 可用 `--allow-unfrozen`。
- `hash`：只输出规范哈希；可加 `--approved-sha256` 对照批准值。
- 规范哈希排除 `approval`、`approved_manifest_sha256`、`manifest_sha256`，不会自引用。

### 2. runner

```bash
python3 .claude/workflow/tools/test-evidence/runner.py \
  --manifest docs/architecture/changes/0006-...test-manifest.json \
  --approved-manifest-sha256 <gate5-approved-sha256> \
  --profile red:S-1:unit \
  --phase red \
  --evidence-dir .claude/workflow/evidence/ARCH-CHG-0006 \
  --repo-root .
```

- `--phase` 可选；提供时必须与 profile 的 `phase` 一致，防止用错阶段 profile。
- 启动校验 manifest 规范哈希等于批准哈希、profile 存在、路径安全、cwd 存在，并获取 `<evidence>/.runner.lock`；已有锁时返回错误，不并发执行。
- 先写 `<run_id>.result.json`（`status: running`），再以 `argv` 数组直接启动子进程（`shell=False`），支持 `timeout_seconds`。
- 记录 argv（`{{evidence_dir}}` 替换为绝对路径）、cwd、退出码、stdout/stderr 日志、测试文件运行前后 SHA-256、artifact 哈希、runner 版本/哈希；结束后原子替换为 `complete / aborted / runner_error` 结果。
- 测试文件在运行中变化时写 `test_files_changed: true`，reducer 判失败；不修改测试或产品文件，不安装依赖。

### 3. reducer / evidence summary

```bash
python3 .claude/workflow/tools/test-evidence/reducer.py \
  --manifest docs/architecture/changes/0006-...test-manifest.json \
  --approved-manifest-sha256 <gate5-approved-sha256> \
  --evidence-dir .claude/workflow/evidence/ARCH-CHG-0006 \
  --repo-root .
```

输出 `evidence-summary.json`（或 `--out`）。reducer 以同一 profile `started_at` 最新的结果为准；最新结果为 `running/aborted/runner_error` 或无结果 → 不完整，不回退到更早通过结果。校验：

- manifest 哈希、批准哈希、change_id、profile、phase、step、adapter、argv、cwd；
- required ID 集合无缺失/未知/重复、各 ID 状态符合 manifest 预期；
- 测试文件运行前后一致、当前 profile 的 required 项引用带 `test_file` 的 case 时其指纹必须存在（checks-only profile 允许空指纹）、red/green/final 指纹一致（指纹采集跳过构建产物/依赖/隐藏目录，见 Manifest 要点）；
- artifact 路径在证据目录内、存在且 SHA-256 一致，主 artifact 必须出现在结果中；
- required case 重试后通过不算通过；adapter issues 使 profile 无效；
- final 必须晚于所有 green，最终指纹与 green 一致，且全部步骤 `GREEN_OK`；
- 未知 profile 结果使最终裁决 `BLOCKED`。

summary 为确定性输出（不含生成时间），每个 profile 含 `result_sha256`，并含 `final_result_sha256`；状态枚举 `RED_OK / RED_INVALID / GREEN_OK / FAIL / BLOCKED / INCOMPLETE / FINAL_PASS`。

### 4. State 证据区

```bash
# 渲染（不写文件）
python3 .claude/workflow/tools/test-evidence/state_evidence.py \
  --summary <evidence>/evidence-summary.json --kind plan

# 写入/替换受保护区块
python3 .claude/workflow/tools/test-evidence/state_evidence.py \
  --summary <evidence>/evidence-summary.json --kind plan \
  --state .claude/workflow/state/<change-id>/plan.state.md --write

# finalize 前校验（区块必须与 summary 完全一致）
python3 .claude/workflow/tools/test-evidence/state_evidence.py \
  --summary <evidence>/evidence-summary.json --kind test-cases \
  --state .claude/workflow/state/<change-id>/test-cases.state.md --verify
```

区块边界为：

```text
<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->
...
<!-- END TEST-EVIDENCE -->
```

- `plan` 区块显示步骤、进度和最新运行是否完整；`test-cases` 区块只接受 `FINAL_PASS / FAIL / BLOCKED`，不接受未完成 summary。
- 区块由工具原样写入；`state-agent` 不得编辑区块内文本，`finalize` 必须 `--verify` 通过。
- State 其他内容（审批、实施进度描述、状态历史）仍由 state-agent 按既有模板维护。

## Manifest 要点

```json
{
  "manifest_version": 1,
  "change_id": "ARCH-CHG-0006",
  "mode": "full",
  "source": {"test_cases_path": "...test-cases.md", "test_cases_sha256": "<freeze 写入>"},
  "cases": [{
    "case_id": "TC-U-1", "kind": "unit", "required": true, "owner_step": "S-1",
    "covers": ["FS-1", "AC-S1"], "test_file": "...spec.ts",
    "selectors": ["...spec.ts::returns success"],
    "expected": {"red": "fail", "green": "pass", "final": "pass"}
  }],
  "checks": [],
  "run_profiles": [{
    "profile_id": "red:S-1:unit", "phase": "red", "step_id": "S-1",
    "adapter": "junit-xml", "argv": ["...", "{{evidence_dir}}/red.xml"],
    "cwd": ".", "required_ids": ["TC-U-1"], "artifact": "red.xml",
    "artifact_patterns": ["*.png"], "timeout_seconds": 600
  }],
  "fingerprints": {"algorithm": "sha256", "include": ["...spec.ts"]}
}
```

- `case_id`/`check_id` 全变更唯一，按测试类型使用测试用例文档中的 ID（`TC-U-*` / `TC-I-*` / `TC-SA-*` / `TC-BV-*`）；工具不强制 ID 前缀。`covers` 至少一个来源；`required` 用例必须被某个 profile 引用；`owner_step` 必须有 profile。
- `kind` 为封闭四类：`cases[]` 仅 `unit` / `integration`；`checks[]` 仅 `integration` / `static_analysis` / `build_verification`。`manual`、浏览器/E2E、性能等四类之外的值被 lint 拒绝。
- expected 约束：`cases[]` 的 `red` 仅 `fail` / `pass`，`checks[]` 的 `red` 为 `fail` / `pass` / `not_applicable`；所有项的 `green`、`final` 必须为 `pass`。检查型 red 为基线记录，不称为 TDD 红测。
- 每个 `cases[].test_file` 必须被 `fingerprints.include` 按路径模式覆盖（纯字符串/路径段匹配，不要求文件已存在；`**` 匹配零个或多个路径段，其余段按 `fnmatchcase` 单段匹配且不跨 `/`，大小写敏感）；checks-only manifest 允许 `fingerprints.include` 为空（State 指纹记 `N/A`）。
- 指纹采集（runner `common.collect_file_hashes`，ARCH-CHG-0011）：按 `include` 模式 glob 匹配文件后，跳过路径中任一目录段为隐藏目录（`.` 开头）或构建产物/依赖目录（`bin`、`obj`、`node_modules`、`dist`、`__pycache__`，大小写敏感精确匹配）的文件，只对测试源文件计算 SHA-256；文件本身的点号前缀不受影响（如 `tests/.env.py`）。manifest 与指纹范围不变，构建工具在测试根 `obj/` 下生成的 `.cs` 等产物不会改变测试指纹。
- 一个 profile 一个命令、一个 adapter，且 `required_ids` 必须属于同一种 `kind`；`junit-xml` 与 `trx` 只能引用 cases，`exit-code` 必须且只能引用一个 check。
- 报告路径必须使用 `{{evidence_dir}}`，不得写入业务目录或测试根；artifact 为证据目录内相对路径。
- `artifact_patterns` 只收集证据目录内文件；runner 自动排除 `*.result.json` 与 `.runner.lock`。
- `preconditions` 当前只做字符串校验并在文档中声明，runner 不启动/停止服务；环境不满足时执行代理应返回 `BLOCKED`，不得伪造通过。
- 未注册 adapter 在 lint 阶段拒绝；新增 adapter 必须同时更新代码、`adapters/registry.json`、manifest 与测试。

## Adapter 现状

| adapter_id | 输入 | 产出 | 允许类型 | 说明 |
| --- | --- | --- | --- | --- |
| `junit-xml` | JUnit XML | `cases[]` | `unit`、`integration` | selector 匹配 `file::name`、`classname::name`、`classname.name`、`classname#name`、`file::classname::name`、`name`；未知 selector 记为 issue。 |
| `trx` | Visual Studio TRX（`dotnet test --logger trx`） | `cases[]` | `unit`、`integration` | 解析 `UnitTestResult`；selector 依次尝试 `testName`、`className::methodName`、`className.methodName`、`className#methodName`、方法名；提供 `required_ids` 时只上报该 profile 的 case，匹配到其他 manifest case 的结果忽略，未知 selector 仍记为 issue；TRX 缺失且退出码非零时合成 required cases 失败（见下）。 |
| `exit-code` | 进程退出码 | `checks[]` | `integration`、`static_analysis`、`build_verification` | 一个 profile 必须恰好一个 required check；退出码 0 为 passed，否则 failed。 |

### `trx` adapter 语义

- 输入约定：`dotnet test <test.csproj> --logger "trx;LogFileName=<artifact>.trx" --results-directory {{evidence_dir}}`；TRX 根元素为 `TestRun`（忽略 XML 命名空间前缀）。
- 结果映射：`outcome` 为 `Passed` → `passed`；`NotExecuted` / `Inconclusive` / `Pending` → `skipped`；其余取值（`Failed`、`Error`、`Timeout`、`Aborted` 等）→ `failed`。`duration`（`hh:mm:ss[.fffffff]`）换算毫秒。`[Theory]` 多行结果与 `junit-xml` 一致聚合：`failed > skipped > passed`，`retries = 行数 - 1`，`duration_ms` 求和；失败文本取 `ErrorInfo/Message` 与 `StackTrace`，计算 `failure_digest`。
- profile 作用域：runner 传入 manifest 的 `cases`、profile `required_ids` 与进程退出码。匹配到 manifest case 但不在 `required_ids` 内的结果被忽略，避免同一测试工程跨步骤全量运行时泄漏其他步骤的 case id；匹配不到任何 manifest selector 的结果记为 `unknown_selector` issue。
- 编译/启动失败：若 TRX 主 artifact 不存在，且 `required_ids` 非空且退出码非零，判定为构建或测试宿主失败，为每个 required case 合成 `status: failed`、`duration_ms: 0`、`retries: 0`、带 `note` 与 `failure_digest` 的结果；runner 在主 artifact 路径写入说明性占位文件并照常纳入 artifact 哈希。这样红测编译失败可判 `RED_OK`，绿测/终验编译失败判 `FAIL`，不会误判为通过。TRX 缺失但退出码为 0 或无 `required_ids` 时仍抛 adapter 错误（`BLOCKED`）；命令无法启动由 runner 在执行前处理。

四类之外的测试类型（manual、浏览器/E2E、性能、视觉、可访问性、安全渗透等）不在本流程范围，不提供对应 adapter；需要其他命令时只能归入四类之一并使用现有 adapter，否则应阻塞或调整范围。

## 验证

```bash
python3 -m unittest discover -s .claude/workflow/tools/test-evidence/tests -v
```

当前 91 个自测，覆盖 manifest freeze/lint/hash、未知字段/路径、四类 kind 枚举/expected 组合/adapter 兼容/profile 类型同质/指纹路径模式覆盖（含不存在测试文件与 `**` 语义）、check-only 与混合 manifest 空指纹流程、测试指纹采集忽略构建产物/依赖/隐藏目录（`tests/test_common.py` 与 runner 级用例）、JUnit/TRX/exit-code adapter（含 required_ids 过滤与 TRX 缺失失败合成）、runner 初始 running 快照/锁/超时/artifact/测试文件变化/TRX 占位 artifact、reducer 各裁决/指纹/artifact/最终性、State 证据区渲染与篡改检测。

## 边界与限制

- 本地结果文件与工具可由同一 OS 用户修改；哈希只能发现普通不一致，不抵抗恶意重建。本期为本地 L2，不宣称 CI 级防篡改。
- 不做单次运行内实时逐用例进度，不做事件流/事件哈希链，不做递归 State 完成传播；只提供运行结束后的结果快照与步骤级 summary。
- runner 不安装依赖、不启动服务、不自动修复；环境/工具缺失时由执行代理记 `BLOCKED`。
- 证据目录、summary 与结果文件属于运行态产物，不提交为业务文档；finalize 后至少保留 manifest、summary、最终结果、最终报告与 State 哈希。
