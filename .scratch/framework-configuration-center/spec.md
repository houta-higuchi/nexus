Status: ready-for-agent
Blocked by: None

# Framework 配置中心接入 Nacos

## Problem Statement

我希望给一个 .NET 服务接入配置中心后，原有代码就能读到集中维护的配置。现在各部署宿主自行装配配置。以 IAM API 为例，审计清理通过 `IConfiguration` 读取 `Audit:RetentionDays`，缺省为 90 天。如果每个宿主都要自己处理远程取值、鉴权和覆盖顺序，同一项部署配置在不同服务里可能产生不同结果。

Nexus 目前自建，后续可能迁到 Kubernetes。未来的 Python 和服务端 TypeScript 项目也需要能沿用配置约定。**浏览器前端禁止访问 Nacos。**

## Solution

选用自建 Nacos。Framework 提供一个可复用的 .NET 配置项目。服务宿主引用项目、在启动时注册一次，并由部署环境提供连接参数。启用后，宿主在装配 ABP 模块之前读入本服务的配置。现有消费者继续使用 `IConfiguration`、配置节或 Options，业务代码无需感知 Nacos。

以 IAM API 为例，运维只在 Nacos 中将审计保留天数设为 7。没有更高优先级的覆盖时，宿主启动后读到 7，原有清理逻辑保留 6 天前的记录、清除 8 天前的记录。关闭接入且没有其他配置时，仍按原有的 90 天执行。

## User Stories

1. 作为服务开发者，我希望引用一个 Framework 项目并完成一次启动注册，以便新宿主复用同一套配置读取逻辑。
2. 作为宿主维护者，我希望在 ABP 模块装配前拿到远程配置，以便启动时和运行时使用一致的值。
3. 作为业务开发者，我希望沿用现有配置键、配置节和 Options 绑定，以便无需给应用服务增加 Nacos 依赖。
4. 作为 IAM 维护者，我希望只在配置中心调整审计保留天数，以便重启服务后直接改变清理效果。
5. 作为本地开发者，我希望未启用 Nacos 时照常启动服务，以便离线开发和现有测试无需搭建配置中心。
6. 作为部署人员，我希望从部署环境注入连接参数，以便同一份构建产物可以用于不同环境。
7. 作为运维人员，我希望按环境和服务定位配置，以免测试环境或其他服务的同名配置生效。
8. 作为运维人员，我希望知道同名键的覆盖顺序，以便临时覆盖单个值并在撤销后恢复集中配置。
9. 作为运维人员，我希望配置文档中缺少某个可选键时仍使用原有默认值，以便逐步迁入配置。
10. 作为值班人员，我希望启用后遇到鉴权失败、超时或非法文档时及时看到启动失败原因，以免服务悄悄带着错误配置运行。
11. 作为值班人员，我希望已启动的服务在配置中心短暂离线时继续使用已加载的值，以便正常请求不依赖远程查询。
12. 作为发布人员，我希望明确配置变更何时生效，以便安排重启、验证和回退。
13. 作为安全管理员，我希望每个服务使用限定范围的只读身份，以便控制各服务可读取的配置。
14. 作为安全管理员，我希望日志和异常排除凭据、令牌和配置正文，以便排障时不会泄露敏感信息。
15. 作为平台维护者，我希望迁入 Kubernetes 时能沿用原有启动参数，以便独立安排服务和 Nacos 的迁移。
16. 作为 Python 或服务端 TypeScript 开发者，我希望按相同的资源命名和 JSON 约定读取自己的配置，以便各技术栈可以独立实现客户端。
17. 作为前端维护者，我希望浏览器完全不接触 Nacos 地址、身份或配置文档，以便前端只依赖获准公开的业务契约。
18. 作为测试人员，我希望在真实 IAM API 宿主上观察配置和审计清理结果，以便发现只加载了配置却没有传给业务代码的问题。

## Implementation Decisions

### 已确认的边界

- 配置中心选定 **Nacos**，当前自建。首期交付 .NET Framework 接入项目，使用 IAM API 宿主验证。Python 和服务端 TypeScript 只共用命名与数据格式约定，各自独立实现和管理凭据。
- **浏览器前端不得访问 Nacos**，包括 Vue 应用和其他浏览器端 TypeScript。禁止向前端构建产物、运行时配置或接口响应注入 Nacos 地址、凭据或原始配置。禁止提供客户端可指定资源或键名的通用转发、查询或导出接口。

### 首版建议，供实施前评审

**项目和读取时机**

