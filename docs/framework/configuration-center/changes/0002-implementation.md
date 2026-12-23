# 0002 Framework 配置中心接入实施

## 变更背景

[规格编制记录](0001-spec.md)仅发布了规格。本次根据用户实施[配置中心接入规格](../../../../.scratch/framework-configuration-center/spec.md)的指令，采用其中首版建议，面向 IAM API 验证启动配置与既有审计清理行为。本记录不代替独立人工评审，也不表示已有额外的评审结论。

## 变更内容

- Framework 封装 Nacos 3.x Client OpenAPI 的登录和单文档读取。IAM API 在首次消费配置和 ABP 装配前异步加载一次，保留 `IamHost.CreateAsync` 显式注入。默认关闭，启用时完整验证后按键合并，失败终止启动。
- 本地 `Nacos` 节使用 `Enabled`、`ServerUrl`（含 `/nacos` 上下文）、`NamespaceId`、`Group`、`DataId`、`Username`、`Password` 和 `TimeoutSeconds`（默认共用 10 秒）。使用 HTTPS，仅回环测试允许 HTTP。令牌仅进请求头。配置按显式测试覆盖、命令行、环境变量、远程、本地文件、默认值递减。
- 在隔离环境验证启动、真实鉴权、审计清理、依赖与浏览器边界。补充部署、验证和回退说明。

## 变更范围

本次为 Framework 单项功能变更，按共同配置约定并行实施，合入后复验全部验收条件。

| 工单 | 范围 | 规格验收 |
| --- | --- | --- |
| [01 启动接入](../../../../.scratch/framework-configuration-center/issues/01-startup.md) | .NET 解决方案、Framework 项目、IAM API 宿主、受控端点测试及项目说明 | A2、A4、A5、A6 |
| [02 真实服务集成](../../../../.scratch/framework-configuration-center/issues/02-integration.md) | IAM 集成测试、容器装配、测试说明 | A1、A3、A6 |
| [03 边界与部署](../../../../.scratch/framework-configuration-center/issues/03-boundaries.md) | 架构检查、浏览器产物检查、部署文档与验证脚本 | A7、A8 |

## 不涉及范围

不改变审计规则、数据库、业务模块、公开 API、前端运行逻辑或其他宿主。不提供配置转发、发布、热更新、离线缓存、服务发现、多文档或多平台适配。不迁移既有凭据，不部署生产集群，不实现其他语言客户端，不改写 ADR。

## 影响分析

IAM API 宿主新增对独立技术项目 `Nexus.Configuration.Nacos` 的直接依赖，Framework 不引用 IAM。启用后启动依赖远程服务可用性，运行时读取不依赖网络。保留期缩短会导致过期审计被删除，回退配置无法恢复已删除的数据。部署须隔离只读身份与发布身份，保护凭据、日志和浏览器产物。真实服务测试通过 Testcontainers 额外依赖固定版本的 Nacos 镜像和 Docker，隔离于生产环境。

## 最终实施结果

**`BLOCKED`**。启动接入、部署说明和测试已合入功能集成分支。真实 Nacos 整轮复验与[后端完整回归](../../../../aspnet-core/docs/testing.md)尚未通过，不能据此标记交付完成。

### 实施与偏差

- [Framework 组件](../../../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)封装登录、单文档校验和按键合并。[IAM API](../../../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/README.md)保留显式注入，在首次消费配置和 ABP 装配前调用。配置来源、只读身份、重启和回退见[部署说明](../deployment.md)。
- [审查修正](0003-review.md)记录回环请求绕过代理、审计配置转换异常脱敏、通用读取路由检查和夹具调整。审计业务规则与默认值不变。静态检查覆盖已识别的路由和源码模式，动态路由及跨方法数据流仍需结合代码审查。
- 使用已有 Testcontainers 依赖，固定 `nacos/nacos-server:v3.2.4`、`postgres:16-alpine`。真实服务发布和删除存在可见性延迟，夹具先等客户端确认。因 Derby 首次建表、就绪探测和 PostgreSQL 清理超时，测试改用临时内存盘、独立等待时限和优雅停机。未放宽宿主默认 10 秒的登录与读取总时限。
- 因主机负载和 Docker 超时，将原定的整轮回归拆成串行分组并保存 TRX。下面的各轮有重叠，不能跨轮相加。

### 验收证据

| 验收 | 结果 | 依据 |
| --- | --- | --- |
| A1、A3、A6 真实服务 | `BLOCKED` | [工单 02](../../../../.scratch/framework-configuration-center/issues/02-integration.md)在启用鉴权的 Nacos 上验证键、配置节、Options、同宿主 6/8 天清理边界、资源隔离、删除后失败、断网与重启。三项断言均通过，但 PostgreSQL 清理返回 HTTP 500，该轮命令退出码为 1。修改清理后再跑三项，均在 Ryuk 容器创建阶段失败，未进入业务断言。 |
| A2、A4、A5、A6 受控端点 | 通过 | `2641b5f` 的 37 项 `NacosStartupTests` 通过。覆盖禁用零请求与 90 天规则、28/21/14/7/30 的覆盖顺序、超时和取消、非法文档、敏感信息保护、启动快照与重启。 |
| A7 | 通过 | `2641b5f` 的 89 项架构检查通过，含 IAM API 描述。此后仅调整真实服务测试和说明，`3e264d8` 复查 88 项无需容器的架构检查，全部通过。另核对前端依赖、环境变量及示例。 |
| A8 | 通过 | `3e264d8` 构建为 0 警告、0 错误，IAM API Debug 发布通过，已比对发布组件。[工单 03](../../../../.scratch/framework-configuration-center/issues/03-boundaries.md)注入测试标记构建，产物中未检出标记。集成树复查 IAM Admin 258、File Admin 228、SSO 5 个文件均通过。 |

