# PostgreSQL、Redis 和 AI 仪表盘

在[隔离部署](README.md)开通管理员后，从 `aspnet-core/observability` 执行 `python3 dependency_dashboards.py 8080`。输入本机 SigNoz 的管理员邮箱和密码，UI 端口可替换。脚本[导入三个 v1 仪表盘](dependency_dashboards.py)，从平台回读全部表格。相同标题和查询可重复执行，遇到同名定义冲突会停止。需要保留自定义面板或刷新单价时，先在平台将旧版改名，再次运行脚本。

## 读数

使用仪表盘全局时间窗，按服务区分。单位为秒，次数是整个窗口内的数量。

- **PostgreSQL**　从独立直方图读取命令次数和平均耗时，按操作、结果、错误类别分组。样本表按最长耗时降序，使用 [Npgsql 出口](../framework/src/Nexus.Observability/PostgreSql/README.md)确认安全的模板与指纹，无法安全保留时两列为空，只按操作与结果归类。采样样本数仅反映保留的调用。
- **Redis**　分别显示命令和连接的耗时、次数及结果。缓存表只取[票据读取指标](../framework/src/Nexus.Redis/README.md#命令和连接监测)，普通 GET 成功不计为命中。没有命中语义的服务在缓存表没有记录。
- **AI**　按 Agent、请求模型区分父子执行，累计分布的每行表示不超过该上界的执行次数，`+Inf` 是全部执行。模型尝试含重试，工具单独统计。首 Token 只统计实际返回首块的尝试。检索表显示阶段耗时与候选数。全量用量来自独立指标，输入已含缓存读，`unknown_attempts` 计缺失用量的尝试次数。
- **AI 成本**　按返回模型版本拆分。仅从追踪中对用量完整的模型尝试估算美元金额，按追踪和操作标识去除重发。计价为未缓存输入、缓存读、输出分别乘以对应的每百万 Token 单价，再除以一百万。缺少价格或全部用量未知显示 `unknown`，部分缺失显示已知部分金额和缺失次数。降采样会减少估算样本，零采样时无追踪成本行。仅支持[合成模型](../framework/test/Nexus.Agent.TestBase/README.md)的每百万 Token 规则与缓存扣减模式，读取导入时平台规则列表前 100 条，未匹配时保留未知。脚本不修改定价，保存的是导入时单价快照。

ClickHouse SQL 针对 SigNoz v0.128.0 的 v4 指标与 v3 追踪表。按独立序列和采集时间去重累计指标，再按实例算相邻增量，累计下降时按重置处理。取每条活跃序列在保留期内、窗口开始前的最后一个读数作基线。无历史点时按新序列从零起算。长中断期间的新增量归入恢复时刻，超过保留期的旧基线无法恢复。适用于当前 .NET 默认累计导出及隔离环境，同名服务需确保环境分开。不要对 Delta 指标套用该查询。

## 集成验证

`python3 -m unittest test_dependency_dashboards` 要求 .NET SDK 10、Docker 和独立平台启动条件。会创建临时项目、测试账号及合成模型单价。也可以在已准备的隔离工作区调用 [DependencyDashboards().verify(api, stack.http, dll)](test_dependency_dashboards.py)，使用 [test_agent.publish](test_agent.py) 的发布物。此方法会写入合成模型测试价格（若缺失），仅限测试工作区。分别执行慢 SQL、票据和故障用例，再回放带子执行、零采样及全部缺失用量的问答，重复导入并经平台 API 执行全部 13 个面板查询。

其他表格复用 [dashboards.py](dashboards.py) 的 `install(api, title, panels)`，其中 `panels` 为标题到 ClickHouse SQL 的映射。使用返回值调用 `query(api, dashboard, panel_title, start_ms, end_ms)`，时间为 Unix 毫秒，返回按字段顺序排列的行。读取端按 `$start_timestamp_ms` 和 `$end_timestamp_ms` 限制查询时间窗。
