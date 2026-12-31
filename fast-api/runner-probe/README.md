# 隔离计算实验

[工单 06](../../.scratch/ai-assistant/issues/06-offline-runner-probe.md) 对应 [T05](../../docs/ai/assistant/tasks.md) 的独立 Runner 部分。只在隔离开发机运行。受信控制脚本使用 POSIX 上的 Python 3.9 及以上标准库和 Docker CLI，需本地 Linux 容器引擎支持内存、交换区、进程和 CPU 配额。API 和通用 Worker 不应持有这些权限。

在本目录执行。首次准备基础镜像需要访问镜像仓库，构建与执行均不安装依赖。

```sh
docker pull python:3.12-alpine@sha256:3ed2b2d6f92e4b4fce1ae0ea0e6759f05799626387ec288962e947565ab7d3dc
DOCKER_BUILDKIT=0 docker build --network=none -t nexus-runner-probe:dev .
python3 -m compileall -q runner.py workload.py test_runner.py
python3 -m unittest -v test_runner
```

## 输入和判据

运行 `runner.run(job)` 只能选择下表固定场景。工作负载在预构建的 Python Alpine 镜像中运行，构建镜像只复制固定脚本和样例表。没有脚本、路径、镜像或环境参数入口。测试每次创建新容器，以非特权用户运行，移除全部 capabilities，禁止提权和外网，清空进程环境，无宿主目录挂载。任务的标准输出与错误共用字节预算，不落容器日志。

| job | 输入 | 预期 |
| --- | --- | --- |
| sum | [合成 CSV](rows.csv) 的三行金额 19、26、-3 | 总数 42，写入被拒，文件系统只读，环境变量为空，启用的接口仅 lo，外部地址无路由 |
| sleep | 休眠 120 秒 | 就绪后 5 秒由控制端强制中止，返回 time_limit |
| allocate | 申请 128 MiB | 64 MiB 内存上限，不给额外交换空间。须由 Docker 证实 OOMKilled 才返回 memory_limit |
| print | 输出 8192 字符后休眠 | 超过 4096 字节即强制中止，返回 output_limit，不交付截断内容 |
| exception | 写入标记后抛出异常 | 返回 failed，丢弃错误输出 |

每个容器使用独立的 1 MiB tmpfs 工作目录，并限制为 0.5 CPU、16 个进程。工作负载检查目录为空后独占创建同名标记，写入场景名，发出就绪帧。目录非空时返回 dirty_workspace 并停止。测试在每次退出后按容器 ID 查询 Docker，要求包括已停止的容器在内均无记录。每次故障后立即提交汇总，复查目录和结果。

启动与 Docker 管理命令单独设 90 秒超时。缺少镜像、引擎不可用或无法确定执行状态时让测试失败，不能改成在宿主机运行计算代码。

## 工单 41 · 受控分析开发环境

[T21](../../docs/ai/assistant/tasks.md) 另用 [Dockerfile.analysis](Dockerfile.analysis) 构建离线分析镜像。沿用上面的基础镜像与实验机，要求 Linux cgroup v2、seccomp、memfd 封印与本地默认 Docker 引擎。仅在隔离开发机运行受控合成任务。不得向生产、普通 Worker 或 API 开放容器管理权限。

在本目录执行。保留本次构建产生的镜像 ID 作为部署输入。容器使用 Python 3.12 Alpine 标准库，无额外安装步骤。

```sh
DOCKER_BUILDKIT=0 docker build --network=none -f Dockerfile.analysis -t nexus-analysis:dev .
export ANALYSIS_TEST_IMAGE="$(docker image inspect --format '{{.Id}}' nexus-analysis:dev)"
python3 -m compileall -q analysis.py compute.py test_analysis.py
python3 -m unittest -v test_analysis
```

继续在同一终端按 [Node.js 说明](../../nodejs/README.md) 准备工具链后执行下列命令。未指定镜像 ID 时跳过真实管道集成测试。两组 Docker 测试应串行运行，使用单独的实验引擎，方便按标签核查容器清理。

```sh
cd ../../nodejs
pnpm install --frozen-lockfile
pnpm --filter @nexus/tool-core build
node --test modules/tool/core/test/analysis.test.mjs
```

[开发装配](../../nodejs/modules/tool/core/test/analysis.test.mjs) 单独启动 `python3 analysis.py <已核准的镜像 ID>`，只向控制进程提供 PATH 和临时 HOME。控制器核对本地镜像、卷声明和引擎配额，通过专用标准输入输出管道接受受信宿主任务。没有监听端口。只允许受信宿主持有管道。在独立的单控制进程中，最多同时运行两个任务，同一租户一个。任务传租户用于准入，容器只收到代码和选定表的行。关闭输入管道会取消活跃任务。

- 每次新建容器，关闭网络、IPC 共享、日志和提权，根目录只读。计算前校验 cgroup 限额，工作区为独立的 1 MiB tmpfs。输入是密封的只读匿名文件，入口提供 `INPUT` 路径。
- 容器限 0.5 CPU、64 MiB 内存、无附加交换区、8 个进程。就绪后主计算进程用 CPU 计时器限制为 0.5 秒。另设内核 CPU 资源上限，扣除进程启动消耗后软限为 1～2 秒，硬限再加 1 秒。固定入口发出就绪帧后墙钟上限 15 秒，启动单独限 60 秒，标准输出和错误共计 16384 字节。取消、超限和故障由控制器强制删除容器。
- 仅接收一次 `export({"metrics":{"sum":42},"rows":[1,2]})`。逻辑导出路径固定为 `result.json`，类型固定为 `application/json`。控制器只读取输出管道，不从容器复制文件。拒绝额外字段、重复键、多个对象、非法指标及过长的行号列表。故障不返回部分数据与原始错误。
- [测试](test_analysis.py)检查资源拒绝原因与每次调用后的容器清理。OOM 由 Docker 状态判定。CPU、进程、磁盘诊断来自合成任务的退出状态，代码可捕获异常或自行退出，不能用这些诊断证明任意代码的行为。隔离和配额依赖内核、引擎和控制端。控制进程强制终止或引擎崩溃后的自动回收尚未验证。

[工单 43](../../docs/ai/assistant/changes/0047-43-selective-recompute.md) 更新了计算入口，请重新构建专用镜像并更新核准 ID。未捕获的语法和类型错误分别退出 74 和 75，控制端仅在就绪后没有额外输出且未 OOM 时映射为 `syntax_error` 和 `type_error`。这两种诊断只允许助手在原预算和授权内切换等价代码。退出码可由计算代码自行产生，不能作为隔离证明或授权依据。容器、控制端和 Tool 均不自行重试。
