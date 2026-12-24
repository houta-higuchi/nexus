Status: ready-for-agent
Blocked by: None

# 01 接入 Framework 配置源与 IAM API 启动入口

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)的引导参数与优先级约定，新增独立 Framework 项目，更新解决方案、IAM API 宿主、相关 README 和受控端点测试。保留宿主显式测试配置注入，首次消费配置和装配 ABP 前完成加载。说明无密钥接入、验证和回退。

## 不涉及范围

不改业务规则、其他宿主、测试工程依赖、真实 Nacos 夹具或架构检查。

## 验收条件

- [x] Integration Test A2 关闭及省略开关时启动成功、请求数为零，验证默认保留 90 天。
- [x] Integration Test A4 逐项撤销覆盖并重启，依次得到 28、21、14、7、30，缺键不影响其余远程值。
- [x] Integration Test A5 覆盖参数缺失、认证与权限、总超时、取消、远程错误、空或非法正文、重复键、远程引导节。验证失败时不启动且日志和异常无敏感标记。
- [x] Integration Test A6 远程从 7 改为 14 并断开后，原实例继续读到 7，恢复重启后读到 14。
- [x] Build Verification 构建解决方案，整合后复验宿主、授权与审计回归。

## Comments

- 基于集成分支 `bc48101` 开工。A4 先在原宿主复现远程键缺失，接入后 5 次创建宿主分别读到 28、21、14、7、30。A5 先复现 17 个鉴权、响应、正文错误场景，再复现 11 个引导参数错误和总超时。运行账户的令牌仅进入请求头。引导配置使用 HTTPS，回环 HTTP 只供测试。
- 合入工单 02 的共享审计断言 `5152313`，从当前 IAM API 宿主的作用域验证审计清理。在 `aspnet-core/` 运行 `dotnet restore Nexus.slnx`、`dotnet build Nexus.slnx --no-restore -m:1`，构建通过，0 警告、0 错误。组件与宿主 README 共 17 处相对链接均有效。
- 合入工单 03 后再次构建通过。运行 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~NacosStartupTests|FullyQualifiedName~IntegrationTests.Architecture'`，118 项全部通过，0 失败、0 跳过。受控端点验证 A2、A4、A5、A6。真实服务验证见[工单 02](02-integration.md)。
- 工单分支使用同一测试命令并将筛选条件换为 `FullyQualifiedName~NacosStartupTests|FullyQualifiedName~IntegrationTests.Architecture.ArchitectureTests|FullyQualifiedName~AuditTests|FullyQualifiedName~AuthorizationTests`，45 项通过、0 失败，默认跳过 1 项浏览器审计场景。整合全部工单后的回归由集成分支记录。
- 集成提交 `2641b5f` 在[审查修正](../../../docs/framework/configuration-center/changes/0003-review.md)后复验。受控端点 37 项、架构 89 项和授权 1 项全部通过。非浏览器审计 3 项中 2 项通过，`Security_events_survive_revocation_until_configured_expiry` 在最后一次查询返回 HTTP 503。浏览器审计尚未完成。后续 `3e264d8` 构建、发布通过，Docker 无响应阻塞复验，最后一项保持未勾选。分轮结果和恢复命令见[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)。
- 2026-12-24 [主线合并验证](../../../docs/framework/configuration-center/changes/0004-main.md)通过。宿主构建和发布成功，37 项启动测试通过，授权、审计及浏览器回归均已通过。
