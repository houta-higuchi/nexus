Status: ready-for-agent
Blocked by: 05

# 06 接入 Mapperly 并提取重复映射

按[实施计划](../spec.md)的共同要求执行。按集中包管理配置 ABP Mapperly 和生成器，注册 IAM 模块级映射。先迁移重复的应用信息输出转换。登录失败、锁定状态等复杂或敏感映射允许保留显式逻辑。

## 不涉及范围

引入 AutoMapper、自动覆盖实体属性、改变登录失败响应。

## 验收条件

- [ ] Build Verification 验证生成器实际执行，检查映射诊断。Integration Test 从 ABP 测试模块解析模块级 IObjectMapper 并执行映射。
- [ ] Unit Test 对比旧输出与新输出的字段、空值、只读构造参数，验证失败结果不含用户及会话标识。

## Comments
