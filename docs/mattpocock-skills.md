# Matt Pocock Skills 使用指南

这份指南面向在 Nexus 中使用 Codex 的开发者。按任务选择一个技能即可。只想讨论设计时，可以直接从 `grilling` 开始，无需先配置工单系统。

## 第一次使用

在对话框中输入技能名、任务范围和期望产出。下面的提示词可以直接复制。

```text
$grilling 我准备给 IAM 用户列表增加手机号搜索。请先查看现有列表实现，
然后一次问我一个影响验收的问题。最后整理已确认的规则和未决项，暂不修改文件。
```

如果当前客户端没有显示该技能，可以显式指定本机文件作为参考。先确认文件存在，且客户端能读取它。例如：

```text
请读取 ~/.codex/skills/grill-me/SKILL.md，按其中的访谈方法帮我推敲
手机号搜索方案。只讨论设计，不写文件。
```

手动读取可以复用说明，但不会自动提供工单权限、后台代理或 Claude Code 钩子。其他开发者克隆 Nexus 后，仍需在自己的环境安装所需技能。可在 Codex 中请求「使用 skill-installer 从 https://github.com/mattpocock/skills 安装 skills/engineering/tdd」。

## Nexus 常见任务

### 排查故障

```text
$diagnosing-bugs 本地登录成功后偶尔又回到 SSO。范围限定在 apps/sso 和
apps/iam-admin。先梳理跳转链路，列出可区分各个假设的观测点。
给出最小复现步骤和证据，暂不改代码，避免输出令牌或 Cookie 值。
```

确认根因和预期行为后再考虑 `tdd`。如果现有信息不足以复现，先补充运行环境、操作步骤和脱敏日志。

### 从需求到实现

1. 用 `grilling` 明确搜索规则，例如空输入、前后空格和匹配方式。
2. 若涉及新的模块边界，用 `codebase-design` 讨论接口。若仅增加现有查询条件，可跳过。
3. 将确认过的规则交给 `tdd`。下面假设已确认空白输入的处理方式。

```text
$tdd 在 IAM 用户查询中实现已确认的规则「全空白手机号等同未设过滤条件」。
先找到现有测试入口，用一个可观察行为验证。每次只推进一个用例，
遵守仓库验证要求。报告实际执行结果和未验证项，不提交 Git。
```

### 审查改动和准备 PR

```text
$code-review 以 main 为基线，包含当前分支尚未提交的改动。
对照我提供的需求和仓库规范审查，按严重程度列出文件、行号、影响和修复建议。
只输出审查结果，不发布评论。
```

`code-review` 的完整流程使用并行子代理，并需要能定位原始需求。没有工单时可直接提供验收规则并要求按这些规则做本地审查。准备提交说明时，用「$pr 根据当前差异生成中文 PR 正文，列出验证结果和风险，只返回草稿」。

## 什么时候需要配置工单

需要持续管理规格和任务时，再考虑以下组合。首次使用可先让助手读取 `setup-matt-pocock-skills`，列出拟修改文件，选择本地 Markdown 或 GitHub 作为工单来源。安装技能本身不会完成项目配置。

| 操作 | 执行前需要明确的事项 |
| --- | --- |
| `to-spec` → `to-tickets` | 前者会发布规格，后者会拆分工单。仅讨论时明确要求只在对话中预览，不写入工单系统。 |
| `implement` | 适合单个工作项，默认流程包含在当前分支提交。希望自己检查差异时明确要求不提交。 |
| `implement-spec` | 面向整份规格，涉及集成分支、子代理和工单状态。先确认工作范围、依赖关系与权限。 |
| `handoff` | 只需要交接材料时使用，交接前检查未提交改动、未决项和敏感信息。 |

## 39 个技能速查

