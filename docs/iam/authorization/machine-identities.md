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
| `GET /api/iam/machines/roles?page=1` | 返回按应用登记的适用角色与机器种类，每页 50 项。页面按所选种类筛选并按角色 ID 去重，提交时 IAM 再校验 |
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
