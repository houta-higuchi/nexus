# Python 测试实现参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `fast-api/` 为空，没有 `pyproject.toml`、依赖清单、pytest 配置或测试目录。
- 不得创建 pytest 工程、依赖文件、测试目录或脚手架。

## 实现规则

- 当前 Python 步骤没有 Unit/Integration cases 测试根，不写测试文件；若本步骤只有 checks（Static Analysis / Build Verification / Integration check），不写文件，只通过 runner 执行已批准 `red` profile 记录基线。
- 若已批准映射要求 Python 行为验收（`TC-U-*` / `TC-I-*` cases）但无可用测试工程，返回 `blocked`，由 Skill 回退测试设计/Plan；不得新建工程或测试脚手架。
- 不得 `pip install`、修改锁文件、创建 venv 或下载模型。
- 红测/基线证据按 Agent 输出契约返回；无测试文件时指纹记 `N/A`。

## TODO

- [ ] 工程出现后补充 pytest 测试根、fixture、FastAPI 客户端与命令。
- [ ] 补充 LLM/Embedding/向量检索的替身与确定性规则。