- 新增独立技术项目 `Nexus.Configuration.Nacos`，由宿主直接引用。项目负责连接、鉴权、读取 JSON 和加入 .NET 配置源，不引用任何业务模块。宿主声明实际需要的 ABP 模块依赖。沿用现有 .NET 10 和 ABP 工程基线。
- 宿主在本地配置可用后、首次使用应用配置及 ABP 装配前，调用一次异步接入入口。注册时完成远程加载，后续读取不发网络请求。仅引用项目不会隐式联网。保持现有宿主启动入口和显式测试配置注入能力。
- 采用 Nacos 3.x [Client OpenAPI](https://nacos.io/docs/v3.2/manual/user/open-api/) 读取一份已知配置，按[访问凭据说明](https://nacos.io/docs/v3.2/manual/user/auth/)进行身份验证。首版只需启动读取，HTTP 接口能满足该范围。C# 属于[社区 SDK](https://nacos.io/docs/v3.2/manual/user/overview/other-language/)，如后续需要监听，另行验证客户端与目标版本的兼容性、断线重连和缓存行为。

**部署参数与数据约定**

| 项目 | 建议约定 |
| --- | --- |
| 本地引导参数 | `Nacos:Enabled` 缺省为关闭。启用后显式提供服务地址、Namespace ID、Group、Data ID、只读账号和凭据。登录与读取共用可配置的总超时，建议默认 10 秒。 |
| 环境 | 每个环境使用独立的 Namespace ID。按实际 ID 精确读取，禁止猜测显示名或回退到其他命名空间。 |
| 分组和服务 | 以 `NEXUS` 为 Group 示例。每个部署宿主使用稳定的服务标识组成 Data ID，例如 `iam-api.json`。副本共享标识，不使用机器名或 Pod 名。 |
| 内容 | 每份配置使用 UTF-8 JSON 对象。层级由嵌套对象表达，数字、布尔值保留 JSON 类型。示例中 `Audit` 对象的 `RetentionDays` 为数字 7，对应 .NET 键 `Audit:RetentionDays`。双下划线仅用于部署环境变量。 |
| 生效时机 | 每次启动获取当前已发布的文档。运行中发布、回滚或断开 Nacos 均不改变本次加载的远程值，下次启动重新读取。 |

按 Nacos 的[配置资源标识](https://nacos.io/docs/v3.2/manual/user/config/publish-query-listen/)精确查询，校验 HTTP 状态、业务响应和配置正文。完整解析成功后才加入宿主配置。禁止大小写或展开层级后重复的键，禁止远程文档覆盖本地 `Nacos` 引导节。

**优先级和故障处理**

- 应用配置按键合并。优先级从高到低为宿主显式测试覆盖、命令行、环境变量、Nacos、本地应用配置文件、消费者默认值。禁用时保留原有配置源和顺序，不要求任何 Nacos 参数，也不尝试连接。
- 启用后，缺少引导参数、鉴权或授权失败、超时、配置文档不存在、正文为空或格式无效均终止启动。支持取消。禁止用旧磁盘缓存、部分结果或本地同名值掩盖整份文档读取失败。
- 成功加载的 JSON 对象可以缺少某个键，此时沿用较低优先级来源及原有业务校验。例如保留天数缺省为 90，非正数仍由 IAM 的既有规则拒绝。Framework 不解释审计规则。
- 通过受保护的连接访问 Nacos，凭据由部署环境注入，令牌仅在请求头传递。运行身份只读，发布使用独立身份。错误仅记录阶段、资源标识和错误类别，排除凭据、敏感 URL、配置值和响应正文。
- 迁入 Kubernetes 时，普通引导参数可由 [ConfigMap](https://kubernetes.io/zh-cn/docs/concepts/configuration/configmap/) 注入，凭据由受限 [Secret](https://kubernetes.io/zh-cn/docs/concepts/configuration/secret/) 或部署密钥服务提供。Pod 可继续访问现有自建 Nacos，无需同时搬迁配置中心。避免把同一份业务配置再维护到 ConfigMap。

## Testing Decisions

主要入口为 `IamHost.CreateAsync`。沿用 `AdminFixture` 的 TestServer 和隔离 PostgreSQL 装配，参考 `AuditTests` 的保留期断言。从本次启动的 IAM API 宿主作用域调用现有审计清理契约，查询可见记录。现有 `Inspection` 会另建应用，因此不能只在其输入配置里写入 7 来证明接入成功。

只断言外部可观察的结果，包括启动成败、实际读取值、清理结果和敏感信息是否泄露。成功路径使用固定版本、启用鉴权的隔离 Nacos 实例。故障场景可用受控 HTTP 端点稳定复现，无需修改业务代码或开放调试接口。

| 编号 | 类型 | 验收条件 |
| --- | --- | --- |
| A1 | Integration Test | 仅在目标 Nacos 文档提供 7 天。IAM API 启动后，从宿主的配置键、配置节和测试用 Options 绑定均读到 7。对同一清理时间点，6 天前的审计记录保留，8 天前的记录清除。 |
| A2 | Integration Test | 关闭或省略开关，提供可统计请求的测试地址，确认启动成功且 Nacos 请求数为零。无其他覆盖时验证原有 90 天规则。 |
| A3 | Integration Test | 在其他命名空间、分组、Data ID 分别放入不同值。宿主只读取目标文档。删除目标后启动失败，不能读取其他资源。 |
| A4 | Integration Test | 同一键分别设为本地 30、远程 7、环境变量 14、命令行 21、显式测试覆盖 28。逐项撤销高优先级值并重启，依次得到 28、21、14、7、30。远程缺少该键时保留其他远程键。 |
| A5 | Integration Test | 逐一模拟参数缺失、无权限、超时、取消、远程错误、空正文、非法 JSON、键冲突及远程引导参数。即便本地有值也不对外服务。超时受总预算约束，日志与异常不出现预置敏感标记。 |
| A6 | Integration Test | 启动后将远程值从 7 改为 14 并断开 Nacos，原实例仍读到 7。恢复连接并重启后读到 14。 |
| A7 | Static Analysis | 沿用 `ArchitectureTests` 检查解决方案、项目引用、模块依赖与 README。Framework 不依赖 IAM，业务层不引用 Nacos 客户端。核对公开路由、前端依赖和部署变量映射，确保浏览器没有 Nacos 接入路径。 |
| A8 | Build Verification | 构建 .NET 解决方案及 IAM API 发布产物。检查部署示例不含真实凭据，使用测试标记核对浏览器可下载产物不含 Nacos 地址和凭据。 |

实施时还需按[后端验证入口](../../aspnet-core/docs/testing.md)执行受影响的自动化回归。优先保留现有的审计保留期、授权和宿主装配测试。

### 实施与验收状态

2026-12-24 在合入主线时复验通过。A1 至 A8 均已覆盖，真实 Nacos 及 PostgreSQL 容器清理成功。包含浏览器的 .NET 回归共 426 项通过，0 失败、0 跳过。详见[主线合并与验证](../../docs/framework/configuration-center/changes/0004-main.md)。此前的环境阻塞和修正分别见[实施记录](../../docs/framework/configuration-center/changes/0002-implementation.md)与[审查修正](../../docs/framework/configuration-center/changes/0003-review.md)。运行方式见[部署与回退](../../docs/framework/configuration-center/deployment.md)。

## Out of Scope

- 不自研配置中心服务端、管理界面或配置发布 API，不接入服务注册与发现。
- 不在本期实现热更新、轮询、离线磁盘缓存、多文档合并或多种配置中心适配。
- 不批量迁移 AuthServer、DbMigrator、网关或历史密钥，不改变 IAM 的审计规则、公开 API、数据库及 ABP 业务设置管理。
- 不实现 Python 或服务端 TypeScript 客户端，不部署生产 Nacos 集群或 Kubernetes 资源。浏览器禁止访问 Nacos 的约束长期有效。

## Further Notes

**选型结论**　自建和后续多语言共用是本次选择 Nacos 的主要原因。Nacos 将 Python 列入主要 SDK，将 C# 和 Node.js 列为社区 SDK，后续各语言应按目标版本验证实际行为。共享配置格式不代表共享账号或允许跨服务读取。

| 候选 | 对 Nexus 的适用性 |
| --- | --- |
| [Nacos](https://nacos.io/docs/v3.2/manual/user/overview/other-language/) | 已选。可用同一资源标识和客户端读取协议覆盖多种服务端语言。需验证选定镜像的鉴权、错误响应和版本兼容性。 |
| [AgileConfig](https://github.com/dotnetcore/AgileConfig/blob/master/README_CN.md) | 适合以 .NET 为主的自建环境，支持 PostgreSQL、原生配置读取和多节点。其客户端提供实时推送及离线缓存，若采用需验证启动失败策略、容器缓存和其他语言客户端行为。 |
| [Apollo](https://github.com/apolloconfig/apollo.net/blob/main/src/Apollo.Configuration/README.md) | 有 .NET 配置接入，适合重视[发布管理](https://github.com/apolloconfig/apollo/blob/master/docs/zh/portal/apollo-user-guide.md)的团队。需维护[配置服务、管理服务和门户](https://github.com/apolloconfig/apollo-helm-chart)。 |
| [Consul KV](https://developer.hashicorp.com/consul/api-docs/kv) | 已运行 Consul 时可复用键值存储，需自行约定服务键路径及文档发布流程。 |

实施前按[变更记录](../../docs/framework/configuration-center/changes/0001-spec.md)所列范围评审首版建议，锁定实际验证的 Nacos 镜像版本。交付时在组件和宿主说明中给出无密钥的接入示例、配置来源顺序、验证及回退步骤。回退时先恢复必要的本地配置，再关闭接入并重启，核对审计保留期。

参考[宿主与 Framework 目录规范](../../aspnet-core/docs/project-structure.md)和[IAM API 宿主说明](../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/README.md)。
