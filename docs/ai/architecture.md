# Nexus 企业 AI 助手架构

**[指定文件问答](assistant/changes/0099-integration.md)已通过隔离验收。** [Node.js 后端](../../nodejs/README.md)、[助手](../../apps/ai-assistant/README.md)和[管理后台](../../apps/ai-admin/README.md)已在隔离合成环境联合验证。选择设备手册 V3 后，断线、重启 Worker 并发布 V4，仍可从回答中的 75℃ 定位到 V3 第 32 页。用户可另开会话查询最新版，材料缺失时会收到缺证说明。

[个人会话](assistant/sso.md)与 [AI Admin 只读目录](assistant/changes/0058-33-sso.md)已在隔离环境验证真实 SSO 和双重授权。AI 经 IAM 委派访问真实 File 的启动、逐版本授权与[原件下载](assistant/changes/0089-original-download.md)已通过隔离文本联调。[文字层 PDF](assistant/changes/0088-pdf-preview.md)在隔离环境沿用同版问答，单页预览由 File 独立核权。[独立验收范围](assistant/tasks.md)为指定的文字层 PDF、TXT 和 Markdown。没有接入企业资料或生产模型。[来源同步](assistant/changes/0080-source-reconciliation.md)仅通过单租户隔离验证。完整 Phase 2 尚需完整混合检索等专项。私有附件和动态计算在生产保持关闭，报告文件生成暂缓。

[需求与决策索引](assistant/requirements.md) · [阶段与自动化验收](assistant/tasks.md) · [术语](GLOSSARY.md) · [跨模块变更记录](assistant/changes/0001-architecture.md) · [可编辑架构图](../excalidraw/ai-platform.excalidraw)

## 助手客户端

PC 与 [H5](assistant/h5.md) 在同一 Vue 工程中交付，共用 URL、IAM 应用、会话和任务。两套视图按可用宽度切换，AI Admin 保持独立。首个正式里程碑同时验收桌面文件问答和手机接续、核验原文。H5 首期输入限文本，可选择已有文件或知识库。

## 系统如何回答一个问题

1. [Assistant](assistant/design.md) 用短期启动上下文承接 File 选择，经 SSO 和资源复核后固定文件版本。消息属于会话的一条分支，一次提交产生一次执行实例。
2. [运行时](agent-runtime/design.md) 创建 Pi Agent。[上下文管理器](context/design.md) 组装当前目标、历史和允许的能力。[Model](model/design.md) 根据用途、预算、能力和本轮数据范围决定允许的模型部署。
3. Pi 可自主多轮选择工具。需要文件时，[Tool](tool/design.md) 适配器验证调用并进入 [Knowledge](knowledge/design.md)。解析尚未完成时保存等待状态，释放实例。任务完成后重新鉴权，恢复原请求。
4. 工具返回来源描述，平台登记[证据](assistant/evidence.md)。模型输出引用标记，服务端校验并生成可见段落。客户端通过[会话与事件契约草案](assistant/openapi.yaml)取得受控结果，可从指定版本核验原文。
5. [Evaluation](evaluation/design.md) 通过运行记录定位问题。后续启用的 [Memory](memory/design.md) 在独立授权范围内提取记忆。二者均不能改变当时的证据。

**扩展示例**　用户只问上位机近七天是否异常时，设备服务可发布有范围限制的查询和诊断 Tool，返回业务数据和计算依据。仅当需要核对维修手册时才调用 Knowledge。代码可确定的规则留在设备服务。新分析方法可写成 [Skill](skill/design.md)，探索性计算可调用 [Sandbox](sandbox/design.md)。该例说明扩展方式，设备服务和采集协议不在首个里程碑内。

## 模块、依赖与宿主