### 回归记录

| 提交与轮次 | 结果 |
| --- | --- |
| `1ed2b2d` 含浏览器第一次 | 会话中断，日志记录 6 项通过，未生成完整 TRX。 |
| `1ed2b2d` 含浏览器第二次 | 中断前记录 41 项通过、2 项失败。深链接等待 IAM 标题 45 秒超时，交付流程预期 HTTP 204、实际 503。为重新构建审查修正后的程序集，主动中止本轮测试，退出码 130，未生成完整 TRX。 |
| `2641b5f` 三个单测工程 | Domain 10、Application 20、EntityFrameworkCore 2，32 项全过。 |
| `2641b5f` 受控端点、架构、授权与非浏览器审计 | 130 项中 129 通过、1 失败。审计测试 `Security_events_survive_revocation_until_configured_expiry` 最后一次查询返回 HTTP 503。 |
| `2641b5f` 其余非浏览器、非真实 Nacos 场景 | 28 项中 17 通过、11 失败。4 项 Docker API 返回 500，7 项 Docker 请求取消或超时。失败发生在容器创建、启动或清理阶段。 |

`2641b5f` 五份 TRX 合计执行 190 项，178 通过、12 失败、0 跳过。此统计未包含单独计划的 15 项浏览器和 3 项真实 Nacos 场景。2026-12-24 02:08 至 02:09，Docker 的 `version` 和 `ps` 各等待 12 秒超时，本机套接字的 `/_ping` 和 `/containers/json` 也均超过 10 秒。02:11 复查时两个端点各等待 12 秒、`docker ps` 等待 15 秒，仍无响应。暂停新增容器测试，未重启 Docker。审计 503 和此前的两项浏览器失败仍需复验，尚未确定根因。

### 验证与恢复命令

仓库根目录使用 Node 24.19.0 和 pnpm 10.33.4。下列完整构建命令适用于已缓存依赖的环境。工单 03 与集成树的 `apps` 对象相同，均为 `26d589d982f5bafbfd8a8e4768643014b10a0859`，集成时复用了这次带标记的构建产物。`--check-dist` 仅复查已有产物。

```sh
for app in iam-admin file-admin sso; do
  (cd "apps/$app" && corepack pnpm install --offline --frozen-lockfile) || exit 1
done
node docs/framework/configuration-center/verify-browser.mjs
node docs/framework/configuration-center/verify-browser.mjs --check-dist
```

在 `aspnet-core/` 下执行以下构建和无需容器的检查。依赖已在工单 03 合入后还原，最终构建使用单进程。

```sh
DOTNET_PROCESSOR_COUNT=2 dotnet restore Nexus.slnx -m:1
export DOTNET_PROCESSOR_COUNT=1
dotnet build Nexus.slnx --no-restore -m:1
dotnet publish services/src/Nexus.Iam.HttpApi.Host -c Debug --no-build -m:1
host=services/src/Nexus.Iam.HttpApi.Host/bin/Debug/net10.0
cmp "$host/Nexus.Configuration.Nacos.dll" "$host/publish/Nexus.Configuration.Nacos.dll"
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --logger trx \
  --filter 'FullyQualifiedName~IntegrationTests.Architecture&FullyQualifiedName!~Api_description_exposes_the_Iam_contracts_for_client_generation'
```

Docker 恢复后按[测试工程说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)准备隔离容器、Chrome、开发证书和三个前端产物。继续在 `aspnet-core/` 下先复验真实服务、审计和两个浏览器失败场景，再完整串行回归。下面的最终命令包含前面单独复验的场景。

```sh
docker version
docker ps
dotnet dev-certs https --check
unset Audit__RetentionDays
export NEXUS_NACOS_WAIT_MINUTES=45
project=modules/iam/test/Nexus.Iam.IntegrationTests
DOTNET_PROCESSOR_COUNT=1 dotnet test "$project" --no-build -m:1 --logger trx \
  --filter 'FullyQualifiedName~NacosIntegrationTests'
export DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1
dotnet test "$project" --no-build -m:1 --logger trx \
  --filter 'FullyQualifiedName~Security_events_survive_revocation_until_configured_expiry'
dotnet test "$project" --no-build -m:1 --logger trx \
  --filter 'FullyQualifiedName~DeepLinkTests|FullyQualifiedName~DeliveryTests'
dotnet test Nexus.slnx --no-build -m:1 --logger trx
```

本地分组证据位于 `aspnet-core/bin/regression/2641b5f/`。使用 `priority.filter`、`remaining.filter` 复现原分组时，保持 `NEXUS_BROWSER` 未设置。最终静态验证的 TRX 和后续筛选文件位于 `aspnet-core/bin/regression/3e264d8/`。这些本地产物不随 Git 提交，新工作树可直接执行上面的完整命令。

保留了本地筛选文件时，可在 `aspnet-core/` 下分组复现。最后一组循环按审计 1 项、浏览器失败 2 项、容器失败 11 项和其余浏览器 13 项复验。各轮结果单独保存，原 TRX 保留。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
unset NEXUS_BROWSER
project=modules/iam/test/Nexus.Iam.IntegrationTests
for layer in Domain Application EntityFrameworkCore; do
  dotnet test "modules/iam/test/Nexus.Iam.$layer.Tests" --no-build -m:1 --logger trx
done
for group in priority remaining; do
  dotnet test "$project" --no-build -m:1 --logger trx \
    --filter "$(cat "bin/regression/2641b5f/$group.filter")"
done
export NEXUS_BROWSER=1
for group in retry-priority browser-first retry-remaining browser-other; do
  dotnet test "$project" --no-build -m:1 --logger trx \
    --filter "$(cat "bin/regression/3e264d8/$group.filter")"
done
```
