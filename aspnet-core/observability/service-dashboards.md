# 服务性能和运行时仪表盘

完成[隔离部署](README.md)后，在 `aspnet-core/observability` 执行 `python3 service_dashboards.py 8080`。端口按本机 SigNoz UI 调整，按提示输入管理员邮箱和密码。[脚本](service_dashboards.py)导入五个 v1 仪表盘，回读每张表的实际查询。相同版本可重复导入。遇到同名面板内容冲突时停止，先在平台将需保留的旧版改名。

## 从服务波动定位慢请求

在 Dashboards 搜索 `Nexus`，各视图使用相同的绝对时间窗。表格按环境和服务分行，IAM 和 File 网关分别按 `nexus-iam-gateway`、`nexus-file-gateway` 查找。

1. **总览**显示全站请求量、QPS 和技术错误率。按[入口结果](../framework/src/Nexus.AspNetCore/README.md#http-性能指标)区分拒绝、校验失败、限流和取消。只用 `error` 除以入口总数，另表查看出站失败与超时。
2. **服务性能**按方法和路由模板显示请求量、QPS、错误率和耗时分布。网关通配路由与下游 API 模板分开。业务流量与分位数排除 `static`、`probe`，全站总量和按实例回查保留这两类请求。均值和分位数单位为毫秒。先看样本数和 500 毫秒以内的数量，再缩短时间窗、检查各实例的结果与次数。
3. **依赖拓扑**列出同环境内直接相连的 HTTP 客户端和服务端，按下游服务端耗时和错误状态统计样本。最慢入口按环境、服务各取前 100 条。按日志中的 TraceId 和 SpanId 补充路由，日志缺失或没有模板时留空。复制 TraceId 到原生 Traces 查看瀑布图与逐跳时间线。只有保留且落在时间窗内的调用可见，采样或窗口截断会丢失部分边。全量读数取自前两张仪表盘。
4. **运行时**按同一实例对照最近采样时间、进程 CPU 比例、驻留内存和托管堆字节数、进程累计 GC 次数与线程池线程数。各项定义见[进程指标](../framework/src/Nexus.Observability/README.md#运行时和周期任务)。
5. **后台任务**按实例、[任务和结果](../framework/src/Nexus.BackgroundWorkers/README.md#任务监测)查看次数和平均耗时（秒）。最近执行时间取任务结束时记录的 Unix 秒，`observed_at` 为采集时刻。最近结果取同一实例、任务的最后一次结果指标，关闭追踪仍可见。

## 窗口和数据来源

查询针对 SigNoz v0.128.0 和 Nexus 的 .NET 累计导出。全量表使用 ClickHouse v4 指标表，窗口左闭右开。按指纹和时间去重，先算各实例相邻读数增量，值下降按重置处理。取每条活跃序列在保留期内、窗口开始前的最后一个读数作基线。无历史点时按新序列从零起算。长中断期间的新增量归入恢复时刻，超过保留期的旧基线无法恢复。窗口至少覆盖一次上报周期，不将 Delta 或其他同名异义指标写入同一工作区。

HTTP 分位数在确认 [秒制桶边界](http_metrics.py)及总数后，从合并的累计桶内线性插值。没有样本不显示，分位数落入无穷桶时留空。追踪表按 TraceId、SpanId 去重，慢请求入口包括没有路由模板的追踪，未参与全量分位数计算。

## 自动化验证

安装 .NET SDK 10、Docker 和平台所需工具后执行 `python3 -m unittest test_service_dashboards`。[测试](test_service_dashboards.py)创建独立工作区并重复导入，运行任务、两个不均匀负载副本及两站点的 .NET 测试，使用[回环转发](../framework/test/Nexus.Integration.TestBase/README.md)隔离服务名。再用 [IAM 重放](test_iam.py)检查拓扑和瀑布图。共执行 12 张表的回读查询。也可对已有隔离工作区调用 `ServiceDashboards.import_boards`，记录各轮起止 Unix 毫秒及服务后缀，分段调用 `verify_jobs`、`verify_http`、`verify_iam`。避免使用生产工作区。
