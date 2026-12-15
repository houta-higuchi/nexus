---
name: change-management
description: 管理 Nexus 项目的功能变更、模块设计变更和架构变更。当新增需求、修改现有功能、调整模块设计或变更系统架构时使用。
disable-model-invocation: true
---

# Change Management

## 1. 目标

确保所有项目变更都有完整记录，避免破坏现有实现、架构决策和历史设计。

## 2. 变更分类

- 功能变更：归属于对应 Module 下的 Feature。
- 模块设计变更：归属于受影响 Module 下的相关 Feature；涉及多个 Feature 时，建立专门的变更 Feature。
- 架构变更：记录在 `docs/architecture/changes/`。

## 3. 执行流程

1. 理解用户提出的变更需求。
2. 阅读相关 Feature、Module 和 Architecture 文档。
3. 判断变更类型和影响范围。
4. 创建变更记录目录。
5. 使用 `templates/change-record.md` 创建变更记录。
6. 完成影响分析和设计方案。
7. 等待必要的人工审批。
8. 根据批准的方案拆分并执行任务。
9. 完成测试和回归验证。
10. 更新当前有效文档。
11. 在变更记录中填写最终实施结果。

## 4. 执行约束

- 不得跳过变更记录。
- 不得擅自扩大变更范围。
- 不得无理由推翻现有设计。
- 不得擅自修改已批准的架构决策。
- 实际实施与原计划不一致时，必须记录原因。
- 未完成验证的变更不得标记为已完成。

## 5. 模板

创建变更记录时，必须读取并使用：

`templates/change-record.md`

不得自行省略变更背景、变更内容、变更范围、影响分析和最终实施结果。