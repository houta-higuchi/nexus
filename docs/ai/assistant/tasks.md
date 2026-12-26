# 企业 AI 助手实施阶段与自动化验收

[评审决策](requirements.md) · [架构与依赖](../architecture.md) · [质量样本](../evaluation/design.md) · [工程规范](../../../nodejs/AGENTS.md)

**正式文件问答里程碑仍为 BLOCKED。** 真实资料接入须先通过 T10，再由 T16 贯通 File Admin 选版、等待、回答、原版核验与撤权。[本轮集成记录](changes/0061-integration.md)分别列出合成回归、真实 IAM 隔离联调和评审修正。

原平台 [47 张工单](../../../.scratch/ai-assistant/issues/)中，40 张的验收项已全部勾选。原有 143 项中已勾选 127 项。工单 32 新增两项双端回归后共 145 项，剩余 7 张的 18 项见下表。[七张 H5 专项工单](#h5-验收环境)另列。勾选范围以各工单 Comments 为准，测试执行次数单独统计。

## 隔离登录及授权

主线 `614142da` 经 `aa62be91` 合入。IAM 授权工单 [31 机器身份](../../../.scratch/iam-authorization/issues/31-machine-identities.md)、[33 单记录委派](../../../.scratch/iam-authorization/issues/33-delegated-calls.md)、[34 任务身份](../../../.scratch/iam-authorization/issues/34-task-identity.md)、[42 检索范围](../../../.scratch/iam-authorization/issues/42-retrieval-scope.md)、[43 站点迁移](../../../.scratch/iam-authorization/issues/43-file-migration.md)已完成隔离验收。42 使用合成索引，43 在 Testing 按指定文件 ID 验证。AI 的[文件访问客户端](changes/0056-17-iam.md)已与真实 IAM 验证机器令牌、报告附件委派和任务准入。任务关系不能充当跨服务证明。身份不可确认时不得回退到管理员、索引账号或提交者标识。

[工单 33](../../../.scratch/ai-assistant/issues/33-capability-directory.md)在[AI Admin 站点](changes/0058-33-sso.md)独立验证登录。管理员只读合成工具目录，普通助手用户无管理应用准入。仅有站点准入的用户和已撤权的管理员均不能通过网关或直调读取。发布写入未开放。

### T06 个人会话复验范围

- [工单 10](../../../.scratch/ai-assistant/issues/10-personal-chat.md)使用 [Personal 的五个入口](sso.md)。两名用户通过真实 SSO 进入助手。一人选择助手与模型模式，逐段收到回答，刷新没有重复提交。另一人读取会话和订阅事件均被拒。同一登录双标签页同参重试返回原 Run，异参复用返回 409。经网关和直调提交未开放用途均不新增 Run。
- [History 专项](changes/0060-t06.md)在独立测试库单独发布九个操作，通过 Chrome 内同源 HTTP 和 SSE 验证搜索、重命名、置顶、归档、删除、编辑与追问的分支祖先、临时会话隔离、越权与撤权。关页后从任务列表返回本人原会话的同一等待项。首发页面仍隐藏这些操作，未接入长期记忆、后台执行与完成通知。
- 无证据时重生成返回 `409 reanalyze`，重新分析保留原分支。[工单 29](../../../.scratch/ai-assistant/issues/29-regeneration.md)仅在[合成场景](changes/0033-29-regeneration.md)成功复用原证据。真实 SSO 下仍需获准的资料或工具来源，完整 T06 尚未通过。

## 尚待真实联调的条件

| 工单 | 已勾选 / 总数 | 仍需验证 |
| --- | --- | --- |
| [17 文件授权](../../../.scratch/ai-assistant/issues/17-file-authorization.md) | 0 / 3 | 登记 AI 文件用途，由 File 逐版本复核并提供受控读取。比对委派、索引机器与后台任务对同一版本的权限，覆盖快照、撤权、缓存及授权故障 |
| [18 从 File 启动](../../../.scratch/ai-assistant/issues/18-file-launch.md) | 0 / 3 | 由可信后端签发短期不透明启动标识，从 File Admin 经 SSO 带明确版本进入助手，复验过期、身份替换、失效和提问范围 |
| [20 等待文件](../../../.scratch/ai-assistant/issues/20-file-wait.md) | 2 / 3 | 真实服务提供隔离文本版本，等待期间不回退、不重复调用模型，完成后打开同版原文 |
| [30 私有附件](../../../.scratch/ai-assistant/issues/30-private-attachments.md) | 0 / 3 | 接通受控创建、私有读取、下载、到期和 IAM 映射，验证跨账号隔离、跨会话复核与搜索排除。实际入口保持关闭 |
| [31 撤权](../../../.scratch/ai-assistant/issues/31-revocation.md) | 1 / 3 | 在真实链路验证缓存预热后逐环节撤权，并检查历史、派生回答、回放、引用与原版下载 |
| [32 文件问答里程碑](../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md) | 1 / 6 | 补齐真实启动、版本下载、委派及 File 执行记录。按下文 T16 贯通同一 Run，重跑 R4，另验电脑发问后手机接续和手机选材后电脑停止 |
| [40 稳定清单](../../../.scratch/ai-assistant/issues/40-stable-manifest.md) | 2 / 3 | File 按授权和截止点冻结带有效期的版本集合，核对跨页去重、总数与结束标志。普通分页不能支撑全量结论 |

[File 迁移协议](../../iam/authorization/file-migration.md)只核验站点用户。现有[版本下载](../../file/upload/openapi.yaml)仍缺面向 AI 三类身份的逐版本授权与读取。17、18 阻塞真实选版与等待（20），17 阻塞真实撤权（31），32 需贯通这些链路。普通上传不能保证 30 的私有归属和生命周期。40 只限制全量结论，不阻塞指定版本阅读。

[工单 25 来源同步](../../../.scratch/ai-assistant/issues/25-source-sync.md)的 3 项勾选仅覆盖合成消费端，未计入上表 7 张。真实 T12 仍缺 File 可靠的来源修订通知及可对账的权威状态。[目录分页](../../file/organization/openapi.yaml)不能证明增量完整或集合稳定。预览、下载、真实业务服务、模型供应商和生产留存也须在相应服务接通后复验。开发 Runner 的结果不放行生产动态代码，评测基线不设未获确认的质量阈值。

## 路径与并行依赖

| 阶段 | 可交付结果 | 开放条件 |
| --- | --- | --- |
| Phase 0 | 可丢弃的技术原型与选型证据 | T01～T05、T26。验证移动端环境。明确 Pi 接入和恢复可行性，未通过的候选需记录替代路线 |
| Phase 1 | 基础单 Agent、个人会话、受控 Tool、最小模型和追踪能力 | T06～T09、T27。交付双端基础对话。仅用合成资料验证尚未具备真实授权的能力 |
| **Phase 2** | **首个正式里程碑。File Admin 选文件提问，答案可核验到原版本** | T10～T16、T28。双端同步验收。T10 为企业数据接入前提。每种开放格式须通过对应测试 |
| Phase 3 | AI Admin 配置发布、工具与技能治理、模型治理 | T17～T19。此前用受控的部署配置提供最小能力 |
| Phase 4 | 可复核的全量分析和隔离计算 | T20～T22。清单不可靠时禁用全量结论，隔离失败时关闭动态执行 |
| Phase 5 | 长期记忆、案例回归、持续优化 | T23～T25。先验证删除、权限和质量，再扩大使用范围 |

各阶段可用合成资料并行开发。真实服务接入按 [File 契约边界](../knowledge/design.md)复核。只有全量统计依赖稳定清单，普通指定版本阅读可单独验收。

## 测试矩阵

类型缩写为 U（Unit Test）、I（Integration Test）、S（Static Analysis）、B（Build Verification）。每期重跑受影响包构建、依赖检查和已覆盖的回归集。浏览器场景通过自动化集成测试断言。

| 编号 | 类型 | 输入与可观察结果 |
| --- | --- | --- |
| T01 | B、S | 锁定 Node、pnpm、Pi 及 NestJS 版本。单独构建契约、实现和最小宿主。故意跨包导入实现、循环依赖、泄漏 Pi 类型的样例均被拦截 |
| T02 | I | NestJS + Fastify 装配 Pi Agent 与模型适配器。可控模型先请求新登记的工具再回答。变更下一轮上下文和工具集合，核对实际发送内容、调用顺序及流式事件 |
| T03 | I | 同轮两次读取，一次完成、一次等待。分别在登记前、落盘后、通知后中断，注入丢失和重复通知。恢复后按原 ID 补齐，已完成调用计数为一，旧租约不能提交 |
| T04 | I | 断开 SSE、重复续订、过期游标、立即补充、排队及取消竞态。核对快照水位、事件去重、补充生效轮次、队列顺序和唯一终态 |
| T05 | I | 合成扫描页、表格和大文件验证解析定位与资源消耗。独立开发 Runner 用合成数据验证离线计算、超限中止和清理。分别记录可用格式与隔离候选 |
| T06 | I | 两个用户通过 SSO 访问个人会话。编辑、追问、重新生成和重新分析产生正确分支。跨用户访问被拒，双标签提交只创建一个活跃 Run |
| T07 | U、I | 注册合成设备查询和固定规则工具。非法参数、越权、停用和超预算均不触发业务调用。部分结果带覆盖数，未知结果不自动重做，设备查询不访问 Knowledge |
| T08 | U、I | 外部模型请求受限资料时检查出站捕获。无匹配内部模型则停止。注入限流和流式失败，核对重试、预留、结算、每次尝试及无重复输出 |
| T09 | I、S | 从反馈定位 Run、轮次、工具、路由及错误。日志与事件中搜不到预置的敏感标记。禁用追踪采样仍有完整用量记录 |
| T10 | I | IAM 与 File 联调覆盖用户委派、索引机器和任务恢复。对同一资源在等待、重排、外发、回放和下载前撤权，后续独立操作拒绝。授权服务不可用时不泄漏来源 |
| T11 | I | 从 File Admin 带明确版本启动。过期、错用户和失效选择均不能扩大范围。桌面私有附件在其他账户、企业搜索和默认入库列表不可见 |
| T12 | I | 同一版本两人等待，取消其一，另一人恢复。乱序、漏发和重复版本通知经对账收敛。处理 V2 时问最新只能等待，不能回退 V1 或绕过队列 |
| T13 | U、I | 逐项运行[格式表](../knowledge/processing.md)和 R1。核对页区、章节、单元格、行、对象及原图。低置信数字与失效公式不能悄悄进入计算 |
| T14 | I | 运行 R2。对比精确编号、词法、向量与混合结果。断开重排、切换索引并回滚，核对授权候选、索引空间、适用版本及降级标记 |
| T15 | U、I | 运行 R0、R3。把 75℃ 改成 85℃，替换为未知 ID 或其他 Run 引用，检查所有 SSE 帧和快照均无错误陈述。撤权后搜索、摘要与阅读器均隐藏相关内容 |
| T16 | I | 贯通下文首个里程碑，抓取 File、模型、事件及浏览器输出，关联同一 Run。重跑 R4，检查重启后结果和引用位置 |
| T17 | I | 部署 Local 工具和导入 HTTP 操作，测试、启用、停用及不兼容更新。下一次请求仅发现已启用的授权版本，旧实例心跳不能覆盖人工停用 |
| T18 | U、I | 发布两个技能并指定其一。缺必需工具、路径越界和包内脚本被拦截。回滚后新任务加载指定版本，进行中任务遵守紧急停用 |
| T19 | I | 非管理员无法变更策略。授权管理员发布或回滚助手和模型配置，核对审计、并发配额、各用途部署及价格版本，密钥不回显 |
| T20 | I | 两个目录共享同一文件，翻页期间新增版本。按截止清单去重，核对总数。已过期或缺一页时拒绝全量结论 |
| T21 | I | 逐项验证 Runner 无外网、无宿主数据、无凭据、输入只读和资源限额。超时或异常退出后无残留，另一 Run 读不到临时内容 |
| T22 | U、I | 运行 R5。固定时区重算已知数据集，核对行映射、覆盖率、结果、图表和修复上限。修改一个筛选条件后只重算依赖它的产物 |
| T23 | U、I | 运行 R6。缩小范围、切换分支、修改和清除偏好后检查实际模型请求。临时会话不读写长期记忆，已撤权摘要不能通过缓存返回 |
| T24 | I | 从脱敏反馈构建可复现样本，同条件比较两配置，插入错误引用使发布检查失败。复跑不能产生业务副作用 |
| T25 | I、B | 按相同样本及预算对照延迟、完成率、费用与质量。记录基线、阈值和偏差，构建仅装配选定模块的宿主，验证可独立替换适配器 |
| T26 | I、B | 构建移动原型，在四类浏览环境验证登录回跳路径、软键盘、安全区域、流式中断与前台恢复，记录环境及自动化限制 |
| T27 | I、S、B | 构建同一助手的两套视图。验证登录、主题、抽屉、中文输入、消息渲染、助手切换、任务控制、弱网恢复与换号隔离 |
| T28 | I | 从手机选择已有文件和知识库，跨设备继续同一任务，全屏核验指定版本后返回原消息。撤权及授权故障后受限内容不可见 |

## H5 验收环境

[专项设计](h5.md)对应以下七张[前端与自动化测试工单](changes/0100-h5-implementation.md)。表内只列直接前置。已规划的服务能力用于联调。

| 阶段 | 工单 | 直接前置 | 验收 |
| --- | --- | --- | --- |
| Phase 0 | [48 技术原型验证](../../../.scratch/ai-assistant/issues/48-h5-probe.md) | 无 | T26 |
| Phase 1 | [49 登录与基础对话](../../../.scratch/ai-assistant/issues/49-h5-chat.md) | 10、48 | T27 |
| Phase 1 | [51 历史会话管理](../../../.scratch/ai-assistant/issues/51-h5-history.md) | 11、49 | T27 |
| Phase 1 | [52 任务控制与跨设备接续](../../../.scratch/ai-assistant/issues/52-h5-tasks.md) | 14、49 | T27 |
| Phase 1 | [53 回答反馈](../../../.scratch/ai-assistant/issues/53-h5-feedback.md) | 16、49 | T27 |
| Phase 2 | [50 引用阅读与重新生成](../../../.scratch/ai-assistant/issues/50-h5-evidence.md) | 21、29、49 | T28 |
| Phase 2 | [54 文件与知识库选择](../../../.scratch/ai-assistant/issues/54-h5-sources.md) | 20、24、49 | T28 |

[H5 集成结果](changes/0100-h5-implementation.md)按提交列出桌面 Chrome 与隔离 IAM 复验。七张专项工单的 30 项条件已勾选 9 项，缺少真实宿主或服务的场景仍为 **BLOCKED**。

同一验收编号下的工单共同覆盖该项。T27 包含复制、评价和错误反馈，须在 Phase 1 验收。[32 双端回归](../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md)依赖 31、50、51、52、54，验证 T16。Phase 3～5 回归受影响的双端能力。

iOS Safari、Android Chrome、企业微信及钉钉内置浏览器分别记录系统、宿主版本和自动化结果。T26 可用合成内容和模拟回跳。T27、T28 在各目标环境自动验证真实 SSO 回跳、输入、恢复及相应业务链路。桌面缩窄视口仅作布局回归。缺少工程、设备或必要服务时对应项记 BLOCKED。若必需验收无法归入四类自动化测试，设计阶段返回 `needs_input`。

## T16 的最小验收故事

1. File Admin 中选择设备手册 V3，设为“仅选中资料”。V3 第 32 页的 E001 上限为 75℃，V2 和另一本无权手册写有不同值。问“E001 上限是多少”。
2. V3 正在解析。界面显示等待，断线并重启 Worker，期间发布 V4。完成后恢复同一任务，仍用明确选中的 V3。只展示有依据的 75℃，点击引用打开 V3 第 32 页并定位原文。
3. 追问材料未记载的事故原因，返回证据不足。撤销 V3 访问权后再次打开历史或重连，受限正文、标题、片段和下载均不可取得。另测用户主动选择最新版本，此时必须等待 V4 就绪。
4. 在电脑发问后用同一用户在手机打开该消息。切后台再返回，同一 Run 只交付一次答案。手机全屏查看 V3 第 32 页后返回原消息，追问在电脑端可见。另测手机选择 V3 并限定仅选中资料后发问、电脑停止，以及撤权后双端重连。

**原型须给出结论的事项**　Pi Agent 能否接续未完成工具批次，流式事件与干预如何映射，运行时 Schema 如何与模型兼容，各格式解析质量与中文召回成本，隔离候选的兼容性及资源上限。若 Pi 接续失败，先对比同框架底层循环接口，再复审适配方案。不得据此直接增加第二套调度器。

## 隔离全量回归

业务代码基线 `efe66a10`，合成回归 23 组，全部通过，零跳过。前后端构建、类型与依赖检查通过。后续至 `a1bce44f` 新增 History 隔离测试、登记及说明。真实 IAM 专项与部署检查见[集成记录](changes/0061-integration.md)，未计入下表。

| 范围 | 通过次数 | 覆盖内容 |
| --- | ---: | --- |
| Python | 19 | 页区解析 5、解析实验 5、离线 Runner 3、隔离分析 6 |
| 独立检索实验 | 5 | 合成中文检索与候选边界 |
| Node.js 工作区 | 274 | 模块与组件 101、AI API 163、模型替换宿主 2、依赖及遥测检查 8 |
| 独立 PostgreSQL 检索复验 | 9 | 重跑 AI API 中默认用 PGlite 的检索与换代测试 |
| Chrome | 19 | AI Admin 2、AI 助手 17，含补充后排队、跨重启和 V3 第 32 页核验 |
| 合计 | 326 | 317 项不同用例，另有 9 次跨数据库复验 |

### 环境与数据

从仓库根目录在同一 Bash 会话执行。使用 [Node.js 24.19.0 与 pnpm 10.33.4](../../../nodejs/README.md)、Corepack、uv、Python 3.13、Chrome、OpenSSL、Tesseract 的 eng 和 chi_sim 数据。调整语言包路径。按[开发 Runner](../../../fast-api/runner-probe/README.md)准备基础镜像和独占的本地 Docker 引擎，支持 cgroup v2 与 seccomp。仅用合成资料。本次使用 PostgreSQL 16.14、pgvector 0.8.2。数据库绑定本机随机端口，退出该 Bash 会话时删除。不要指向已有数据库。

```bash
set -euo pipefail
export npm_config_workspace_concurrency=1 OTEL_TRACES_SAMPLER=always_off
export TESSDATA_PREFIX=/usr/local/share/tessdata
export NEXUS_PAGE_READER="$PWD/fast-api/page-reader"
unset NEXUS_R2_TEST_URL
for project in page-reader probes/document-parsing; do
  (
    cd "fast-api/$project"
    uv sync --frozen --python 3.13
    uv run --frozen python -m compileall -q ./*.py
    uv run --frozen python -m unittest -v
  )
done
(
  cd fast-api/runner-probe
  DOCKER_BUILDKIT=0 docker build --network=none -t nexus-runner-probe:dev .
  DOCKER_BUILDKIT=0 docker build --network=none -f Dockerfile.analysis -t nexus-analysis:dev .
  python3 -m compileall -q ./*.py
  python3 -m unittest -v test_runner
  python3 -m unittest -v test_analysis
)
ANALYSIS_TEST_IMAGE=$(docker image inspect --format '{{.Id}}' nexus-analysis:dev)
export ANALYSIS_TEST_IMAGE
(
  cd nodejs/probes/document-retrieval
  pnpm --ignore-workspace install --frozen-lockfile
  pnpm run build
  node --test --test-reporter=tap --test-concurrency=1 dist/retrieval.test.js
)
```

### 数据库与工作区

```bash
password=$(openssl rand -hex 18)
cid=$(docker run --detach --rm --publish 127.0.0.1::5432 \
  -e POSTGRES_PASSWORD="$password" -e POSTGRES_DB=assistant pgvector/pgvector:pg16)
trap 'docker stop "$cid" >/dev/null' EXIT
for ((i=0;i<90;i++)); do
  if docker exec "$cid" pg_isready -h 127.0.0.1 -U postgres -d assistant >/dev/null; then break; fi
  sleep 1
done
docker exec "$cid" pg_isready -h 127.0.0.1 -U postgres -d assistant
docker exec "$cid" createdb -U postgres retrieval
docker exec "$cid" psql -v ON_ERROR_STOP=1 -U postgres -d retrieval \
  -c "CREATE EXTENSION vector" \
  -c "SELECT current_setting('server_version'), extversion FROM pg_extension WHERE extname='vector'"
port=$(docker port "$cid" 5432/tcp | cut -d: -f2)
export ASSISTANT_TEST_DB="postgres://postgres:$password@127.0.0.1:$port/assistant"
(
  cd nodejs
  pnpm install --frozen-lockfile
  pnpm build
  pnpm typecheck
  pnpm check:deps
  NEXUS_R2_TEST_URL="postgres://postgres:$password@127.0.0.1:$port/retrieval" \
    node --test --test-reporter=tap --test-concurrency=1 services/ai-api/test/retrieval.test.mjs
  for manifest in modules/*/*/package.json packages/*/package.json services/*/package.json; do
    (cd "${manifest%/package.json}" && node --test --test-reporter=tap --test-concurrency=1 test/*.test.mjs)
  done
  node --test --test-reporter=tap --test-concurrency=1 scripts/*.test.mjs
)
```

### 两个前端

在工作区构建后执行，保留同一组数据库、解析和镜像变量。测试自行启动回环站点和浏览器，详见[助手说明](../../../apps/ai-assistant/README.md)及[管理后台说明](../../../apps/ai-admin/README.md)。

```bash
for app in ai-admin ai-assistant; do
  (
    cd "apps/$app"
    corepack pnpm install --frozen-lockfile
    corepack pnpm typecheck
    corepack pnpm build
    node --test --test-reporter=tap --test-concurrency=1 test/*.test.mjs
  )
done
docker stop "$cid" >/dev/null
trap - EXIT
unset ASSISTANT_TEST_DB password
```

核对各组实际运行数、错误和跳过项。Python 应输出 `OK`，各 TAP 汇总的 `fail`、`cancelled`、`skipped`、`todo` 均应为 0。缺少数据库、解析器、独立 Runner 或浏览器时，受影响的回归记为 **BLOCKED**，不能用命令退出码推断全部通过。
