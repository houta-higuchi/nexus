# 0038 工单 34 工具发布与生命周期

## 变更背景

基线 `2fee49b`。[工单 33](0037-33-capability-directory.md)提供只读目录。[工单 34](../../../../.scratch/ai-assistant/issues/34-tool-release.md)要求经测试和授权发布 Local 工具、回滚并在旧实例恢复后保留人工停用。

## 变更内容

沿用[公开入口](0002-spec.md)和 [T17](../tasks.md)。Integration Test 从管理 HTTP 与浏览器验证管理授权、测试、审核绑定、发布与回滚，不能证明生产 IAM。通过个人会话 HTTP 与 Pi 验证同会话下一次请求及越权拒绝。通过 Local 部署、心跳、重启及发现调用入口验证版本隔离和停用，局限为单机合成实例。Build Verification 和 Static Analysis 检查构建、类型、依赖方向和文档。

## 变更范围

Tool、AI API、个人会话的可选维修助手装配、AI Admin、契约、运行文档和相关测试。

## 不涉及范围

不接入 HTTP 导入、真实业务资料、生产 IAM、通用工作流及高风险操作。不修改已批准 ADR。

## 影响分析

沿用现有包依赖和 Runtime 公开接口。合成原型用 Node 内置 SQLite 保存本机发布修订和实例租约，不新增包，不改变模块目标 PostgreSQL 方案。宿主通过受信配置提供可绑定范围和测试数据。

## 最终实施结果

联调前快进到 `c04e87d`，复用工单 13 的工具提供接口。宿主用 [catalogToolChat](../../../../nodejs/services/ai-api/src/catalog-tools.ts) 在每次自动范围提问时按会话主体、助手和 Run 重新发现。维修助手另需 `Assistant.Repair`。既有模型执行逻辑不变。

[发布规则](../../tool/design.md)要求所有目标版本显式审核绑定，包括兼容更新与回滚，避免待发布范围隐式继承。管理员测试走隔离的合成样本和同一执行入口。每次变更核对工具修订并记录操作者。紧急停用后，部署、心跳及旧声明都不能绕过开关。[单机登记适配器](../../../../nodejs/modules/tool/core/src/local-registry.ts)用 SQLite 连接和实例租约验证重启、版本共存和修订冲突。未传适配器时仍是进程内目录。

按[工单复现命令](../../../../.scratch/ai-assistant/issues/34-tool-release.md)在 Node.js 24.19.0、pnpm 10.33.4 执行冻结安装。新增测试先后暴露缺失的管理接口、共享登记、发布按钮与会话工具适配器，接入后各项通过。Tool、Assistant、AI API 独立构建、类型、依赖检查及 46 项测试通过。Markdown 相对链接、功能目录与 OpenAPI YAML 解析及内部引用检查通过。AI Admin 类型、构建与 Chrome 集成测试通过。浏览器测试启动回环服务并使用独立临时登记文件，验证发布、回滚、停用和刷新。

真实 IAM **BLOCKED**。尚无管理应用注册、授权凭据。仅覆盖本票的合成 Local 工具范围，未验证生产 PostgreSQL、多机路由或业务授权。HTTP 工具另由工单 35 实施。

合入 `2c9e1e8` 的工单 15 后保留多轮合成查询与发布两套装配。合并 README、设计、公开导出和手册类型导入。会话适配器按 Run 建立执行入口，每轮重新发现。合入后重建受影响包，依赖检查与管理、工具、个人会话和多轮查询 21 项回归通过。复跑 AI Admin 的 `corepack pnpm test`，Chrome 发布场景通过。
