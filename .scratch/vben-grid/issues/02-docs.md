Status: ready-for-agent
Blocked by: 01

# 同步 Grid 页面规范与用户管理示例

[工单 01](01-users.md)通过后，按[规格](../spec.md)和实际实现更新[前端规则](../../../apps/AGENTS.md)、[开发指南](../../../apps/docs/README.md)、[编码约定](../../../apps/docs/coding-conventions.md)、[表单和弹窗说明](../../../apps/docs/form-and-modal.md)及[用户管理示例](../../../apps/docs/examples/user-management.md)中受影响的内容。

## 验收条件

- [x] 说明标准服务端分页列表接入本应用 Grid 的方式，区分 Grid 查询、独立表单和弹窗表单。指出总数缺失等需另行评估的场景，保持 Vben 适用范围和既有公共契约。
- [x] 用试点实际代码说明类型化配置、代理查询、分页和插槽。写清输入与已提交条件、并发保护、操作后刷新、删除回退及只重试读取的规则。仅推荐通过验证的用法。
- [x] Static Analysis 核对变更文档的目录、相对链接、示例片段、真实导出与验证命令。回填[实施记录](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md)，包含职责变化、保留的业务处理、差异及原因和各项验证结果。未验证项不得标记完成。

## Comments

### 2026-12-23 实施与验证

基于 `vben-grid-integration` 的 `cce3006`。初查 4 段示例中的查询和保存片段仍用旧实现，独立查询示例也指向了 Grid 配置。已同步前端规则和指南，独立查询改引 [FormHost.vue](../../../apps/iam-admin/tests/FormHost.vue)，用户管理示例按实际页面说明 Grid 分页、并发查询、写入刷新、删除回退和失败重试。

- Static Analysis 使用 `python3` 核对 7 份文档的目录和 82 个相对链接，均有效。按代码块统一外层缩进后，6 段示例均与页面源码一致。核对 IAM 与 File 的表单和弹窗公开导出、Grid 适配器、类型导出、自动加载、数据映射和 `package.json` 验证脚本。
- [实施记录](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md)已回填。本工单仅改 Markdown，沿用工单 01 的 IAM 浏览器测试、类型检查与生产构建结果。

- 已解决。`3ab5c84` 发布 Grid 约定和示例，`60e655e` 同步列字段约束、越界补读与写锁释放规则。复核[用户管理示例](../../../apps/docs/examples/user-management.md)的 6 段代码与页面源码一致。[实施记录](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md#评审修正与验证)保留评审修正和最终验收结果。
