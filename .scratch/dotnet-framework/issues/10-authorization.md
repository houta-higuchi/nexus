Status: ready-for-agent
Blocked by: 09

# 10 统一授权元数据与操作审计

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q33–35、43 · [前置 09](09-application.md)

## 应用授权机制、IAM 权限元数据与操作审计

**现有入口**　UserController、UserAppService、AdminFilter、IAdminAccess、AdminDevicesTests、RoleTests。

基于结构工单 07 的权限定义建立单一操作要求，供入口与应用服务执行。保留多权限、资源归属、默认拒绝及安全审计提交。通用审计与业务事件分工，避免重复。

**验收示例**　AssignRoles 同时要求 IAM.Users 和 IAM.Roles。

## 技术约束与不涉及范围

只维护一份权限要求，入口拒绝和直接调用拒绝均应可审计。

**不涉及范围**　重命名权限、将 IAM 的准入逻辑写入 Framework。

## 验收条件

- [ ] Integration Test HTTP 与直接调用分别覆盖缺权限、缺任一联合权限、完整授权和跨用户访问。
- [ ] Integration Test 强制退出成功及拒绝各自仅一条预期安全事件，失败事务无错误成功记录，敏感参数未写入。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
