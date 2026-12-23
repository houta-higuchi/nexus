Status: ready-for-agent
Blocked by: 05

# 07 厘清权限标识与应用准入规则

按[实施计划](../spec.md)的共同要求执行。核对 PermissionNames 的消费关系和已确认的标识归属。将 ABP 权限定义和名称归入 Contracts，领域准入依赖领域定义。核对 RoleManager、ApplicationAccess、InitialPermissions 及 DbMigrator。

## 不涉及范围

将 Contracts 引入 Domain，变更已发布权限字符串、默认授予范围或跨模块依赖。

## 验收条件

- [x] Static Analysis 验证项目和模块依赖，比较权限清单及授权种子。
- [x] Integration Test 验证 IAM、File、动态应用准入、禁用账号、无准入权限时的功能权限过滤及重复初始化。

## Comments

- 已通过人工评审。由 Application.Contracts 发布权限名称和定义。领域使用独立定义或共享标识，保留动态应用准入、原权限字符串和初始授权。前置工单通过后再实施。
- 已实施并验证，见[变更记录 0033](../../../docs/iam/login/changes/0033-structure-permissions.md)。Contracts 发布九个内置权限及 ABP 定义，Domain.Shared 共享功能标识和准入后缀。核对 42 个授权点和种子，未改变原权限值或默认授权，未新增项目依赖。
- 解决方案构建 0 警告、0 错误。专项 33 项通过，0 失败、0 跳过，含 IAM、File、动态应用、禁用账号、缺少访问权及重复初始化。浏览器全量由工单 10 执行。
