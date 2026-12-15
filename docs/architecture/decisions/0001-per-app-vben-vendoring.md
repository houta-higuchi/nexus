# ADR-0001：每个前端应用私有 vendor 一份 Vben 框架

- 状态：已接受
- 日期：2026-12-13
- 关联变更：ARCH-CHG-0001

## 背景

Nexus 的两个管理后台（iam-admin、file-admin）要求基于开源框架 Vben Admin v5 开发。Vben v5 以 Monorepo 形式组织，框架能力（`@vben/*`、`@vben-core/*`）以 `workspace:*` 内部包提供，没有发布为独立 npm 包，也没有官方脚手架。

需要决定 Vben 在 Nexus Monorepo 中的组织和依赖方式。

## 决策

`apps/iam-admin` 与 `apps/file-admin` **各自作为独立的 pnpm workspace 根**，在自己的 `vendor/vben/` 中私有拷贝同一版本的 Vben v5.7.0 源码（packages、internal 子集、backend-mock）。两个应用之间不共享任何前端代码或依赖，也不建立 Nexus 根级 pnpm workspace。

- vendor 源码保持上游原样，不引入私有补丁；来源与升级步骤记录在各 app 的 `vendor/vben/VENDOR.md`。
- 应用自身的业务代码位于 app 根 `src/`，沿用 `apps/web-antd` 的项目结构与 Vben 开发约定。
- SSO 应用不依赖 Vben，保持独立的轻量 Vite 工程。

## 备选方案

1. **apps/ 统一前端 workspace，共享一份 Vben 包**：依赖更省、升级集中，但两个应用与框架耦合在同一 workspace，应用隔离性弱，且与用户明确选择的独立工程方式不符。
2. **将完整 Vben Monorepo 放入 apps/frontend，应用在其内部**：最贴近上游结构，但 Nexus 顶层目录与应用归属不符合 README 约定，且整个仓库被 Vben 结构主导。
3. **每个应用私有 vendor（本决策）**：隔离性最强、单个应用可独立升级，代价是框架源码与 node_modules 重复、依赖安装时间与磁盘占用增加。

## 后果

正面：

- 两个应用可独立升级 Vben、独立调整依赖，互不影响。
- 不引入根级前端 workspace，后端（.NET/Python）与前端边界清晰。
- 单个应用可整体复制/迁移，适合作为企业基线模板。

负面：

- 同一份框架维护两个拷贝，跨应用修复需执行两次。
- 每个应用需独立 `pnpm install`，磁盘占用与首次安装时间增加。
- Vben 上游升级需要逐个应用合并，升级成本高于共享方案。

## 升级方式

1. 记录当前 vendor 来源 tag 与 commit（见各 app 的 `vendor/vben/VENDOR.md`）。
2. 下载目标版本源码，对比 `packages/`、`internal/{node-utils,vite-config,tsconfig,tailwind-config}`、`apps/backend-mock` 的差异。
3. 更新拷入内容与 `pnpm-workspace.yaml` 中必需的配置项（catalog、overrides、allowBuilds 等）。
4. 重新 `pnpm install`，确认 postinstall stub 产物生成，执行 typecheck、build 与 SSO 闭环回归。

## 约束

- 修改 vendor 源码前必须先评估；若确需补丁，必须记录在 VENDOR.md 的"私有补丁"一节，并在安装后重新执行 stub。
- 本决策不阻止将来在明确评估后合并为共享 workspace，但变更需另行创建架构变更记录与 ADR。
