# 验证 OTLP 后端切换与回退

[R09 验收标准](../../docs/framework/observability/acceptance.md) · [SigNoz 运行与授权边界](README.md) · [IAM 负载](test_iam.py) · [合成 Agent](test_agent.py)

## 环境

仅用于可信单用户开发机。需要 .NET 10、Python 3.9+、Docker Compose v2、Linux amd64 容器、curl、shasum、tar 和 unzip。测试从 Linux amd64 官方归档中解出 [Tempo 2.8.1](https://github.com/grafana/tempo/releases/tag/v2.8.1)、[Loki 3.5.1](https://github.com/grafana/loki/releases/tag/v3.5.1)、[Prometheus 3.4.1](https://github.com/prometheus/prometheus/releases/tag/v3.4.1)。准备脚本固定并校验 SHA-256。离线时可预置三个归档到 `.local-grafana/`。

在 `aspnet-core/observability/` 执行以下命令。

~~~sh
sh prepare-grafana.sh
DOTNET_PROCESSOR_COUNT=1 SIGNOZ_MOUNT_COLLECTOR=1 python3 -m unittest test_switch
~~~

[部署定义](grafana.yaml)复用 SigNoz 已用的 Linux 基础镜像，只读挂载官方二进制并替换入口进程。三个服务使用独立 tmpfs 存储、随机本机端口和新的 Compose 项目。仅验证三个存储的原生查询 API，未部署 Grafana UI。停机即丢弃数据。预留宿主下载和解压空间约 700 MiB，以及 SigNoz、IAM 数据库和缓存所需的磁盘及内存。

## 三轮操作

1. [发布工具](switch.py)按 Release 各发布一次 IAM 集成宿主和模拟 Agent。记录每个发布文件及业务、Framework、Agent 源码和项目引用的 SHA-256，并检查平台专属依赖。脚本打印并保留本次清单路径 `.local-switch-*/manifest.json`，仅含相对路径和摘要。每轮之前和之后按文件名与内容比对清单。IAM 测试在同一进程启动三个宿主，检查已脱敏的 OTLP 原始批次。回放时仅略过模板过滤后没有任何记录的日志批次，其余批次全部原样转发，并逐批检查响应。Agent 直接使用该端点。
2. [集成测试](test_switch.py)先发往独立 SigNoz 的 OTLP/HTTP 根地址。用响应关联 ID 找到入口日志，沿 TraceId 回查网关、两次会话、IAM、依赖错误及登出通知。按合成 Agent 的日志关联模型、工具和用量。
3. 更换目标时仅修改测试转发地址和 Agent 的外部连接设置。第二轮前在隔离测试项目暂停 Collector 与 SigNoz 容器，分别探测 OTLP HTTP、gRPC 和查询 API。确认三个入口均无法应答才重放，结束时再次确认阻断，异常时也解除暂停并等待三个入口恢复。第二轮[本机转发器](grafana.py)仅允许下表的三个目标，不读取原地址、不跟随重定向、不双写。每次重放使用新进程、随机服务后缀和独立毫秒时间窗。各轮检查相同的业务计数和父子语义，随机 ID 只用于各自窗口内关联。不安装通知渠道、正式告警或额外 SDK。
4. 关闭第二轮转发器，恢复原 OTLP 地址及认证配置并重启进程。重新登录 SigNoz，回查新请求的三类信号，再检查第二轮的服务名和时间窗未落入原平台，最后核对清单。回退不迁移历史记录、查询、账号和告警。实际切换应保留原连接配置，确认新平台稳定后再转移唯一负责正式通知的一端。

## 查询映射

| 信号 | SigNoz | Grafana 技术栈 |
|---|---|---|
| 日志 | 按服务和时间查询 v5 原始日志 | Loki `/otlp/v1/logs`，按 `service_name` 在 `/loki/api/v1/query_range` 查日志及结构化元数据 |
| 追踪 | 按本轮日志 TraceId 查询 v4 waterfall | Tempo `/v1/traces`，按同一 TraceId 查询 `/api/traces/{id}` |
| 指标 | v5 query_range 读取累计序列，直方图后缀为 `.bucket/.count/.sum` | Prometheus `/api/v1/otlp/v1/metrics`，按服务和范围向量取样。点号映射为下划线，计数器增加 `_total`，秒增加 `_seconds`，直方图使用 `_bucket/_count/_sum` |

每个进程从零开始，按序列取本轮最大累计值，按结果和桶边界合并，避免重复计算周期导出。IAM API 有三次成功读取审计、一次会话查询拒绝和一次依赖故障。以日志 `ElapsedMs / 1000` 独立计算每个秒桶和耗时总和。SigNoz 表格会舍入数值，耗时总和允许 0.6% 相对误差。所有计数和桶累计值精确比较。Agent 每轮三次决策、四次模型尝试、其中重试一次、两次工具调用。输入 360 Token 含缓存读 60，输出 90，另有一次用量未知。
