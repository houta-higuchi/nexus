Status: ready-for-agent
Blocked by: 38

# 39: Skill 组合与版本治理

**What to build**

按需加载多项技能，缺依赖、回滚与紧急停用即时受控。

Phase 3 · 规格用户故事 57、58、59 · 验收 T18、T23

**不涉及范围**　递归执行技能、自动生成并发布新技能和流程编排器。

## 验收条件

- [x] Integration Test · 组合显式指定与按需匹配的两个技能，实际请求先加载指定方法，资源按需读取，重复材料不重复计入上下文。
- [x] Unit Test · 可选依赖缺失时标明降级，必需依赖或授权失效时停止相关步骤，未解决的方法冲突提示澄清。
- [x] Integration Test · 发布并回滚后新执行加载目标版本，活动执行保留已用版本记录，紧急停用后续步骤不能继续加载，覆盖 R6 停用场景。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `ddbf675`。见[实施记录](../../../docs/ai/assistant/changes/0043-39-skill-composition.md)与[触发、资源和版本规则](../../../docs/ai/skill/design.md)。按 nodejs/README.md 用 Node 24.19.0 与 pnpm 10.33.4 冻结安装后在 nodejs/ 执行。

```sh
set -e
for p in modules/skill/core modules/assistant/core services/ai-api; do node_modules/.bin/tsc -b "$p"; done
node scripts/check-deps.mjs
for p in modules/skill/core modules/assistant/core services/ai-api; do node_modules/.bin/tsc -p "$p" --noEmit; done
node --test --test-isolation=none --test-concurrency=1 modules/skill/core/test/*.test.mjs modules/assistant/core/test/{evidence,personal}.test.mjs services/ai-api/test/{skills,assistant-releases,tool-release,multi-turn,assistant,memory}.test.mjs
```

40 项通过。实际 Pi 发送端口显示指定方法在前，命中的同一清单只计一次，无关资源不外发。未解决冲突直接澄清，撤权终止调用。模型执行中回滚不改变已用版本，停用后立即恢复仍中止旧执行，Run 保留原版本。未配置 ASSISTANT_TEST_DB，跳过一项持久助手恢复回归。

在 apps/ai-admin/ 冻结安装后执行 `node --test --test-isolation=none test/tools.test.mjs`、`node_modules/.bin/vue-tsc --noEmit`、`node_modules/.bin/vite build`。Chrome 覆盖两次发布、回滚与停用。静态依赖、文档链接、OpenAPI YAML 解析和本地引用检查通过。仅合成数据，真实 IAM 与业务系统联调 **BLOCKED**。

合入 `6ad8b4b` 后保留工单 37 的模型绑定与记忆准备顺序，技能冲突在模型调用前澄清，降级提示在记忆准备后发送。复跑上述范围，并在 Node 测试命令中加入 `services/ai-api/test/model-admin.test.mjs`。46 项通过，同一项 PostgreSQL 回归跳过。三个包构建、类型与依赖检查、AI Admin 的 Chrome 测试、类型检查和构建均通过。
