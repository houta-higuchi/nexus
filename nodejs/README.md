# Nexus 企业 AI 助手 · NestJS 后端

这里是 Nexus 的 Node.js 工作区。计划用 TypeScript、NestJS 和 Fastify 承载 AI 服务，以 Pi Agent Core 驱动主 Agent。首个正式里程碑是从 File Admin 选择文件提问，并通过回答中的引用打开对应版本的原文。

**当前状态**　目录中只有开发文档。尚未创建 pnpm 工作区、应用入口、依赖清单或测试工程，暂时没有可运行的服务。

## 从哪里开始

| 要做的事 | 入口 |
| --- | --- |
| 了解模块职责、授权和依赖 | [总体架构](../docs/ai/architecture.md) · [架构取舍](../docs/ai/adr/0001-runtime.md) |
| 新增 NestJS 模块、接口或工具 | [本目录开发规范](AGENTS.md) · [仓库规范](../AGENTS.md) |
| 理解提问、等待和恢复 | [会话设计](../docs/ai/assistant/design.md) · [运行时](../docs/ai/agent-runtime/design.md) · [接口草案](../docs/ai/assistant/openapi.yaml) |
| 规划开发与验收 | [开发规格](../.scratch/ai-assistant/spec.md) · [分阶段验收](../docs/ai/assistant/tasks.md) |

## 代码放在哪里

以下是工程初始化后的目录约定，随实际功能逐步创建。

| 目录 | 职责 |
| --- | --- |
| `services/` | 装配 API、Worker 和迁移宿主。API 使用 NestJS 与 Fastify |
| `modules/<业务>/core/` | 按业务用例组织实现，管理模块自己的数据与规则 |
| `modules/<业务>/contracts/` | 有跨模块消费者时提取公开接口、DTO、运行时 Schema 和业务错误 |
| `packages/` | 存放 Agent Runtime、Tool SDK 等可复用技术组件 |

例如，增加“按版本读取手册”时，Knowledge 负责读取用例。HTTP 控制器和 Agent 工具都调用该用例，宿主负责注入 File 客户端和当前执行所需的可信上下文。日后将 Knowledge 拆出部署时，调用方仍依赖同一公开契约。

## 本地开发与验证

Phase 0 的首项工作是让一个合成请求穿过最小 NestJS 宿主、公开契约和业务实现，并验证非法跨包引用会被拦截。真实 IAM 与 File 授权尚未接通时使用隔离合成数据。

初始化工程时在此登记锁定的 Node.js 与 pnpm 版本、运行前提，以及从本目录实际验证过的安装、启动、构建、类型检查、依赖检查、单元测试和集成测试命令。当前缺少工程，相关验证为 **BLOCKED**。
