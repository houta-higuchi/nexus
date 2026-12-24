Status: ready-for-agent
Blocked by: None

# 03 验证架构与浏览器边界并补充部署说明

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)约定，扩展现有架构检查，提供可复现的产物验证脚本与部署文档。说明服务资源命名、JSON、只读身份、环境变量、覆盖顺序、重启验证、回退和 Kubernetes 注入方式。

## 不涉及范围

不改前端运行逻辑、IAM API 实现、真实服务夹具或项目 README，不部署生产资源。

## 验收条件

- [x] Static Analysis A7 核对解决方案、项目引用、ABP 模块依赖及 README，验证 Framework 不依赖 IAM，业务层不引入 Nacos。核对公开路由、前端依赖和部署变量映射，禁止浏览器直接接入或经通用接口获取配置。
- [x] Build Verification A8 构建解决方案并发布 IAM API，检查部署示例不含真实凭据。使用测试标记检查浏览器可下载产物中没有地址、凭据或原始配置。
- [x] 与工单 01、02 整合后复验架构检查及产物，记录实际命令与结果。

## Comments

- 工单提交 `17efdc2` 使用 Node 24.19.0 和 pnpm 10.33.4。在三个应用根目录分别执行 `corepack pnpm install --offline --frozen-lockfile`，仓库根目录执行 `node docs/framework/configuration-center/verify-browser.mjs`，再加 `--check-dist` 复查。注入测试标记后，IAM Admin、File Admin 和 SSO 产物分别通过 258、228 和 5 个文件检查。向产物植入测试标记、向部署示例添加密码字段的反例均被拒绝。该提交的 .NET 构建、IAM API Debug 发布及 83 项架构检查通过。
- 集成提交 `2641b5f` 的 89 项架构检查全部通过，包含实际 IAM API 描述。此后仅调整真实服务夹具及说明。`3e264d8` 复验 88 项无需容器的架构检查，构建和发布通过，已比对发布目录中的组件。两次集成的 `apps` 树与 `17efdc2` 一致，复用标记构建产物执行 `--check-dist`，491 个文件均通过。命令、检查范围与完整回归的阻塞项见[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)。
- 2026-12-24 [主线合并验证](../../../docs/framework/configuration-center/changes/0004-main.md)通过。独立架构测试 142 项通过，发布组件一致，三个前端的 491 个文件复查通过。
