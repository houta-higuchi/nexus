Status: ready-for-agent
Blocked by: 04, 05

# 发布规范、示例与 Vben 规则

两端验证通过后，依据实际导出和用户管理试点更新[前端规范](../../../apps/docs/README.md)，将简明规则纳入 apps/AGENTS.md。

## 验收条件

- [x] 明确先识别应用实际框架，仅约束使用 Vben 的目标。保留非 Vben 应用原有方式，存量页面按功能迁移。
- [x] 说明页面与配置职责、命名、API 边界、独立状态、同页多实例及提取条件。示例覆盖真实调用、失败恢复、异步隔离和请求字段过滤，不按行数强制拆分。
- [x] 检查目录、链接、示例与实际导出，记录两端可复现命令及验证结果。回填[变更记录](../../../docs/agents/setup/changes/0005-vben-implementation.md)，注明偏差与原因，未验证项不标记完成。

## Comments

### 2026-12-23 实施与验证

- 基线为 `vben-conventions-integration` 的 `650928a`。初查缺少 `apps/AGENTS.md`，指南仍指向草案，示例含假定的接口和目录。现已发布[仅适用于 Vben 的规则](../../../apps/AGENTS.md)，替换草案和旧示例，保留两端独立运行方式。仅改 Markdown。
- Static Analysis 使用 `python3` 和 `pathlib` 检查规则、前端说明、指南、示例、本工单与变更记录的目录和相对链接。对照两端 `src/hooks/index.ts` 及其导出模块，确认 9 个公开类型与函数一致。按代码块逐一匹配[用户管理示例](../../../apps/docs/examples/user-management.md)与[实际页面](../../../apps/iam-admin/src/views/users/index.vue)，四段全部匹配。`git diff --cached --check` 通过。
- 对照两端 `package.json` 和浏览器入口核对[运行命令](../../../apps/docs/README.md)。两端均在各自根目录安装后执行 `corepack pnpm test`、`corepack pnpm typecheck`、`corepack pnpm build`。[04](04-iam-users.md)记录 IAM 24 项通过，[05](05-file-contract.md)记录 File 13 项通过，两端类型检查和构建通过。已回填变更记录。本工单未重复执行产品测试和构建。

- 已解决。`cff0629` 发布规范和示例，`6464cac` 同步评审修正及复验结果。核对两端 9 个公开导出、运行命令和全部变更文档的相对链接，4 段示例与用户页逐字一致。最终前端测试 IAM 28/28、File 15/15 通过，两端类型检查和生产构建通过。
