Status: ready-for-agent
Blocked by: 34, 36

# 38: Skill 发布与调用

**What to build**

导入或编辑技能，检查依赖、发布并在会话中调用。

Phase 3 · 规格用户故事 57、58、59 · 验收 T18

**不涉及范围**　执行包内脚本、自动发布草稿或使用技能代替业务证据。

## 验收条件

- [x] Unit Test · 校验标准技能包的名称、元数据、引用范围和资源类型，越界路径、缺失必需工具和执行脚本请求均被拒绝。
- [x] Integration Test · 内置 Git 包随部署登记，后台可受控导入或编辑独立草稿。测试并发布到指定助手后才可供会话使用。
- [x] Integration Test · 在故障提问中加载技能并调用所需授权工具，答案引用实际材料。未绑定助手不能发现该技能，技能指令不能扩大工具权限。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

从 `74b1b16` 开始，快进至 `0d54297` 复用工单 28 的设备证据，最终按 `551520b` 验证。见[实施记录](../../../docs/ai/assistant/changes/0042-38-skill-release.md)和[技能包约束](../../../docs/ai/skill/design.md)。

在 nodejs/ 使用 Node 24.19.0 和 pnpm 10.33.4 冻结安装后，按以下命令复现本票范围。

```sh
for pkg in modules/skill/core modules/assistant/core services/ai-api; do node_modules/.bin/tsc -b "$pkg"; done
node --test --test-concurrency=1 --test-isolation=none modules/skill/core/test/*.test.mjs modules/assistant/core/test/{personal,evidence}.test.mjs services/ai-api/test/{skills,assistant-releases,tool-release,comparison}.test.mjs
node scripts/check-deps.mjs
for pkg in modules/skill/core modules/assistant/core services/ai-api; do node_modules/.bin/tsc -p "$pkg" --noEmit; done
```

Node 范围测试 17 项通过。管理入口测试覆盖复制内置文件、超过 1 KiB 的导入、修改后重测、绑定与历史隔离。会话入口经 Pi 实际调用设备工具，核验了 76℃ 的来源和撤权后拒绝打开引用。分别在 apps/ai-admin 和 apps/ai-assistant 冻结安装后运行 `node --test test/tools.test.mjs` 和 `node --test test/skills.test.mjs`，两个 Chrome 场景、两应用类型检查与构建通过。

真实 IAM 与真实业务数据联调 **BLOCKED**，本票只使用隔离合成样本。未配置 ASSISTANT_TEST_DB，另有一项工单 36 的持久任务恢复回归跳过，不计为通过。技能组合与版本治理留给工单 39。
