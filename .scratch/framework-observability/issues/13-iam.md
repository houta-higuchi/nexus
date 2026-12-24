Status: ready-for-agent
Blocked by: 01, 04, 05, 07, 08, 09

# 13 IAM 全链路集成验收

## 交付内容

复用真实网关登录和 IAM 关联测试。支持人员可凭响应关联 ID 在 SigNoz 找到已保留请求，区分两次会话校验、代理转发、应用服务、数据库与缓存耗时。为后端切换保留可重复的请求集。

[规格](../spec.md)用户故事 2、5、6、7、8、9、10、11、15、16、18、27、28、45。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A04、A06。

## 验收条件

- [x] Integration Test　登录后发起允许和拒绝的管理请求，从唯一响应关联 ID 找入口日志，再按 TraceId 回查实际经过的网关、认证中心和 IAM API 操作，断言父子关系及实例身份。
- [x] Integration Test　核对两处会话校验和成功路径中的应用服务、SQL 与缓存操作。拒绝路径不虚构未执行步骤，403 审计仍按原有授权及可信关联规则可查。
- [x] Integration Test　触发受控依赖失败和登出通知异常，能区分入口结果、依赖结果与脱敏异常日志。平台按超时限值回查，数据未到达时测试失败。
- [x] Integration Test　外部伪造标识不能覆盖内部信任策略，真实平台与导出边界均无令牌、票据、查询串、数据库参数和缓存敏感标记。

## Comments

### 2026-12-24 · IAM 真实链路回查

- 按[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)扩展[网关关联测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs)。[发布和重放入口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#iam-平台回查)在同一进程启动三个被监测的宿主。沿用 Kestrel 网关下游双向 TLS 及 TestServer 认证中心，模拟会话路径证书、Issuer 发送异常与回调 503。未改业务、授权、审计和宿主代码。
- Build Verification　.NET SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=1`，还原时使用 `-p:NuGetAudit=false`，未执行外部依赖审计。在 `aspnet-core/` 执行 `dotnet publish modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1 -c Release -o <隔离发布目录>`。测试程序集 SHA-256 为 `7cad0f44547188981e1a856886fa173fb91ed2834aaf778bf83af16fe1e93bc5`。并发构建期间初次基线重放在 360 秒超时。后续使用独立时段，宿主和测试进程总时限为 600 秒。
- Integration Test　复用 12 的隔离 SigNoz v0.128.0、挂载的 Collector v0.144.5，业务端独立 PostgreSQL 16 Alpine、Redis 7 Alpine。分段调用[平台测试](../../../aspnet-core/observability/test_iam.py)的 replay 和 verify_results，未重复执行创建及销毁平台的入口。最初按尚未建立索引的 CorrelationId 查询样本时收到 HTTP 400，改为按服务和时间取回日志再精确匹配响应 ID。按日志 TraceId 回查瀑布图，单类查询等待上限 120 秒。
- 业务端 xUnit 1/1 通过，无跳过。平台窗口 1798111866947～1798112052218 ms，服务后缀 `-69f57d9527`。三种服务各一个不同实例。200、403、503、204 分别查到 55、50、26、19 个唯一 Span，日志分别为 4、4、4、1 条。200 和 403 各经过两次认证中心会话校验及网关票据 GET。成功路径有两层审计应用服务和 SELECT。拒绝路径有审计 INSERT，未进入会话列表应用服务。依赖异常时 IAM API 仅有入口和失败客户端，Error 日志与入口同 Span，保留 Unavailable、HttpRequestException 和安全堆栈。登出通知 503、入口 204。未发现伪造上下文覆盖、凭据或敏感标记。平台按本轮实际样本查到 279 组指标标签。
- 加强拒绝和故障路径的断言后，保持原发布物和响应不变，再读至 1798112115737 ms。四条追踪和日志数量一致，平台指标标签增至 915 组，扫描仍无敏感标记。指标扫描覆盖时间窗内所有同名服务样本，不把标签组数当作业务请求数。通过 Python 语法、相对链接和差异空白检查。
