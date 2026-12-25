# 隔离计算实验

[工单 06](../../.scratch/ai-assistant/issues/06-offline-runner-probe.md) 对应 [T05](../../docs/ai/assistant/tasks.md) 的独立 Runner 部分。只在隔离开发机运行。受信控制脚本使用 POSIX 上的 Python 3.9 及以上标准库和 Docker CLI，需本地 Linux 容器引擎支持内存、交换区、进程和 CPU 配额。API 和通用 Worker 不应持有这些权限。

在本目录执行。首次准备基础镜像需要访问镜像仓库，构建与执行均不安装依赖。

```sh
docker pull python:3.12-alpine@sha256:3ed2b2d6f92e4b4fce1ae0ea0e6759f05799626387ec288962e947565ab7d3dc
DOCKER_BUILDKIT=0 docker build --network=none -t nexus-runner-probe:dev .
python3 -m compileall -q runner.py workload.py test_runner.py
python3 -m unittest -v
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
