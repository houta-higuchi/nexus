# Nexus Node.js 与 NestJS 后端规范

适用于 `nodejs/` 内的 TypeScript 服务。先读[仓库规范](../AGENTS.md)、[工作区说明](README.md)和[AI 架构](../docs/ai/architecture.md)。按[实施计划](../docs/ai/assistant/tasks.md)逐项引入，不预建空包。

## 边界与装配

- 使用独立 pnpm workspace。内部包显式声明 `workspace:*` 依赖。每个包有自己的 package.json、tsconfig、测试和公开入口。通过 TypeScript Project References 表达构建依赖，用 package.json 的 exports 限定公开子路径。禁止跨包相对路径、指向其他包源码的别名及深层导入。
- `services/` 是部署宿主。AI API 使用 NestJS、Fastify，负责注册模块、身份接入、协议、配置和启动。Worker 按任务装配，迁移宿主按模块选择迁移。宿主不得承载业务规则，模块和技术组件不得依赖宿主。
- `modules/<业务>/core` 按用例组织，例如 Knowledge 下按 documents、indexing、retrieval 分组。HTTP、消息、Tool 适配器调用同一用例。持久化、网络客户端等外部依赖在边界注入。需要跨模块消费时提取 `contracts` 包，导出可序列化 DTO、运行时 Schema、业务错误与接口。仅装配宿主引入别的模块的实现。跨栈 HTTP 以 OpenAPI YAML 为准。
- `packages/` 只放有复用价值的技术组件。Agent Runtime 提供模型调用、工具执行和事件接收端口，宿主注入适配器。禁止它反向引用任一业务模块。Pi 的消息、模型和事件类型仅在适配层使用。普通逻辑优先函数或工厂，通过 NestJS Provider 显式装配，避免用全局容器查找隐式依赖。
- 每模块独立 PostgreSQL Schema、迁移、数据访问与最小权限角色。禁止跨模块外键、直接查表、共享 ORM 实体。跨模块变更优先本地事务加幂等消息，明确定义失败恢复路径。不得将远程调用包在长数据库事务中。

## NestJS 开发约定

- **模块装配**　宿主根模块选择要启用的业务模块和适配器。业务模块只导出消费者需要的 Provider，仓储、ORM 实体和内部服务留在模块内部。跨模块依赖通过公开契约和宿主绑定解决。
- **依赖注入**　类通过构造函数声明依赖。TypeScript 接口没有运行时值，需要注入时用显式 Token 绑定实现。使用工厂组装纯函数、外部客户端和 Pi 适配器，便于集成测试替换模型和外部服务。
- **HTTP 入口**　Controller 负责参数接收、调用用例和响应映射。通过 Pipe 或等价的运行时 Schema 校验输入。Guard 检查入口资格，业务用例仍须复核操作和资源范围。Fastify 请求与响应对象留在传输层。
- **共享用例**　Controller、消息消费者和 Tool 适配器调用相同的业务用例。当前主体、资料范围、预算与取消信号由受信入口传入。Worker 恢复任务时重新建立执行身份，不能沿用已经结束的 HTTP 请求。
- **并发隔离**　单例 Provider 不保存当前用户、消息历史、工具集合快照或活跃 Agent 实例。每次活跃执行按需创建 Agent，等待或结束时释放。用两个并发用户的集成测试检查上下文和事件隔离。
- **异常与事件**　统一在传输边界把业务错误映射为公开响应。SSE 建连后通过受控事件告知执行状态，禁止把异常堆栈或原始模型输出直接写入事件流。断开订阅与取消任务分别处理。

## 执行与安全

- 启用 TypeScript 严格检查。在 HTTP、队列及模型输出边界校验类型、大小和取值。区分可重试错误、业务拒绝、权限不可确认和结果未知。用可取消的异步调用、有限并发、截止时间和幂等键。CPU 密集的解析交给受控 Worker。
- 身份、授权、数据级别和预算由可信宿主传递。尚未接通 IAM 的路径只用隔离合成数据。禁止转发任意模型指定的 URL、注入凭据或将提交者 ID 当作委派证明。通过 [Model](../docs/ai/model/design.md) 统一治理模型外发。
- 按 [Runtime](../docs/ai/agent-runtime/design.md) 持久化任务边界。事件回放重新鉴权，禁止将未校验的受保护文本直接推到 UI。追踪遵循[可观测性规范](../docs/framework/observability/design.md)，默认不记录问题原文、正文、模型载荷、向量、敏感参数、密钥或令牌。
- 动态代码仅交给[独立计算环境](../docs/ai/sandbox/design.md)。API 和通用 Worker 不持有容器管理权限。

## 测试与交付

初始化工作区时在本目录 README 登记 Node.js 与 pnpm 版本、实际安装、构建、类型检查、静态依赖检查和测试命令。工程存在前相应验证为 BLOCKED。受影响包独立构建，并验证最小宿主装配。测试只使用仓库允许的四类，具体见[验收矩阵](../docs/ai/assistant/tasks.md)。

静态检查用 dependency-cruiser 配合清单和导出入口检查拒绝循环依赖、跨域实现引用、契约泄漏及反向依赖。用失败样本验证规则有效。单元测试使用受控模型和时钟。集成测试覆盖真实适配边界、版本变化、撤权、重试、恢复和取消，不以模型逐字复述作为断言。
