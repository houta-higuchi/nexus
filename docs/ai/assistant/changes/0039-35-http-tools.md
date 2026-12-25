# 0039 受信 HTTP 查询工具

## 变更背景

基线 `fce02a7`。[工单 35](../../../../.scratch/ai-assistant/issues/35-http-tools.md)在[工具发布](0038-34-tool-releases.md)基础上支持受信设备服务的只读 OpenAPI 操作。

## 变更内容

按 [T17](../tasks.md) 和[已确认入口](0002-spec.md)开展 Integration Test。AI Admin 浏览器和管理 HTTP 验证操作选择、导入、测试审核发布和差异提示。个人会话 HTTP、受控 Pi 模型和回环 HTTP 设备服务核对实际出站范围、映射和投影。通过已发布工具的公开执行入口注入上游故障，验证协议、预算和拒绝。局限为隔离合成身份、设备与模型。Build Verification 和 Static Analysis 覆盖构建、类型、依赖、契约和文档。

## 变更范围

Tool Core、AI API 装配、AI Admin 能力目录、相应测试、接口与文档。

## 不涉及范围

任意 URL、全量 API 开放、写入、生产 IAM、跨机同步、通用 OpenAPI 生成器。

## 影响分析

复用既有工具目录和发布策略。Tool Core 直接声明工作区锁文件已有的 yaml 解析器，仅读取受信服务的限长接口说明。默认未配置服务时关闭导入。宿主配置限定可选操作、映射、凭据引用与可选字段，模型只提交资源编号。

## 最终实施结果

按[工单命令](../../../../.scratch/ai-assistant/issues/35-http-tools.md)完成冻结安装和范围验证。新增测试先后发现管理入口缺失、部分结果未区分、上游差异未标示、字符串可能回显凭据和浏览器选项未联动。接入后五项 HTTP Integration Test 与 Chrome 管理场景通过。AI Admin、Tool Core、AI API 的构建、类型检查及后端依赖检查通过。后端两包共 106 项通过，23 项因未配置隔离 PostgreSQL 和独立 Runner 跳过，均为本票之外的回归项。管理 OpenAPI YAML 解析、10 处引用、6 个唯一操作、相对链接和变更目录通过。

本票仅接入内联设备查询，参数映射由宿主白名单指定。受信接口说明变更需管理员重新读取，未配置自动轮询。管理演示的接口实现随进程退出释放。真实 IAM 委派与生产服务验证 **BLOCKED**，缺少授权及业务凭据。仅使用隔离合成数据。

合入集成 `8a176f8`，保留反馈审核与隔离评测入口。在 nodejs 执行 `node node_modules/typescript/bin/tsc -b services/ai-api`、`node scripts/check-deps.mjs` 和 `node --test --test-isolation=none services/ai-api/test/{admin,http-tools,tool-release,feedback,retrieval}.test.mjs`，复验 27 项全部通过。复核 35 条文档链接和 OpenAPI 本地引用通过。
