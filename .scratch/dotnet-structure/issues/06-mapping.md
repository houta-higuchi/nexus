Status: ready-for-agent
Blocked by: 05

# 06 接入 Mapperly 并提取重复映射

按[实施计划](../spec.md)的共同要求执行。按集中包管理配置 ABP Mapperly 和生成器，注册 IAM 模块级映射。先迁移重复的应用信息输出转换。登录失败、锁定状态等复杂或敏感映射允许保留显式逻辑。

## 不涉及范围

引入 AutoMapper、自动覆盖实体属性、改变登录失败响应。

## 验收条件

- [x] Build Verification 验证生成器实际执行，检查映射诊断。Integration Test 从 ABP 测试模块解析模块级 IObjectMapper 并执行映射。
- [x] Unit Test 对比旧输出与新输出的字段、空值、只读构造参数，验证失败结果不含用户及会话标识。

## Comments

- 已实施并验证，见[变更记录 0032](../../../docs/iam/login/changes/0032-structure-mapperly.md)。ABP 测试模块可解析 IAM 模块映射器并生成两个只读输出。核对两份生成文件，登录目标不含主页，失败和挑战不返回用户及会话标识。
- 解决方案构建 0 警告、0 错误，无 RMG 诊断。按变更记录筛选的 36 项测试通过，0 失败、0 跳过。EF 专项和浏览器全量回归留给工单 10。
