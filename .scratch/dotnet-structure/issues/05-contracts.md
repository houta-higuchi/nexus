Status: ready-for-agent
Blocked by: 03, 04

# 05 按用例划分输入、输出和共享定义

按[实施计划](../spec.md)的共同要求执行。按业务逐批拆分 ApplicationInput 等混用类型，区分创建、更新、列表和登录解析。核对 UserResult、BrowserInfo、密码常量与分页默认值的实际使用方。分别整理业务错误码。按已确认的公开类型和分页兼容方案执行。

## 不涉及范围

默默替换 PageResult 的 Total 字段、改变公开错误码、扩大凭证采集或返回范围。

## 验收条件

- [ ] Static Analysis 验证 Input、Dto 归属及依赖方向，确认 Domain 不引用 Contracts。
- [ ] Integration Test 比对 API 描述、分页与错误响应，覆盖空值、越界输入和敏感字段不进入审计。旧客户端兼容性按评审方案验证。

## Comments

- 已通过人工评审。允许调整 DTO 类型名。保持 HTTP 和 JSON 契约兼容，包括分页字段 `total`、`items`、错误码和状态码。前置工单通过后再实施。
