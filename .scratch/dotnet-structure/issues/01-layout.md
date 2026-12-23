Status: ready-for-agent
Blocked by: None

# 01 按职责拆分 IAM 手写类型

按[实施计划](../spec.md)的共同要求执行。从 UserDtos、AdminInputs、SessionManager、ISessionRepository 和注册相关文件入手。将同一文件内的公开类型移入各自同名文件，按真实消费方归类。同步移动关联测试和更新链接。保留原命名空间、签名、类型名、序列化及所有业务行为。

## 不涉及范围

新增或删除公开 API、替换分页模型、修改权限或历史迁移。

## 验收条件

- [ ] Static Analysis 比对拆分前后公开类型及成员清单，确认类型全名和程序集归属不变。检查一文件一个公开顶级类型，生成文件除外。
- [ ] Build Verification 构建解决方案，Integration Test 运行 ArchitectureTests、ApplicationContractsTests 及受影响的业务测试。

## Comments
