Status: ready-for-agent
Blocked by: 04, 05

# 发布规范、示例与 Vben 规则

两端验证通过后，依据实际导出和用户管理试点更新[前端规范](../../../apps/docs/README.md)，将简明规则纳入 apps/AGENTS.md。

## 验收条件

- 明确先识别应用实际框架，仅约束使用 Vben 的目标。保留非 Vben 应用原有方式，存量页面按功能迁移。
- 说明页面与配置职责、命名、API 边界、独立状态、同页多实例及提取条件。示例覆盖真实调用、失败恢复、异步隔离和请求字段过滤，不按行数强制拆分。
- 检查目录、链接、示例与实际导出，记录两端可复现命令及验证结果。回填[变更记录](../../../docs/agents/setup/changes/0005-vben-implementation.md)，注明偏差与原因，未验证项不标记完成。

## Comments
