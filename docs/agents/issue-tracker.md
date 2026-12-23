# 任务管理规范

本项目使用本地 Markdown 管理开发规格（Spec）和工单（Ticket）。技能要求发布时，将内容写入本地文件，不创建 GitHub Issue。

## 目录与操作

- 每个功能按需创建 `.scratch/<module>-<feature>/`，例如 `.scratch/iam-login/`。长期业务文档仍保存在 `docs/<module>/<feature>/`。
- 发布规格时写入功能目录下的 `spec.md`。发布工单时每项单独写入 `issues/<NN>-<slug>.md`，按依赖顺序从 `01` 开始编号。
- 获取工单时按路径读取，或在当前功能的 `issues/` 中按编号查找。不同功能的同一编号互不关联。
- 工单开头用 `Status:` 记录[分类标签](triage-labels.md)，用 `Blocked by:` 列出前置工单编号，无依赖时填 `None`。在正文列出可验证的验收条件，在末尾的 `## Comments` 下追加讨论记录。

## Wayfinder 决策任务

- 将决策地图写入 `.scratch/<effort>/map.md`，每个问题单独写入同目录下的 `issues/NN-<slug>.md`，从 `01` 编号。
- 用 `Type:` 标记 `research`、`prototype`、`grilling` 或 `task`，用 `Blocked by:` 列出前置编号。决策任务使用独立的认领和解决状态。
- 从未认领、未解决且全部前置任务均为 `resolved` 的问题中选择编号最小者。开始前写入并保存 `Status: claimed`。
- 解决后将答案追加到 `## Answer`，设置 `Status: resolved`，再将结论摘要和工单链接加入地图的 `## Decisions so far`。
