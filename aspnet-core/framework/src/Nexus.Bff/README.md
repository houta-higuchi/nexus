# Nexus.Bff

ABP 模块入口为 [NexusBffModule](NexusBffModule.cs)，通过模块依赖加载 [Nexus.Redis](../Nexus.Redis/README.md)。登录上下文、票据与后通道登出在同一宿主通过 RedisConnection.GetAsync 异步取得共享连接。受保护请求即使没有票据，也先确认冷连接可用，保留故障时的 503 和 no-store。

这个类库为 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 提供浏览器登录、服务端票据管理和 API 转发能力。浏览器只保存当前站点的会话 Cookie，令牌由网关保管。要启动站点，请运行 WebGateway。

[LoginEvents](Authentication/LoginEvents.cs) 校验登录上下文，[TicketOptions](Authentication/TicketOptions.cs) 为会话 Cookie 配置票据存储。[SessionMiddleware](Middleware/SessionMiddleware.cs) 在受保护的请求上复核统一会话。

## 接入流程

1. 在 [网关入口](../../../gateways/src/Nexus.WebGateway/Program.cs) 中按站点调用 `AddBff` 注册认证服务。由宿主提供 Data Protection、YARP 转发器、可信 Host 和写操作防伪校验。
2. [BffAuthentication.cs](Authentication/BffAuthentication.cs) 配置 OIDC 授权码与 PKCE。浏览器访问 `/bff/login`，认证中心将授权结果送回本站 `/bff/callback`。
3. [TicketCache.cs](Authentication/TicketCache.cs) 用 Redis 保存加密票据并协调续期。[BffEndpoints.cs](Endpoints/BffEndpoints.cs) 处理当前用户、应用列表、活动上报、退出和已配置的 API 转发。受保护请求向 [AuthServer](../../../services/src/Nexus.AuthServer/README.md) 复核会话。
4. [BackchannelEndpoint.cs](Endpoints/BackchannelEndpoint.cs) 验证认证中心发来的登出令牌，按客户端和统一会话清理关联票据。

## 配置边界

宿主注入 `Issuer`、`ConnectionStrings__Redis` 和站点配置。以 IAM 为例，`IAM__Home` 是本站 HTTPS 根地址，`IAM__ClientId` 默认为 `iam-web`，`IAM__Secret` 仅在服务端提供。配置 `IAM__Api` 后才启用业务转发。启用 IAM 管理代理时，网关需注入 `IAM__GatewayCredential`，IAM API 需注入 `Authorization__Gateway__Sha256`，详见[管理入口授权](../../../../docs/iam/authorization/api-permission.md#iam-管理入口接入)。新应用的注册与路由配置见[第三应用接入指南](../../../../docs/iam/login/third-client.md)。

[网关授权中间件](Middleware/GatewayAuthorizationMiddleware.cs) 在当前站点的受信 IAM 目标下保留路由目录。已匹配的请求每次携带目录版本发起预判，不缓存准入结果。已缓存目录未命中、判别值无效或决策返回版本冲突时，重新读取一次目录并重新匹配。更新后仍冲突返回 503，未登记路径返回 404。带[操作选择器](../../../../docs/iam/authorization/api-permission.md#兼容入口的选择器)的路径按声明检查路径、查询或有字节上限的 JSON 枚举。

[个人会话](../../../../docs/ai/assistant/sso.md)和 [AI 管理目录](../../../../docs/ai/tool/design.md#phase-3-只读能力目录)在站点装配时指定已核准的目录修订。只接受无数据用途的用户决策，网关收到额外字段或非空计划时返回 503，停止转发。

File 用户站点只在 [Transfer 隔离批次](../../../../docs/iam/authorization/file-migration.md)支持[指定版本许可](../../../../docs/file/authorization/version-grants-review.md)。`/bff/user` 分别预判已启用的 `File.VersionGrant.List` 和 [`File.VersionGrant.Sources`](../../../../docs/file/authorization/whole-grants.md)，仅在 `permissions` 中返回获准的菜单提示。实际查询、授予、撤回和资格核验仍按请求逐次授权。网关不取得角色分配、文件范围或操作按钮提示。

独立的 File 机器站点为索引资格核验配置 `File__MachineAuthority` 和单独的 `File__GatewayCredential`。`File.Eligibility.Index` 要求 `File__Authorization__Revision` 与当前 File 路由目录一致。

进入上述中间件的用户和机器请求都会剥离客户端提供的主体证明、上游证明、委派证明和记录标识头。受控服务通过[单条记录委派](../../../../docs/iam/authorization/delegated-calls.md)独立取得证明，网关不发布此内部操作。

## 续期和隔离

各站点按客户端 ID 隔离键。登录上下文 `{client}:state:{id}` 保留 10 分钟。票据 `{client}:ticket:{id}` 用原有 Data Protection 用途和客户端 ID 保护，`{client}:session:{sid}` 保存会话的票据索引。票据和索引按票据剩余寿命设置 TTL。密钥环、客户端 ID 和 Redis 逻辑库保持一致时，同一站点的其他实例可读取既有票据。

访问令牌剩余时间不超过 30 秒时，用 `{ticketKey}:refresh` 取得 20 秒租约。仅持有者交换令牌，其他请求等待读取更新后的票据。写回前按原截止时间重算 TTL，在 Redis 事务中同时核对旧值和租约持有者。撤销、票据替换、过期或失去租约都不能被迟到的交换结果覆盖。Redis 访问失败时网关返回 503 和 no-store。

[Redis 监测](../Nexus.Redis/README.md#命令和连接监测)在本站票据读取正常结束后计数。最终返回可用票据为命中，未找到或已过期等返回空值的情况为未命中。其他站点的键、异常和取消不计入。竞争租约时多次 GET 只计一次票据读取。

## 验证

在 `aspnet-core/` 下执行。测试依赖和跨站浏览器回归见[集成测试说明](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。

```sh
dotnet build framework/src/Nexus.Bff/Nexus.Bff.csproj
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~GatewayTests|FullyQualifiedName~TicketRenewalTests'
```

[指定版本许可联测](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/VersionGrantTests.cs)使用隔离 IAM、File、WebGateway 和已登录的站点会话。先按 [File Admin](../../../../apps/file-admin/README.MD) 准备 Node 24、依赖和 Chrome，再在 `aspnet-core/` 下运行以下命令。回环转发器只在用例执行期间开放当前文件和版本的许可路由、用户资料与活动上报。

```sh
NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~VersionGrantTests'
```

[FileRead 索引操作](../../../../docs/file/authorization/index-machine.md)沿用独立机器站点和固定目录修订。只有预判成功且 plans 为空时转发，目标服务重新复核。
