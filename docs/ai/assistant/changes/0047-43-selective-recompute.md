# 工单 43 计算修复与增量重算

## 变更背景

基线 `8a176f8`。[工单 43](../../../../.scratch/ai-assistant/issues/43-selective-recompute.md) 接续[工单 42](0046-42-reproducible-computation.md)，原计算只能单次运行，进程退出后全部丢失。

## 变更内容和范围

沿用 [T22](../tasks.md) 的合成日温度入口。开发 Runner 和 Tool 传递有限故障分类。Assistant 负责预算、受控修复、登记及按依赖重算。AI API 装配并传递可核实进度。同步测试、文档和接口说明。

## 不涉及范围

不改计算口径、权限、隔离限制、正式业务规则和 ADR。不接收用户代码，不启用生产动态分析、真实数据或通用计算图。

## 影响分析

沿用依赖与独立开发镜像，不新增包。仅显式装配持久登记，恢复和复用前仍要复核当前授权。按[已确认入口](0002-spec.md)验证。

- Unit Test 用 Assistant 公开用例与受控故障核对修复、总预算和权限、隔离、歧义拒绝，不能证明实际容器隔离。
- Integration Test 通过助手 HTTP 核对执行次数、条件变化、授权范围与指纹变化、重启和失败进度。独立 Runner 验证故障分类与真实离线计算。仅使用合成资料，不证明 IAM 委派或 File 冻结清单。
- Static Analysis 与 Build Verification 核对受影响包及调用方、类型、依赖、镜像、链接和契约。

## 最终实施结果

在基线完成隔离合成范围验证。Assistant、Knowledge、Tool、AI API 构建、类型和依赖检查通过。174 项 Node.js 测试通过，无跳过，包括 3 项修复单元测试和 10 项计算 HTTP 测试。真实开发镜像接收故障注入，先后返回语法、类型错误，第二次修复后正常复算。按标签检查无残留，临时数据库已销毁。111 条本地链接、OpenAPI YAML 和 6 个内部引用、目录和空白检查通过。

### 实施和复现

- [开发镜像入口](../../../../fast-api/runner-probe/compute.py)和控制进程仅返回语法、类型错误分类。原测试中两者均为笼统失败。按 [Runner 说明](../../../../fast-api/runner-probe/README.md)离线重建专用镜像后，`python3 -m compileall -q *.py` 和 `python3 -m unittest -v test_analysis` 通过，6 项实测覆盖故障分类和环境限制。镜像 ID 前缀 `148c1997800d`。
- [Assistant 用例](../../../../nodejs/modules/assistant/core/src/analysis.ts)和 [HTTP 适配器](../../../../nodejs/services/ai-api/src/temperature-analysis.ts)共用请求预算与截止信号。原先错误无法修复，超限也没有进度。新增[单元测试](../../../../nodejs/modules/assistant/core/test/analysis.test.mjs)核对不同上限与授权、隔离、口径拒绝。修复只使用预设等价模板，继续独立复算。每次都经 Tool 和独立 Runner，禁用宿主执行。
- [HTTP 测试](../../../../nodejs/services/ai-api/test/temperature-analysis.test.mjs)中，首个双区间请求最初返回 400。加入可选比较区间后，改变第二个结束日仅新增一次调用。最初进程重启读取为 404，新增[本机登记](../../../../nodejs/modules/assistant/core/src/analysis-registry.ts)后，独立子进程已完成的首份结果可读，未成功的第二份必须重算。使用 Node.js 内置 SQLite，未配置文件时仍仅在内存保存。
- 覆盖测试还发现，排除文件的内容变化未改变原有日期映射，错误复用了结果。补充 [Knowledge 输入指纹](../../../../nodejs/modules/knowledge/core/src/daily.ts)后，文件版本、排除项解析指纹、权限集合、主体各自变化均独立触发重算。最新行为见[口径](../../sandbox/design.md)和[接口](../../sandbox/openapi.yaml)。
- 真实授权委派和 File 冻结清单联调 **BLOCKED**。保留合成资料和单机隔离开发边界。两个日期范围分别核验自己的清单，更换清单时保守重算，不声称对不同截止点复用。

使用 Node.js 24.19.0、pnpm 10.33.4。在 fast-api/page-reader 执行 `uv sync --frozen`，按[解析进程说明](../../../../fast-api/page-reader/README.md)设置 NEXUS_PAGE_READER 和 TESSDATA_PREFIX。将 ASSISTANT_TEST_DB 与 NEXUS_R2_TEST_URL 指向专用回环临时 pgvector/pgvector:pg16，测试后销毁。在 nodejs 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm -r --filter '...@nexus/tool-core' --filter '...@nexus/knowledge-core' --filter '...@nexus/assistant-core' --fail-if-no-match list --depth -1
node_modules/.bin/tsc -b modules/knowledge/core modules/tool/core modules/assistant/core services/ai-api
export ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev)
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/{assistant,knowledge,tool}/core/test/*.test.mjs services/ai-api/test/*.test.mjs
node scripts/check-deps.mjs
for pkg in modules/assistant/core modules/tool/core modules/knowledge/core services/ai-api; do
  node_modules/.bin/tsc -p "$pkg" --noEmit
done
```

### 合入集成后的复验

合入 `ddbf675`，重新冻结安装并执行 `node_modules/.bin/tsc -b modules/tool/core services/ai-api`、`node scripts/check-deps.mjs`，均通过。使用上述开发镜像 ID 和遥测设置，执行 `node --test --test-isolation=none modules/assistant/core/test/analysis.test.mjs modules/knowledge/core/test/daily.test.mjs modules/tool/core/test/analysis.test.mjs services/ai-api/test/temperature-analysis.test.mjs services/ai-api/test/http-tools.test.mjs`，25 项通过，无跳过。
