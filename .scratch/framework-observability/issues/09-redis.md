Status: ready-for-agent
Blocked by: 02

# 09 Redis 性能监测

## 交付内容

使用隔离 Redis，开发者能从票据缓存等实际操作定位单条命令延迟和连接问题。仅在缓存组件能判定业务命中语义时提供命中统计。

[规格](../spec.md)用户故事 5、11、26、28。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A06。

## 验收条件

- [x] Integration Test　验证真实读写、过期和删除命令的类型、耗时、结果和父操作。无重复命令统计，未启用 Redis 的宿主不因监测提前连接。
- [x] Integration Test　对已知的命中与未命中样本核对计数，普通命令成功不推算成缓存命中。连接失败和命令超时分别可查，恢复后能观察新操作。
- [x] Integration Test　使用带标记的键、票据和内容，三类遥测不含完整命令参数、缓存键值或凭据。缓存有效期和业务失败行为不变。

## Comments

### 2026-12-24 Redis 命令与票据读取

基线 `3886aef`，实施依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)。[采集与计数口径](../../../aspnet-core/framework/src/Nexus.Redis/README.md#命令和连接监测)。StackExchange.Redis 3.2.1 自带的命令分析接口未提供执行结果，改在共享连接的数据库接口观察平台使用的命令。首轮整组回归发现宿主关闭时延后回调会漏掉末条命令，改为原任务完成时先记录再交还结果。无需额外连接、轮询和生产项目依赖。测试项目引用 Nexus.Bff 验证实际票据存储。

- Integration Test　通过[回环 OTLP 测试](../../../aspnet-core/framework/test/Nexus.Redis.Tests/Connections/RedisTelemetryTests.cs)验证应用出口。首次收到父操作但缺少命令，接入后四条读写、过期和删除命令分别产生一个同父 Span 和一次直方图观测。无 Redis 的宿主可在启用监测时正常启动。加载 Redis 的宿主在首次调用前通过 CLIENT LIST 核实没有业务连接。两个宿主分别发出 1 次与 2 次 PING，后者关闭 Redis 追踪，仍分别收到对应次数的指标。
- Integration Test　首次没有票据读取指标。实现后，票据存入、读取、删除、再读取及普通键操作合计 9 条命令，命中和未命中各一次，5 分钟的票据剩余 TTL 在 240 至 300 秒之间。临时启用密码使首次连接失败，恢复后用 CLIENT PAUSE 触发 1 秒的命令超时。对字符串执行 SMEMBERS 触发服务端错误，后续 GET 正常。三类异常保留原有类型，结果分为 connection_error、timeout 和 failure。扫描三种 OTLP 原始报文，未发现标记键、值、票据键、令牌和凭据。
- Build Verification　.NET SDK 10.0.107，隔离 `redis:7-alpine` 为 Redis 7.4.9，测试指标周期 1 秒。在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=1`，首次还原使用 `-p:NuGetAudit=false`，未执行外部包审计。`dotnet test framework/test/Nexus.Redis.Tests -m:1 --no-restore` 构建并通过 14/14。已核对相对链接和 `git diff --cached --check`。平台查询与真实登录链路留给后续集成工单。
- Integration Test　合入 `bb0b580` 后保留 PostgreSQL 与 Redis 两项注册，按 `FullyQualifiedName~RedisTelemetryTests` 复测通过 4/4。详细日志提示票据测试宿主缺少 NexusBffModule 模块依赖，补充独立票据测试模块并按 `FullyQualifiedName~Only_ticket` 复测通过 1/1，装配警告消失。

### 2026-12-24 集成回归修复

基线 `07bba91`。按变更记录 0004 复核测试装配。测试项目直接引用 Nexus.Bff，原先仅在嵌套的 TicketModule 声明依赖，项目根模块声明与引用不一致。将 NexusBffModule 依赖移到 NexusRedisTestsModule 并删除重复的 TicketModule。仍仅在票据用例调用 AddBff 配置认证。生产代码、项目引用、架构规则与用例断言均未变动。

在 `aspnet-core/` 使用 .NET SDK 10.0.107，设置 `DOTNET_PROCESSOR_COUNT=1`。两项目分别用 `dotnet restore <项目> -m:1 -p:NuGetAudit=false` 还原，未执行外部包审计。

- Static Analysis　修复前执行 `dotnet test test/Nexus.Architecture.Tests -m:1 --no-restore --filter FullyQualifiedName~Layer_references_and_module_dependencies_match`，失败指向 Nexus.Redis.Tests.csproj。修复后以同一架构测试程序集重新检查源码，`dotnet test test/Nexus.Architecture.Tests -m:1 --no-build --no-restore` 通过 149/149。
- Build Verification 与 Integration Test　`dotnet test framework/test/Nexus.Redis.Tests -m:1 --no-restore --logger "console;verbosity=detailed"` 构建并通过 14/14，包括隔离 Redis 票据命中、过期时间和敏感数据检查。详细日志未见缺少 NexusBffModule 依赖的警告。
