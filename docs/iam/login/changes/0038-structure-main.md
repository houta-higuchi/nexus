# 0038 合并 .NET 工程整理与 Vben 用户管理改动

## 变更背景与范围

将已验收的 dotnet-structure-integration（b067117）合入本地 main（8017cf8）。本次为工程重构集成，沿用两侧已确认的设计。范围为集成分支内容和 IAM 密码重置浏览器测试冲突。

## 变更内容与影响分析

合并双方提交，沿用 Authentication 目录、命名空间和测试夹具引用，保留 main 按对话框与按钮角色定位 Vben 弹窗的操作。用合并后的前端产物检查调用兼容性，核对解决方案、架构及浏览器回归。原 .NET 类型名称变更的兼容影响见 0028 和 0031。

## 不涉及范围

不调整产品功能、身份认证策略、数据库结构或部署环境，不合入其他并行工作分支，不推送远程。

## 最终实施结果

- 唯一冲突为 RecoveryBrowserTests.cs 的两项 using 引用，已同时保留 Playwright 和 Fixtures。相对 main，apps 下仅四份 README 更新宿主路径。相对集成分支，aspnet-core 下仅密码重置测试适配了弹窗。
- 分别在 sso、iam-admin、file-admin 执行 corepack pnpm build，三个应用均构建成功。aspnet-core 下还原后执行 dotnet build Nexus.slnx -m:1 --no-restore，0 警告、0 错误。
- 使用 NEXUS_BROWSER=1 执行合并专项。四份 TRX 共 118 项通过，0 失败、0 跳过。覆盖应用 20 项、领域 10 项、持久化 2 项、集成工程 86 项（架构检查、用户管理、密码重置、在线会话和网关交付）。本次未重跑完整 157 项。测试完成后外层 zsh 脚本对只读变量赋值报错，已解析四份原始报告核实所有用例均通过。
- 暂存差异检查通过，核对合入文档 402 个本地链接，无失效路径。
