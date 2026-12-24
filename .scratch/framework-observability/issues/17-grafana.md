Status: ready-for-agent
Blocked by: 06, 12, 13

# 17 Grafana 后端替换与回退验证

## 交付内容

使用同一份已发布的 .NET 宿主与模拟 Agent，运行 SigNoz、隔离 Grafana 技术栈、回退 SigNoz 三轮验证。仅切换采集路由或外部连接设置，保留跨端查询映射和回退说明。

[规格](../spec.md)用户故事 20、23、24、28、39、40、43、45、46、47、48。对应[验收标准](../../../docs/framework/observability/acceptance.md) R09。

## 验收条件

- [x] Build Verification　只构建发布一次，记录镜像或发布文件摘要。切换和回退前后逐一比对，未重编译、替换程序集或安装厂商 SDK。
- [x] Static Analysis　核对业务源码、包引用、埋点和 Framework 导出代码无切换差异，专属查询与字段映射仅在部署及测试适配层出现。
- [x] Integration Test　在独立时间窗重放相同 IAM 与 AI 合成负载。第二轮阻断原后端，分别回查 Tempo、Loki 及指标存储，验证父子关系、日志关联、错误、计数、直方图和单位一致。
- [x] Integration Test　核对循环次数、模型尝试、工具和用量，随机标识仅在本轮内部对应。两端无敏感标记，回退后原平台可查到新请求，切换验证期间不重复发送正式告警。

## Comments

### 2026-12-24 · R09 同一发布物切换与回退

- 按[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)增加[切换验证](../../../aspnet-core/observability/test_switch.py)和[部署及回退说明](../../../aspnet-core/observability/switch.md)。采用 12 的隔离 SigNoz v0.128.0、挂载 Collector v0.144.5，沿用[发行物说明](../../../aspnet-core/observability/README.md)。因 Docker 虚拟盘空间有限，第二套存储只读挂载已校验的 Linux amd64 官方二进制 Tempo 2.8.1、Loki 3.5.1、Prometheus 3.4.1，在独立项目使用临时内存文件系统。未运行 Grafana UI。
- Build Verification　以 `88210d2` 为起点，在 `aspnet-core/observability/` 以 .NET SDK 10.0.107、`NuGetAudit=false DOTNET_PROCESSOR_COUNT=1` 调用 [publish](../../../aspnet-core/observability/switch.py)，IAM 集成宿主与模拟 Agent 各执行一次 Release 发布，未执行外部依赖审计。IAM 807 个文件、Agent 17 个文件及 275 个源码和配置文件逐一计算 SHA-256。清单包含相对路径与摘要，三轮前后逐项比对均一致，未重编译、替换程序集或安装厂商 SDK。
- Static Analysis　首版扫描误包含架构测试中的厂商拒绝样例，纠正范围后直接使用原发布文件生成清单。C#、项目文件、构建配置及应用配置未发现厂商标记，OTLP 导出、埋点和引用均无切换差异。查询与映射仅在部署测试目录。通过 Python 语法、Shell 语法、Compose 配置、相对链接和差异空白检查。

| 关键文件 | SHA-256 |
|---|---|
| manifest.json | `496c34e0e2bb26ce111d58e297bde48b5f16acb5331087a2f7626216dd2dcf4c` |
| Nexus.WebGateway.dll | `cf94179ec67d10bd23f9bcb1a508eb135a65c1f37880e885e78e6d9da3f61e90` |
| Nexus.AuthServer.dll | `2cd6b3ebe38c5dcbbfd961ae55b01a88236fc306ef4dc127f97c7781909a44d6` |
| Nexus.Iam.HttpApi.Host.dll | `98427ad52b2cd48f36df12f104d781e1380d5288d74a54ffe579da43ac3e6296` |
| Nexus.Iam.IntegrationTests.dll | `63ecdb4f42c4f91467600f5a52240beea49a9559198d07e95bb27ccd82f09969` |
| Nexus.Agent.TestBase.dll | `a2e41021e7a319e451f78f5f338434fcb9a3202a86816849659c92fbf4ef5a39` |
| Nexus.Observability.dll | `2bb0ecd42f0d2a8350f8422aa17ad05dce651be23d51dd88e978f29749d4b0ec` |

Integration Test 分段复用已就绪平台，执行三次 `run_round`、`compare`、`check_isolation` 和最后的 `verify`。未重复执行整体创建与销毁 SigNoz 的入口。每轮以独立 PostgreSQL 16 Alpine、Redis 7 Alpine 重放 IAM 测试一次，xUnit 1/1 通过，无跳过。再运行一次 GenAI v0.1.0 合成负载 normal。查询等待上限 120 秒，使用各轮的独立毫秒时间窗。

| 路由 | 服务后缀 | 开始 ms | 结束 ms |
|---|---|---:|---:|
| SigNoz | `-958ad3475e` | 1798112841360 | 1798112897915 |
| Tempo、Loki、Prometheus | `-6b96f0f7c1` | 1798112925876 | 1798112991822 |
| 恢复 SigNoz | `-2fbad53c46` | 1798113065980 | 1798113152944 |

- 两端和回退轮从入口日志查到本轮追踪，200、403、503 和登出 204 的 Span 数依次为 55、50、26、19，日志为 4、4、4、1 条。核对父子关系、实例身份、认证、错误及脱敏。IAM API 成功、拒绝、失败的增量分别为 3、1、1。用每条日志的毫秒值重算各秒桶，计数精确一致。SigNoz 表格会舍入耗时总和，例如首轮成功总和 1.132464 秒显示为 1.132 秒，改用 0.6% 相对容差后重新回查。
- Agent 每轮 16 个 Span、1 条日志。决策 3 轮，模型尝试 4 次，含一次重试，工具调用 2 次。输入 360 Token 含缓存读 60，输出 90，用量未知 1 次。跨端核对循环直方图、追踪内模型用量和指标。查到的追踪、日志和指标中无敏感标记。
- 第二轮在转发器仅开放三个目标，未停用共享 SigNoz。回退后查验原平台没有第二轮服务的追踪、日志及目标指标，原平台可查新请求。未配置正式通知或双写。

### 2026-12-24 · 最终复验

复核时已在第二轮前后实际阻断原入口并检查 OTLP HTTP、gRPC 和查询 API，恢复后检查新请求及隔离时间窗。版本、窗口和限制见[复核记录 0005](../../../docs/framework/observability/changes/0005-review.md)。
