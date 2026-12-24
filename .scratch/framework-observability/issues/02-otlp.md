Status: ready-for-agent
Blocked by: None

# 02 Nexus.Observability 首次接入

## 交付内容

普通 Web 宿主启用监测后，一次请求在隔离 OTLP 接收端留下可关联的追踪、日志和指标。提供通用注册和原生诊断源接入示例，供其他工单复用。远程导出默认关闭。

[规格](../spec.md)用户故事 17、18、19、20、21、22、26、28、45、46。对应[验收标准](../../../docs/framework/observability/acceptance.md) A01、A02、A06。

## 验收条件

- [x] Unit Test　验证开关、采样比例、日志等级、指标周期及配置覆盖顺序。启用且配置非法时仅提示键名，重启后按新快照生效。
- [x] Integration Test　普通和特殊管道均可装配一次，Worker 或控制台可选注册。不配置时无远程连接且保留控制台日志，不强制启用 Nacos。
- [x] Integration Test　隔离接收端能读到原生自定义操作、计数和结构化日志，含正确命名空间、服务、版本、环境和实例标识。关闭任一信号不影响其他信号。
- [x] Integration Test　检查出站三类信号的名称、属性、事件及正文，白名单外的测试秘密和高基数指标标签未被导出。
- [x] Static Analysis　架构检查拒绝 Framework 反向引用、循环依赖及业务模块直接依赖采集包或厂商 SDK。用负例证明检查生效。
- [x] Build Verification　还原并构建解决方案，发布受影响的 Web 宿主。

## Comments

### 2026-12-24 首次接入

基线 `d4fa2c7`，实施依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)。使用 .NET SDK 10.0.107，OpenTelemetry 1.22.0。交付[注册和原生示例](../../../aspnet-core/framework/src/Nexus.Observability/README.md)及[隔离接收端](../../../aspnet-core/framework/test/Nexus.Integration.TestBase/README.md#otlp-接收端)。普通与特殊 Web 宿主共同注册一次，独立 Generic Host 选择加入。测试从 `aspnet-core/` 运行，设置 `DOTNET_PROCESSOR_COUNT=2` 和 `-m:1` 限制并发。

- Unit Test、Integration Test　`dotnet test framework/test/Nexus.Observability.Tests --no-build` 通过 20/20。测试使用回环动态端口，指标周期 1 秒，接收等待上限 15 秒。分别验证 gRPC 与 HTTP/Protobuf，100 个不同用户标签合成一个计数为 100 的序列。原始请求中没有注入的秘密标记。首轮 HTTP 测试识别了同步发送绕过过滤的问题，修复后两种协议均通过。覆盖启动快照、禁用、独立开关、零采样和日志等级。Nacos 层按现有配置链插入内存快照，未启动真实 Nacos。
- Integration Test　`dotnet test framework/test/Nexus.AspNetCore.Tests --no-restore` 通过 14/14。普通和特殊测试宿主共享诊断源并发请求，接收端按服务分别得到 1 与 2 的计数，追踪和日志各一条。实际登录、网关转发、数据库与平台回查由后续工单验收。
- Build Verification　`dotnet restore Nexus.slnx -p:NuGetAudit=false` 及 `dotnet build Nexus.slnx --no-restore` 通过，47 个项目、0 警告、0 错误。还原未执行外部 NuGet 漏洞审计。用同一构建产物执行 `dotnet publish <项目> -c Debug --no-build`，Nexus.WebGateway、Nexus.AuthServer 和 Nexus.Iam.HttpApi.Host 均发布成功，三个发布目录均含 Nexus.Observability.dll。
- Static Analysis　原依赖规则未拦截的 6 个负例先失败，补齐循环及包、程序集边界后，`dotnet test test/Nexus.Architecture.Tests --no-restore -p:BuildProjectReferences=false` 通过 149/149。原有反向项目引用限制继续有效。检查了变更文档相对链接与 `git diff --check`。
