# 机器身份独立调用

[调用身份](integration.md) · [权限清单](registration.md) · [工单 31](changes/0131-machine-identities.md)

## 角色适用范围

在 IAM Admin 的「角色管理」选定目标应用。先在「授权」勾选应用访问权，再在「业务功能」按目标勾选功能与适用的机器种类。应用准入角色和功能角色可以分开，两个角色都要明确允许当前机器种类。

| machineSubjects | 主体 |
| --- | --- |
| service | 内部服务 |
| external | 外部应用 |
| factoryGateway | 工厂网关 |
| device | 独立登记的设备 |

角色功能写入沿用 `PUT /api/iam/roles/{id}/features/{application}`，携带当前 `revision`、`features`、`scopes` 和 `machineSubjects`。空数组或缺省时该应用的角色只供用户使用。历史数据默认关闭。系统管理员角色受保护。选择机器种类后不能同时配置依赖用户身份的「本人」范围。目标应用之间不继承设置。

## 登记和变更

管理员同时持有 `IAM.Clients`、`IAM.Roles` 后可维护机器身份。接口仍需 IAM 准入和管理员会话，写入经过浏览器 BFF 防伪检查。

| HTTP | 行为 |
| --- | --- |
| `GET /api/iam/machines/roles?page=1` | 返回按应用登记的适用角色与机器种类，响应含 total 和 items，pageSize 默认 20，最大 100。页面按所选种类筛选并按角色 ID 去重，提交时 IAM 再校验 |
| `POST /api/iam/machines` | 提交 `name`、`kind`、`application`、`clientId`、`enabled`、`roleIds`。原子创建独立主体和专用机密客户端，只在响应返回一次 `secret`，请立即写入调用方的受保护配置 |
| `GET /api/iam/machines?page=1&pageSize=20` | 按客户端编号稳定分页，返回 `total` 和 `items`。列表带主体 `id` 和变更 `version`，不回传密钥 |
| `PUT /api/iam/machines/{id}` | 按 `version` 替换 `roleIds` 和 `enabled`。空数组清除角色。冲突时重新读取，不可改绑客户端或改变机器种类 |

客户端归属一个业务应用，不能占用浏览器客户端编号。相同机器身份可持有多个目标的许可，客户端所属应用不会自动赋予任何目标准入。停用所属应用、目标应用或机器，或者撤销相应准入角色，下一次独立调用即受影响。

## 获取目标令牌

向 AuthServer 的 `POST /connect/token` 发送表单，包含 `grant_type=client_credentials`、`client_id`、`client_secret` 和单个目标应用编码 `target_application`。不要携带浏览器 scope、额外 resource 或用户凭据。只使用响应中的访问令牌，切换受众或到期时重新申请。机器不建立浏览器会话。请求体、令牌和客户端密钥不得写入日志。

## 配置网关和目标

独立机器站点使用自己的域名与部署配置。设置 `Site` 为目标应用编码、`<站点>__Home` 为机器入口的 HTTPS 源、`<站点>__Api` 为业务目标 HTTPS 源、`<站点>__MachineAuthority` 为 IAM API 的 HTTPS 源。设置后该站点只转发已登记的 `/api` 请求，客户端通过 Authorization Bearer 携带目标令牌。该站点不挂载浏览器 BFF。保留浏览器站点原有配置。

独立站点沿用 WebGateway 的 Redis 连接配置和数据保护设置。无需用户票据。

在 IAM API 宿主为每个执行器独立配置 `Authorization__MachineExecutors__<标识>__Application`、`Stage` 和 `Sha256`，三个键共用前缀。分别为网关和目标配置 `gateway`、`service` 阶段，限定同一目标应用，使用不同的高熵凭据。IAM 只存 UTF-8 凭据的 SHA-256 十六进制摘要。将对应原值分别注入网关的 `<站点>__GatewayCredential` 和服务端受保护配置。与发布者、用户网关、机器 OAuth 客户端密钥隔离。

网关通过当前目录匹配 HTTP 路由，剥离调用者自报的证明头，使用执行器凭据和真实机器令牌预判。服务端以自己的执行器凭据、接收到的机器 Bearer、受信配置中的应用、实际端点对应的 API、操作和兼容目录版本调用 `MachineAuthorization.AuthorizeAsync`。仅 200 可继续。该方法使用配置了 IAM API HTTPS 基地址的专用 HttpClient，禁止自动跟随重定向。版本不符时停止，核验最新清单与本地入口后再接流量。

首批同步操作在清单显式声明 `mode=service` 或 `feature`、适用 `subjects`、`linkedFeatures`、HTTP 路由和空的 `uses`。强制要求按相同功能表达式核验。需要资源执行计划、仅供用户或未声明的操作不会放行。两阶段只接受对应执行器预先绑定的应用与阶段，并用 AuthServer 校验凭据受众，再按最新机器状态、绑定和适用角色决策。安全审计可按请求追踪实际机器主体、客户端、操作、阶段、版本、结果与决策标识。

## 工厂网关和独立设备