| 所有者 | 独立维护的数据和规则 | 向外提供 |
| --- | --- | --- |
| Assistant | 助手配置、会话树、Run、证据和生成物关系 | 提问、控制、恢复和核验 |
| Knowledge | 知识来源、成员关系、解析结果、索引和批量清单 | 查询、读取、处理状态与来源描述 |
| Memory | 各作用域记忆、候选、修订、失效 | 有效记忆检索和用户管理 |
| Tool | 工具目录、版本、授权策略与可用性 | 发现、调用、结果和来源描述 |
| Skill | 指令、参考资源、模板、发布版本 | 受控目录与按需加载 |
| Model | 部署、路由、预算、用量记录 | 推理、向量化、重排等用途契约 |
| Evaluation | 反馈、失败案例、样本与对比结果 | 评测与问题定位 |

Node.js 使用 TypeScript、NestJS、Fastify 与独立 pnpm workspace。[工程规范](../../nodejs/AGENTS.md)限定包引用。模块按功能独立构建、测试、迁移，先共享 PostgreSQL 数据库并隔离 Schema。AI API、Worker 和迁移入口按需装配，允许先合并部署。Pi、Tool SDK 和外部客户端是技术组件。受信任的 Sandbox Runner 与动态代码执行环境隔离于 API 和普通 Worker。

宿主将 Knowledge 等模块的能力适配为 Tool，将 Model 的流式调用适配为运行时端口。依赖方向从各业务实现指向所需公开契约或技术组件。Tool 不导入具体业务模块实现，Evaluation 通过公开事件和查询契约消费运行数据。业务关系与编译依赖分别检查。

## 真实数据接入的先决条件

[File 智能识别协作设计](../file/recognition/design.md)拟复用 Knowledge 的指定版本解析、Model 的用途和预算控制、Agent Runtime 的受限探索以及 Evaluation 的回归评测。日常提取由固定用例执行。AI 只提供候选与证据，File 控制方案和标签生效。新增用途与契约待评审，不在现有问答验收范围内。

| 边界 | 仓库已有依据 | 已验证的范围与待办 |
| --- | --- | --- |
| IAM | [SSO 与应用准入](../iam/login/requirements.md)、[统一授权接入指南](../iam/authorization/integration.md)、[授权验收计划](../iam/authorization/tasks.md) | [同版授权](assistant/changes/0079-same-version-access.md)与[逐环节撤权](assistant/changes/0094-revocation-t10.md)已在隔离环境覆盖在线委派、索引机器和代用户任务。实际接入仍需按目标环境核对清单、执行器和授权 |
| File | [传输接口](../file/upload/openapi.yaml)、[目录及标签](../file/organization/openapi.yaml)、[预览](../file/explorer/openapi.yaml) | [逐版许可](../file/authorization/version-grants.md)、[短期启动](assistant/file-launch.md)和[来源对账](assistant/changes/0080-source-reconciliation.md)已通过隔离联调。[本人私有附件](assistant/changes/0110-30-real.md)与[稳定清单](assistant/changes/0109-40-real.md)已分别通过受控隔离联调，生产仍关闭。AI 不直接访问 File 数据库或存储 |
| 运行基础 | [可观测性设计](../framework/observability/design.md)、[配置部署](../framework/configuration-center/deployment.md) | 验证 Node 服务实际接入。部署引导和密钥按环境配置，AI 管理数据通过业务版本发布，不能假设 Nacos 已提供热加载 |

每次独立受保护操作采用 [IAM 的授权快照语义](../iam/authorization/requirements.md)。把任务恢复、独立工具调用、候选送重排、送模型、交付引用、历史读取和下载建模为各自的受控入口，逐次确认当前有效范围。单次已通过的操作按该快照完成。缓存、索引、历史会话和后台任务身份不能补足用户权限。权限无法确认时停止交付受保护数据。开发可用隔离样本并行推进。

## 架构取舍

- [ADR 0001 运行技术栈和拆分方式](adr/0001-runtime.md)
- [ADR 0002 授权与证据边界](adr/0002-evidence.md)
- [ADR 0003 执行恢复和隔离计算](adr/0003-execution.md)

评审确认的是职责、原则和分期。本文配套的接口字段、事件载荷、物理存储映射和评测参数仍是设计建议，实施前通过相应契约评审与自动化验证。
