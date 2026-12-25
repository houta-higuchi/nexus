# 0108 根据参数识别 API 操作

## 变更背景

[工单 08](../../../../.scratch/iam-authorization/issues/08-operation-selector.md) 属于[已批准的 P2](0002-implementation.md)。同一入口中的移动和删除须独立授权。

## 变更内容与范围

在既有清单与执行链路接入路径、单值查询和有字节上限的 JSON 枚举。真实 WebGateway 预判，目标服务按实际请求复核，采用隔离示例验证。

## 不涉及范围

不切换生产 File，不扫描上传正文，不修改业务数据规则或连接共享数据库。

## 影响分析

网关和目标服务按同一公开定义匹配，未唯一识别或操作不一致时关闭执行。Nexus.Bff 增加对现有技术库 Nexus.HttpClients 的直接引用，网关和服务端共用 HTTP 操作识别。该技术库没有 ABP 模块，无需新增加载关系。沿用工单 31 的机器站点、角色授权、清单发布与决策协议，测试仅在隔离环境登记示例模块。按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)验证 T04 网关实际命中与直连、T02 发布失败保留生效版本、T21 构建及架构检查。

## 最终实施结果

已实施并通过专项验证。基线为 `66ceca1`。在 `aspnet-core` 设置 `DOTNET_PROCESSOR_COUNT=2`，清除 `Audit__RetentionDays`。T04 使用 [OperationSelectorTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/OperationSelectorTests.cs) 在隔离 PostgreSQL、Redis、AuthServer、IAM API、WebGateway 及目标 TestServer 上执行。

- 路径判别。首次请求移动返回 404。接入共享匹配后，按 `--filter FullyQualifiedName~OperationSelectorTests` 验证 1/1 通过。Reader 在移动和删除两项中只获移动功能，删除 403，业务端仅收到移动。
- 查询与复核。合法的 query 首次返回 400。接入单值判断与操作头一致性检查后，专项 Query_ 1/1 通过。重复、缺失和未知值均返回 400，网关剥除外部操作声明。直连删除以及误传 Delete 操作头的移动均返回 403。测试装配使用显式 Delegate，避免 ASP0016 所示的响应值丢失。
- JSON。首次合法的 32 字节移动返回 400。按候选入口的声明限制读取，保留正文并在后端再次验证，专项 Json_ 1/1 通过。含重复字段、无效结构、未知枚举或超限的请求被拒。后端成功读取允许的完整 JSON。
- 路由分流。专项 Methods_ 1/1 通过。同一地址的 GET 与 POST、固定段与 UUID、暂停和重试独立授权。客户端先写 16 KiB，确认目标已读到数据才继续发送余下 1 MiB。无需等待完整上传。
- T02 发布保护。已有工单 02 的校验覆盖重叠与缺少上限，无需重复修改 IAM 发布逻辑。升级把 Delete 的 JSON 枚举改为 Move 时返回 409，移除 maxBytes 返回 400，仍使用 r1 完成移动且拒绝删除。
- T21 使用 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-restore -m:1` 构建通过，包含 Nexus.HttpClients、Nexus.Bff、WebGateway 和 IAM 宿主。已有 PositionApiTests.cs 第 67 行 CS8604。按 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1` 筛选 OperationSelectorTests、IntegrationTests.Architecture、GatewayAuthorizationTests 和 Gateway_and_target_verify_the_machine_again，14/14 通过。未执行全量回归，无前端改动。
- 快进同步集成分支 `963fbc2` 后，`dotnet test test/Nexus.Architecture.Tests --no-restore -m:1` 通过 159/159。重新构建 IAM 集成工程，按 OperationSelectorTests 和 IntegrationTests.Architecture 复测 10/10。增加部署不一致场景，网关按 Move 放行，后端将同一路由解析为同样已获权的 Retry，仍然拒绝且不执行。
- `dotnet test framework/test/Nexus.HttpClients.Tests --no-restore -m:1` 首轮 13/14。OutboundTests 第 166 行期望 cancelled、实际 timeout，涉及 30 ms 取消及 250 ms 超时。未修改相关代码或测试，使用同一产物 `--no-build -m:1` 复跑 14/14 通过。首次差异原因未确认。
- 检查变更文档的相对链接、目录及 `git diff --check`。未调整 File 生产配置。未新增业务模块依赖或变更批准范围。
