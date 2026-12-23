Status: ready-for-agent
Blocked by: 08, 10, 12

# 13 HTTP 发布、错误与契约边界

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q12、27、33、36–37 · [前置 08](08-ef-persistence.md) · [前置 10](10-authorization.md) · [前置 12](12-web-pipeline.md)

## Nexus.HttpApi

**现有入口**　NexusIamHttpApiModule、Controllers、AdminFilter、ProfileFilter，ApplicationContractsTests，ArchitectureTests。

统一显式控制器装配，新增 CRUD 仅显式选择约定发布。保留 IAM 例外，处理业务码与技术异常的协议映射。架构检查针对两种发布方式分别验证。

**验收示例**　产品只读服务只有读取路由，本地服务没有远程描述。

## 技术约束与不涉及范围

以实际 API 描述及端点清单验证发布边界。

**不涉及范围**　对 IAM 批量开启自动控制器、包装成功响应、改变 OAuth。

## 验收条件

- [ ] Integration Test API 描述中每个公开动作唯一，四类本地契约和 DbContext 不可见，遗漏发布声明不暴露。
- [ ] Integration Test 验证参数绑定、授权与 204、400、401、403、404、409、412 以及标准 500 脱敏响应。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