[工单 32](changes/0132-factory-gateway.md)的上报使用原有机密客户端和目标应用受众。现场设备可经网关上报，无需持有 Nexus 凭据。需要独立上报的设备须单独登记，使用自己的凭据申请令牌。

IAM Admin 新增时使用现有组织列表，读取需要 `IAM.Organizations`。受管理委派限制时，只能看到授权工厂与所属应用内的工厂机器。机器凭据及角色绑定长期有效，限期委派不允许办理。登记或更新时，涉及的旧角色与新角色都须在可代授集合内，这些角色对该种类机器开放的目标应用也须在委派范围内。

1. 先在组织管理登记启用的「工厂」节点。为上报功能分配独立角色，在该应用的 `machineSubjects` 和上报 API 的 `subjects` 中分别声明 `factoryGateway` 或 `device`。上传附件与提交检测数据可按接口分别开放。删除等其他操作应使用独立功能。
2. 登记工厂网关或独立设备时一并提交 `organizationId`。一个身份只绑定一个工厂，不能通过调整角色改绑。独立设备的专用客户端编号采用台账设备编号。普通服务和外部应用不填工厂。机器列表返回绑定标识。旧网关或设备缺失绑定时应停用并重新登记。
3. 目标服务从受信设备台账按设备编号查询当前所属工厂，不存在或停用时返回 null。调用 [MachineAuthorization.AuthorizeReportAsync](../../../aspnet-core/framework/src/Nexus.HttpClients/Authorization/MachineAuthorization.cs)，传入本次请求的目标工厂、设备编号和台账查询函数。台账查询不得使用外部自报的归属或请求头作为查询结果。请求正文不能覆盖已经核准的工厂和来源。
4. 服务决策以 `organization` 和 `sourceDevice` 绑定上报来源。IAM 复核身份、当前角色与工厂，独立设备只能提交本机编号。服务只在 200 且决策确认同一来源时写入，拒绝、异常和不完整响应均停止。安全审计按机器 ID 记录调用主体，服务阶段记录工厂和设备编号。网关预判不读取上报文件。

[File 匿名上传](../../file/upload/design.md)仅保留原有联调边界。此处提供正式上报鉴权接入方式，隔离测试目标接收检测数据和附件，未开放 File 的现有上传 API 给机器。

## File 指定版索引机

[独立索引路径](../../file/authorization/index-machine.md)仅在隔离环境支持受控的 FileRead.IndexMetadata、FileRead.IndexContent。网关复核真实目标令牌，File 采用独立机器执行器，只有通过当前客户端、清单版本、功能、行及字段授权才返回本次分配。File 再按本地版本许可决定是否交付。通用空用途机器决策不发放上述计划。

## 来源同步专机

按 [File 来源通知](../../file/authorization/source-events.md)分别向 File、Assistant 发布完整清单，登记独立客户端和专用角色。索引机沿用 05 的机器站点客户端，服务执行器的 Operations 按需增加 FileRead.Revision 与 FileRead.Members。两项都是 internal，不加入网关路由。IAM 在同一快照复核两个操作、VersionIndex、客户端归属、全局范围、字段、排序和独占角色，按应用修订、主体及其版本、实际生效入口、角色版本和范围生成同一 authorizationVersion。缺失必要条件时拒绝读取。

发布机和同步机各配一个独立准入执行器，发送、消费与对账各配独立的数据执行器，均在 Authorization:MachineExecutors 登记。Stage=task、Application 为本方应用、ClientId 为本方专机，每个执行器使用不同 Sha256。准入者绑定 TaskApi，数据执行器绑定 FileQaProfile=taskData、Admission（准入任务编码）与 Operations（唯一数据操作），不混用用户、委派、TaskApi 或机器读取执行器。

| Application | TaskApi 与 Admission | Operations |
| --- | --- | --- |
| File | FileSource.Dispatch | FileSource.Send |
| Assistant | Knowledge.Sync | Knowledge.Consume |
| Assistant | Knowledge.Sync | Knowledge.Reconcile |

[KnowledgeSync](../../ai/knowledge/knowledge-sync.json) 1.1.0 新增独立功能 Knowledge.Reconcile，默认关闭。首次发布或按当前基线升级时分别确认启用、覆盖与角色影响。订阅同步专机使用一个独占 service 角色，除 Knowledge.Sync 外只可按需授予 Knowledge.Consume 和 Knowledge.Reconcile，各自单独授予同名 SourceScope 编辑用途及字段读写。仅有消费权不能执行全量对账。

按[系统任务](task-identity.md#自动清理)向 POST /authorization/v1/decisions 传专机令牌和任务号（消费传事件 ID，独立对账每次新建 UUID）。准入后独立调用 POST /authorization/v1/file-qa-decisions，stage=task、mode=machine、taskId 为相同 UUID，entry 固定本方应用、操作及修订。逐次校验真实令牌、执行器、角色与当前决策，核对响应主体、任务号和字段权限。受控任务在本地验证该任务属于获准范围。失败不投递、不更新成员、不借用户或索引身份执行任务。
