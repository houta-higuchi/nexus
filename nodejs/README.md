# Nexus 企业 AI 助手 · NestJS 后端

这里是 Nexus 的 Node.js 工作区。使用 TypeScript、NestJS 和 Fastify 承载 AI 服务，计划以 Pi Agent Core 驱动主 Agent。首个正式里程碑是从 File Admin 选择文件提问，并通过回答中的引用打开对应版本的原文。

**当前状态**　Phase 0 的合成查询由 `services/ai-api` 装配 `modules/probe`。仅监听本地回环地址，未接入真实 IAM、File、模型或数据库。

## 从哪里开始

| 要做的事 | 入口 |
| --- | --- |
| 了解模块职责、授权和依赖 | [总体架构](../docs/ai/architecture.md) · [架构取舍](../docs/ai/adr/0001-runtime.md) |
| 新增 NestJS 模块、接口或工具 | [本目录开发规范](AGENTS.md) · [仓库规范](../AGENTS.md) |
| 理解提问、等待和恢复 | [会话设计](../docs/ai/assistant/design.md) · [运行时](../docs/ai/agent-runtime/design.md) · [接口草案](../docs/ai/assistant/openapi.yaml) |
| 规划开发与验收 | [开发规格](../.scratch/ai-assistant/spec.md) · [分阶段验收](../docs/ai/assistant/tasks.md) |

## 代码放在哪里

以下是工作区目录约定，随实际功能逐步创建。

| 目录 | 职责 |
| --- | --- |
| `services/` | 装配 API、Worker 和迁移宿主。API 使用 NestJS 与 Fastify |
| `modules/<业务>/core/` | 按业务用例组织实现，管理模块自己的数据与规则 |
| `modules/<业务>/contracts/` | 有跨模块消费者时提取公开接口、DTO、运行时 Schema 和业务错误 |
| `packages/` | 存放 Agent Runtime、Tool SDK 等可复用技术组件 |

例如，增加“按版本读取手册”时，Knowledge 负责读取用例。HTTP 控制器和 Agent 工具都调用该用例，宿主负责注入 File 客户端和当前执行所需的可信上下文。日后将 Knowledge 拆出部署时，调用方仍依赖同一公开契约。

## 本地开发与验证

在本目录使用 Node.js 24.19.0 和 pnpm 10.33.4。使用 nvm 时运行 `nvm use`，使用 Corepack 时运行 `corepack enable`。工作区锁定 TypeScript 5.9.3、NestJS 12.7.6、Fastify 5.12.10。Pi Agent Core 和 Pi AI 使用 `@earendil-works` 下的 1.11.0，当前仅作为根开发依赖锁定，使用时由适配包直接声明。

干净检出后执行以下命令。类型检查和测试依赖构建生成的声明及 JS 文件。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/probe-contracts build
pnpm --filter @nexus/probe-core build
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
pnpm start
```

在另一个终端发起查询。应返回 `{"code":"E001","limitCelsius":75}`。编号为 E 加三位数字，样本外的编号返回空上限。仅用于本地装配验证。

```sh
curl -fsS -H 'content-type: application/json' -d '{"code":"E001"}' http://127.0.0.1:3000/probe
```

- `pnpm build` 先执行依赖检查，再按包关系构建。单包 `build` 使用 `tsc -b`，会按工程引用补建依赖。
- `pnpm test` 运行所有包和依赖规则样例。单独运行契约或实现的单元测试可使用 `pnpm --filter @nexus/probe-core test` 等命令。宿主 HTTP 装配测试用 `pnpm --filter @nexus/ai-api test`，需要能绑定本地随机端口。
- 新包使用独立 `package.json`、`tsconfig.json` 和 `src/`，通过 `exports` 的根入口公开编译产物。沿用示例包的 `build`、`typecheck`、`test` 脚本，内部依赖同时登记 `workspace:*` 与 `references`。静态检查按上表目录发现包，结合 dependency-cruiser 的编译前依赖图检查源码与清单。
