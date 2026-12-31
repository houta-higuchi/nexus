# 0045 工单 41 隔离分析工具

## 变更背景

基线 `c05d68e`。根据 [ADR 0003](../../adr/0003-execution.md)、[工单 41](../../../../.scratch/ai-assistant/issues/41-isolated-analysis.md) 和 [T21](../tasks.md)，在工单 06 的隔离实验与 09 的受控调用基础上提供独立开发 Runner。

## 变更内容

显式核对输入句柄和版本，使用离线预构建镜像和每次调用专属临时区。对资源、取消与输出实施约束。沿用[规格确认的入口](0002-spec.md)，通过公开工具发现、调用及独立 Runner 任务入口做 Integration Test，检查合成输入、配额拒绝、失败关闭与 Docker 资源回收。Build Verification 和 Static Analysis 检查构建、依赖、类型与文档。这些入口无法证明生产内核隔离或真实 IAM 授权。

## 变更范围

限 Node.js Tool 模块、独立 Python 实验目录、隔离分析说明、工单和本记录。

## 不涉及范围

不启用生产工具、通用 Shell、任意安装、普通 Worker 或 API 容器权限。正式权限、覆盖复核、图表与产物交付另行验证。

## 影响分析

复用 Docker CLI、Python 标准库和工作区既有依赖。仅在隔离开发环境中由受信装配传递合成数据，新增工具默认不部署，不改变已有工具的授权。

## 最终实施结果

已按开发环境范围验证。

- 新增 [Local 工具](../../../../nodejs/modules/tool/core/src/analysis.ts) 和[受信管道客户端](../../../../nodejs/modules/tool/core/src/analysis-channel.ts)。工具仅接收句柄与代码，按调用上下文读取所选表，返回受限数值、源行号、版本和指纹。未装配到实际 API 或 Worker。
- [独立控制进程](../../../../fast-api/runner-probe/analysis.py)使用[专用镜像](../../../../fast-api/runner-probe/Dockerfile.analysis)与只读匿名文件。延续 06 的 Docker CLI 和离线约束，新增独立预构建镜像，避免把原实验样例表带入每个任务。导出限定为管道内单个 JSON 对象，不读取用户指定文件。
- 初次没有工具和控制入口。随后测试暴露工作目录权限错误、缺少资源终止原因、取消参数与导出检查，逐项修复。全组回归时旧 CPU 软限计入容器启动耗时，正常结果也会被误判。改为固定入口就绪后计算 CPU 时间，并保留独立硬限和墙钟上限。具体档位及复现见[开发说明](../../../../fast-api/runner-probe/README.md)。
- 控制端 Python 3.9.6，Docker 20.10.14，镜像 ID 前缀 `ceb4accd9fcd`。Node.js 24.19.0 与 pnpm 10.33.4。执行 `pnpm install --frozen-lockfile`、`pnpm --filter @nexus/tool-core build`、`pnpm check:deps`，以及 `pnpm -r --workspace-concurrency=1 --filter '...@nexus/tool-core' --fail-if-no-match run <build|typecheck|test>`，覆盖 Tool 和 AI API。默认测试通过 74 项，跳过 18 项，其中实际 Docker 管道单独指定镜像验证，其余为宿主条件测试。
- T21 仅适用于隔离的合成开发场景。Docker 仍共享内核，不证明生产隔离，未验证控制进程被强制终止或引擎崩溃后的自动回收。未接通真实身份和资料，工具默认关闭。覆盖口径和数值独立复核留给工单 42。
- 使用 `DOCKER_BUILDKIT=0 docker build --network=none -f Dockerfile.analysis -t nexus-analysis:dev .` 构建，`python3 -m compileall -q *.py` 通过。工单 06 原有 3 项回归通过。修正 CPU 计时后 `python3 -m unittest -v test_analysis` 的 5 项全部通过，耗时 181.692 秒。覆盖 16 次实际容器调用，每次均检查销毁，核对离线、只读、空环境、重复标记、七种限额、异常、取消及非法导出。
- 设置 `ANALYSIS_TEST_IMAGE` 为本次镜像 ID 后，`node --test modules/tool/core/test/analysis.test.mjs` 的 4 项全部通过。受信管道调用计算 37 + 5 得到 42，错误镜像不可发现、不可调用。运行后按标签查询无残留。检查变更文档的本地链接与目录、Git 空白检查通过。
