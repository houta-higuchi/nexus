Status: ready-for-agent
Blocked by: 03, 04

# 05 按用例划分输入、输出和共享定义

按[实施计划](../spec.md)的共同要求执行。按业务逐批拆分 ApplicationInput 等混用类型，区分创建、更新、列表和登录解析。核对 UserResult、BrowserInfo、密码常量与分页默认值的实际使用方。分别整理业务错误码。按已确认的公开类型和分页兼容方案执行。

## 不涉及范围

默默替换 PageResult 的 Total 字段、改变公开错误码、扩大凭证采集或返回范围。

## 验收条件

- [x] Static Analysis 验证 Input、Dto 归属及依赖方向，确认 Domain 不引用 Contracts。
- [x] Integration Test 比对 API 描述、分页与错误响应，覆盖空值、越界输入和敏感字段不进入审计。旧客户端兼容性按评审方案验证。

## Comments

- 已通过人工评审。允许调整 DTO 类型名。保持 HTTP 和 JSON 契约兼容，包括分页字段 `total`、`items`、错误码和状态码。前置工单通过后再实施。
- 已实施并验证，见[变更记录 0031](../../../docs/iam/login/changes/0031-structure-contracts.md)。对照基线 `c538495` 的 ABP 描述，归一化类型名和继承字段后 23 个操作、19 份类型的字段兼容。保留 12 个错误码和原分页 JSON。同步 .NET 引用，未新增项目依赖。
- 解决方案构建 0 警告、0 错误，按变更记录筛选的 45 项测试通过，0 失败、0 跳过。覆盖空值、越界、业务冲突与审计凭证保护，EF 专项和浏览器全量留给工单 10。
