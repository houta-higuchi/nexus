Status: ready-for-agent
Blocked by: 02

# 08 PostgreSQL 性能监测

## 交付内容

使用隔离 PostgreSQL，开发者可从调用链定位查询耗时、失败和慢查询，按安全的 SQL 模板及查询指纹归类。无法确认模板安全时仅保留最低限度的操作信息。

[规格](../spec.md)用户故事 5、10、26、28。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A06。

## 验收条件

- [x] Integration Test　覆盖实际 EF Core 查询、批量更新和原生 SQL。每次数据库命令只有一份对应操作和计数，避免 EF Core 与 Npgsql 重复采集。
- [x] Integration Test　注入可控慢查询和失败，能从追踪及独立指标定位操作耗时、结果和错误类别，原事务结果不变。
- [x] Unit Test　相同安全模板使用不同参数时指纹稳定，含不可可靠脱敏字面量的原生语句降级为逻辑库、操作类别、结果和耗时。
- [x] Integration Test　导出追踪、日志和指标均不含参数值、原始敏感 SQL、连接串或敏感异常内容，查询指纹不引入无界指标维度。

## Comments

### 2026-12-24 PostgreSQL 命令观测

基线 `167d5c6`，实施依据[变更记录 0004](../../../docs/framework/observability/changes/0004-implementation.md)。[字段与采集边界](../../../aspnet-core/framework/src/Nexus.Observability/PostgreSql/README.md)及[自动化测试](../../../aspnet-core/framework/test/Nexus.Observability.Tests/PostgreSql/)。生产库沿用原生 Activity 和 Meter。测试项目引用仓库现有的 ABP PostgreSQL 包，使用 EF Core 10.0.11、Npgsql 10.0.3 和隔离的 `postgres:16-alpine`。未改动业务模块、数据库结构或事务流程。

- Unit Test　8 个用例覆盖参数名和值变动、空白与大小写差异、字面量、注释和多语句降级。安全模板以占位符显示标识符，指纹保留表列差异。
- Integration Test　首次实测接收端无数据库 Span。接入 Npgsql 后，EF 查询、影响两行的 ExecuteUpdate 和原生命令共收到 3 个同父客户端 Span 和 3 次计数。另一个用例在事务内写入、执行 1.05 秒 pg_sleep、触发 22P02，保留原异常和回滚结果。两个同进程宿主按执行上下文隔离，零采样宿主仍记录核对回滚的命令。核对耗时直方图和错误类别，扫描 OTLP 三类原始报文，参数、连接串及敏感 SQL 与异常标记均未出现。
- Build Verification　.NET SDK 10.0.107，在 `aspnet-core/` 设置 `DOTNET_PROCESSOR_COUNT=2`，首次还原使用 `-p:NuGetAudit=false`，未执行外部包审计。执行 `dotnet test framework/test/Nexus.Observability.Tests -m:1 --no-restore` 构建组件及测试，组件回归通过 30/30。已核对相对链接与 `git diff --cached --check`。本单仅验证应用 OTLP 出口，平台回查由后续工单覆盖。
