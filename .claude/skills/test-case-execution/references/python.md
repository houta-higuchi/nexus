# Python 测试执行参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `fast-api/` 为空，没有 pytest、依赖或可执行测试命令。
- 无工程时不得 `pip install`、创建测试目录或伪造 pytest 输出。

## 执行规则

- 绿测/最终验证遇到 Python 必需步骤且 manifest 无可用 profile/工程/命令时记 `BLOCKED`。
- 仅通过 runner 执行已批准 profile；checks（Static Analysis / Build Verification / Integration check）核对 `exit-code` 结果，Integration check 须确认 `preconditions` 满足，不满足记 `BLOCKED`。
- 不修改文件；临时文件只写 `/tmp`。
- 指纹：无测试文件（checks-only）记 `N/A`；有测试文件由 runner 计算、reducer 核对，不手工计算。

## TODO

- [ ] 工程出现后补充 pytest、FastAPI 客户端、ruff/mypy、构建与 LLM 测试执行矩阵。
- [ ] 补充外部服务/环境的 `preconditions` 与 BLOCKED 判定。