依据 [mattpocock/skills 安装版本](https://github.com/mattpocock/skills/tree/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills) 整理。点击技能名可查看该版本的原始说明。

“已列出”表示编写时本次 Codex 会话的技能列表中可见，共 16 个。“本地文件”表示已安装但本次会话未列出，可按上文方式读取。实际可用性以当前客户端为准。

### 工程开发

| 技能 | 会话状态 | 适用场景 |
| --- | --- | --- |
| [`ask-matt`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/ask-matt/SKILL.md) | 本地文件 | 根据当前任务推荐技能和使用顺序 |
| [`code-review`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/code-review/SKILL.md) | 已列出 | 对照仓库规范和原始需求，审查指定基线之后的改动 |
| [`codebase-design`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/codebase-design/SKILL.md) | 已列出 | 分析模块接口、实现复杂度和依赖边界 |
| [`diagnosing-bugs`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/diagnosing-bugs/SKILL.md) | 已列出 | 为难复现的缺陷或性能回退设计实验，逐个验证假设 |
| [`domain-modeling`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/domain-modeling/SKILL.md) | 已列出 | 统一领域术语，识别同名异义和业务边界 |
| [`grill-with-docs`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/grill-with-docs/SKILL.md) | 本地文件 | 逐项追问设计决策，同时维护术语表和架构决策记录 |
| [`implement-spec`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/implement-spec/SKILL.md) | 本地文件 | 按工单依赖组织子代理，在集成分支完成整份规格 |
| [`implement`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/implement/SKILL.md) | 本地文件 | 根据规格或工单实现一个工作项，默认包含提交 |
| [`improve-codebase-architecture`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/improve-codebase-architecture/SKILL.md) | 本地文件 | 扫描模块设计，生成 HTML 报告并讨论改进方向 |
| [`pr`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/pr/SKILL.md) | 已列出 | 根据改动撰写 PR 正文 |
| [`prototype`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/prototype/SKILL.md) | 已列出 | 做可丢弃的原型，验证一个设计假设 |
| [`research`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/research/SKILL.md) | 已列出 | 查阅一手资料并将研究结果写入 Markdown |
| [`retro`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/retro/SKILL.md) | 本地文件 | 复盘一次编码会话，找出下次可以改进的做法 |
| [`setup-matt-pocock-skills`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/setup-matt-pocock-skills/SKILL.md) | 本地文件 | 配置工单来源、分类标签、术语表和架构决策目录 |
| [`tdd`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/tdd/SKILL.md) | 已列出 | 围绕可观察行为逐个执行红测、绿测和重构 |
| [`to-spec`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/to-spec/SKILL.md) | 本地文件 | 把已讨论清楚的需求写成规格并发布到工单系统 |
| [`to-tickets`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/to-tickets/SKILL.md) | 本地文件 | 按可独立验收的功能切片拆分工单，标出阻塞关系 |
| [`triage`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/triage/SKILL.md) | 本地文件 | 核实并分类处理 Issue 和外部 PR，可能更新标签 |
| [`wayfinder`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/wayfinder/SKILL.md) | 本地文件 | 把跨多次会话的大项目整理成相互关联的决策工单 |
| [`wizard`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/engineering/wizard/SKILL.md) | 已列出 | 生成交互式 Bash 向导，引导人工完成配置步骤 |

### 上游开发中，使用前检查依赖

| 技能 | 会话状态 | 适用场景 |
| --- | --- | --- |
| [`claude-handoff`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/claude-handoff/SKILL.md) | 本地文件 | 把当前会话交给新的后台代理，依赖 Claude 环境 |
| [`ea`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/ea/SKILL.md) | 本地文件 | 作为个人助理管理上下文和长期记忆 |
| [`loop-me`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/loop-me/SKILL.md) | 本地文件 | 通过追问明确自动化工作流的规格 |
| [`perfect-docs`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/perfect-docs/SKILL.md) | 已列出 | 规划文档站的快速入门、教程、指南和参考资料 |
| [`setup-ts-deep-modules`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/setup-ts-deep-modules/SKILL.md) | 本地文件 | 给 TypeScript 包配置 dependency-cruiser 依赖规则 |
| [`software-factory`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/software-factory/SKILL.md) | 已列出 | 梳理自动化开发任务与外部服务的分工 |
| [`writing-beats`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/writing-beats/SKILL.md) | 本地文件 | 把写作素材排成读者容易跟随的叙述顺序 |
| [`writing-fragments`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/writing-fragments/SKILL.md) | 本地文件 | 从零散想法中收集写作素材 |
| [`writing-shape`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/in-progress/writing-shape/SKILL.md) | 本地文件 | 将素材组织成逐段展开的文章 |

### 专项工具

| 技能 | 会话状态 | 适用场景 |
| --- | --- | --- |
| [`git-guardrails-claude-code`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/misc/git-guardrails-claude-code/SKILL.md) | 已列出 | 为 Claude Code 配置拦截危险 Git 操作的钩子 |
| [`migrate-to-shoehorn`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/misc/migrate-to-shoehorn/SKILL.md) | 已列出 | 将 TypeScript 测试中的类型断言迁移到 @total-typescript/shoehorn |
| [`scaffold-exercises`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/misc/scaffold-exercises/SKILL.md) | 已列出 | 生成练习、答案和讲解的目录骨架 |

### 沟通与协作

| 技能 | 会话状态 | 适用场景 |
| --- | --- | --- |
| [`grill-me`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/grill-me/SKILL.md) | 本地文件 | 通过连续访谈推敲计划 |
| [`grilling`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/grilling/SKILL.md) | 已列出 | 逐个追问关键假设，检验一个决定能否成立 |
| [`handoff`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/handoff/SKILL.md) | 本地文件 | 生成供下一次会话使用的交接文档 |
| [`teach`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/teach/SKILL.md) | 本地文件 | 结合当前工作区教授概念或技能 |
| [`to-questionnaire`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/to-questionnaire/SKILL.md) | 本地文件 | 把需要他人回答的决策整理成问卷 |
| [`wait-what`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/wait-what/SKILL.md) | 本地文件 | 换一种方式解释上一条难懂的回答 |
| [`writing-for-agents`](https://github.com/mattpocock/skills/blob/6634aff3416b6cd9cc6ac825ab68349096ff35eb/skills/productivity/writing-for-agents/SKILL.md) | 已列出 | 编写供 AI 读取的指令、技能和项目说明 |
