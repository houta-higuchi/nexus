# Python 测试设计参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `fast-api/` 为空，没有工程文件、依赖清单、pytest 配置或测试目录。
- 不得假设 `pytest`、FastAPI TestClient、向量库或 LLM 测试夹具存在。
- Python 规划为 FastAPI AI 知识服务，代码位于 `fast-api/knowledgebase/`。

## 设计规则

- 无工程时不得虚构 `TC-U-*` / `TC-I-*`（cases）、`TC-SA-*`、`TC-BV-*` 的可执行命令；不新增 `pyproject.toml`、`requirements.txt`、pytest、依赖或测试脚手架。
- 行为验收需要 Unit/Integration 覆盖但当前无可用设施且需新增测试框架/工程时，返回 `needs_input`，不得用 Static Analysis / Build Verification 替代行为验收。
- 涉及外部模型/向量库的验收需明确测试替身与证据；当前无基础设施时在测试用例文档披露 `BLOCKED` 缺口，不虚构命令。

## TODO

- [ ] 工程出现后补充 pytest 布局、fixture、FastAPI TestClient、ruff/mypy 与构建命令矩阵。
- [ ] 补充 LLM/Embedding/向量检索的确定性测试策略。
