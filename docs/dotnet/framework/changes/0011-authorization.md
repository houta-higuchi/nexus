# 0011 操作授权与审计

## 背景与基线

[工单 10](../../../../.scratch/dotnet-framework/issues/10-authorization.md) 基于 09 集成 `ecd1e1c`，已确认结构收口 `b067117` 及 main `ac45f34` 在先。IAM 控制器特性和应用服务各列一份权限。分配角色要求 IAM.Users 与 IAM.Roles，个人操作另查归属。HTTP 过滤器在拒绝强制下线和会话查询时记录安全事件，直接调用仅抛授权异常。

## 内容与范围

按 Q33–35、43 让契约声明操作要求，HTTP 与应用服务分别执行，缺失要求时拒绝。IAM 保留准入、身份、资源归属与安全事件语义。通过公开 HTTP、直接调用和持久化结果验证联合权限、审计去重、事务回滚及敏感输入保护。

## 不涉及范围

不修改权限名、授予规则、已发布方法签名、DTO、路由、状态码、认证协议、数据库结构或迁移。不引入通用安全事件表。

## 影响分析

在 Nexus.Application.Contracts 中提供无业务依赖的操作元数据。IAM 契约项目增加对该纯技术库的项目引用，IAM Application 与 HttpApi 通过现有服务接口协作。无新项目、包、宿主注册或 ABP 模块依赖。

## 最终实施结果

[OperationPermission](../../../../aspnet-core/framework/src/Nexus.Application.Contracts/README.md#操作权限) 提供契约方法和实现方法的权限发现与联合校验。IAM 的 23 个管理操作均已迁移。方法只声明一次要求，过滤器与应用服务各自通过本地 IAdminOperationAccess 校验。现有 IAdminAccess 方法及远程接口签名保留。缺少声明、权限为空或权限不足均拒绝。个人操作仍独立校验归属。

ABP 10.7.1 中 IdentitySecurityLogStore 自行创建独立工作单元。IAM 在应用层用 AdminSecurityLogStore 区分管理事件，并在入库前移除内部提交标志。管理成功事件改用 Identity 仓储参与业务事务，拒绝事件仍独立提交，其他事件原样委托给 IdentitySecurityLogStore。普通操作使用原生 ABP 审计，敏感字段复用 DisableAuditing。无数据库模型或服务端公开协议变动。

构建成功。通用架构 121 项、契约与应用单测 40 项、无库服务装配与分页 2 项通过。Docker 已恢复，使用真实 Testcontainers 验证专项 6 项通过，涵盖两个入口缺少任一权限与完整授权、跨用户设备、直接调用拒绝后外层回滚、成功事件随事务回滚、强制下线审计次数、密码脱敏。命令、产物和后续集成复验见[工单](../../../../.scratch/dotnet-framework/issues/10-authorization.md#comments)。

独立提交 `6f9273f`。同步 08、12 后在 `9ea39b3` 复跑构建、通用架构和应用单测、IAM 架构及跨宿主拒绝事件关联、并发与事务测试。同步 16 后在 `443fb2d` 复跑构建、直接强制下线及审计清理事务，均通过。各轮最终通过用例去重 178 项。未启用浏览器，未执行解决方案全量回归。
