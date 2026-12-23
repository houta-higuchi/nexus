# 0015 Redis 连接与 BFF 接入

## 背景与基线

[工单 14](../../../../.scratch/dotnet-framework/issues/14-redis.md) 从 03、04 合并复验版本 `bd1d82d` 建树，已核对结构收口 `b067117`、main `ac45f34` 及前置验收。WebGateway 按站点启用 BFF，原先在 AddBff 内直接创建单例 IConnectionMultiplexer。Redis 连接失败时网关返回 503 和 no-store。

## 内容与范围

提取连接的按需注册、配置校验、超时与重连策略、观测和可选健康检查。由 BFF 消费共享连接，保留客户端隔离的加密票据、会话索引、TTL、20 秒刷新租约以及旧票据和租约持有者的联合条件。用真实 Redis、网关 HTTP、公开 ITicketStore 和隔离宿主验收。

## 不涉及范围

不改 HTTP 契约、票据或持久化格式、Key、认证与授权协议。不提供通用缓存或锁，不用本地会话降级，不让其他宿主依赖 Redis。

## 影响分析

新增 Nexus.Redis、Nexus.Redis.Tests，使用既有 StackExchange.Redis、ABP Core、.NET 共享框架、xUnit 和集成测试基座。Nexus.Bff 增加项目引用与模块依赖，WebGateway 通过它加载，保持单一注册。无需新包版本或迁移。

## 最终实施结果

NexusRedisModule 使用 ConnectionStrings:Redis，在启动时按启用范围验证选项，在首次解析时创建共享连接。保留驱动超时、数据库与重连配置。连接事件仅记录失败类别和恢复状态。Nexus:Redis:HealthCheckEnabled 默认关闭，显式启用时使用同一连接执行 PING，由宿主决定是否映射端点。

NexusBffModule 通过 DependsOn 加载模块，移除 AddBff 的旧注册。TicketCache、登录上下文和登出逻辑使用原有构造函数，无需修改 Program.cs、Key 或持久化逻辑。Nexus.Redis.Tests 使用已有的 Volo.Abp.AspNetCore 和 TestHost 装配测试宿主，生产项目使用 Volo.Abp.Core。未增加包版本或引入额外的业务依赖。

独立测试 8 项、通用架构 115 项、IAM 架构 4 项、真实网关和票据测试 9 项通过，解决方案构建与网关 Release 发布成功。真实 Redis 配合可暂停的令牌 HTTP 测试端点验证并发写回条件。额外验证无效连接配置、索引和票据 TTL、刷新期间替换票据。测试暴露出读取选项过早导致启动失败时无法正常关闭的问题，改为按配置注册健康检查后已复验。完整命令、结果和目录见[工单记录](../../../../.scratch/dotnet-framework/issues/14-redis.md#comments)。

同步 05 和 11 后的合并提交 `7dd2e92` 已通过还原、28 项目构建、121 项通用架构和 8 项 Redis 复验。同位置增加的解决方案和文档条目均已保留，未出现生产代码冲突。
