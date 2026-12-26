# 0057 合并主线后补齐 AI 工程登记

## 变更背景

在集成基线 `aa62be91` 上，主线的[全仓部署计划](../../../platform/cicd/changes/0007-inventory.md)发现了 212 个未登记的 AI 入口。`./deploy/nexus plan` 拒绝生成计划，增量分析也无法取得工程归属。

## 变更内容

按开发和验证用途显式登记现有 AI 入口，更新待建项目和[部署说明](../../../../deploy/README.md)。核对 AI 独立改动对[增量分析](../../../platform/cicd/changes/0008-impact.md)的影响，保留新增、缺失入口的拒绝行为。

## 变更范围

功能集成修复。限于本地部署计划的工程登记、增量分析、对应测试、说明和本记录。覆盖 AI 两个 Vue 应用、Node.js 工作区与独立实验、Python 解析与 Runner 实验。

## 不涉及范围

不调整入口发现规则、CI 执行器、费用、服务、节点或交付目标。不构建或签发制品，不连接主机或部署，不改业务实现、授权、ADR 或历史变更。

## 影响分析

无新增依赖。AI 入口仅供隔离开发和验证，未接入上海双机。测试沿用部署工具公开入口。`plan` 核对工程用途与服务归属，`inventory` 核对漏登和缺失，`analyze` 对比本地 Git 提交的验证、构建和重启范围。以上不验证 AI 业务功能、制品可用性或云端状态。

## 最终实施结果

已登记 116 个开发入口和 96 个验证入口，移除对应的待建描述。后续新增入口按[登记步骤](../../../../deploy/README.md)逐项补充。没有增加部署服务、制品或授权。仅修改这些隔离工程时，增量分析原先要求构建全部九种制品，现仅要求部署工具检查。混合改动保留其他工程的验证和交付分析。修改部署登记表本身仍会按既有规则提示重启范围。

- Unit Test 和 Integration Test 先复现漏登和全量构建，再执行 `python3 -m unittest discover -s deploy/tests -v`，62 项通过，无跳过。覆盖独立 AI 改动、混合 SSO 改动、未登记的新 TypeScript 入口及已登记文件缺失。
- Build Verification 通过 `python3 -m compileall -q deploy` 和 `./deploy/nexus plan`，共 437 项登记，保留三个静态站点、五种常驻业务镜像、一种迁移任务和 19 项服务与任务顺序。
- Static Analysis 通过 `sh -n deploy/nexus`、`uvx --offline mypy deploy`、文档目录和本地链接检查。仅本地验证，未运行托管 CI 或发布流程。
