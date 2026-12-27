# 0026 用 staging 分支身份执行合并发布

## 变更背景

[PR #1](https://github.com/houta-higuchi/nexus/pull/1) 合并后，[验证与九项打包](https://github.com/houta-higuchi/nexus/actions/runs/51949645951)通过。部署环境把事件判定为 refs/pull/1/merge，按 staging 分支限制拒绝了凭据。应用维持原版本。

## 变更内容

继续用开发分支与 PR 做只读检查。staging 收到 push 后按实际 before 和 after 分析变更，用 [GitHub 提交关联 PR 接口](https://docs.github.com/en/rest/commits/commits#list-pull-requests-associated-with-a-commit)交叉核对仓库、目标分支、已合并状态和精确合并 SHA。只有合并核实、涉及实际交付且全部检查通过时才打包和发布。

## 变更范围

GitHub Actions 事件、只读关联查询、发布判定、测试和运行说明。通过同一验证分支后续合并实测。

## 不涉及范围

不放宽部署环境分支限制，不允许 PR 引用得到环境密钥，不推送 main，不修改业务、迁移、服务器登录权限或网络入口。普通直接推送、强推、创建分支、关闭 PR、定时、手动和纯文档都不发布。

## 影响分析

仅验证作业增加读取 PR 的权限，令牌只在查询步骤传给 gh。未确认关联时保持不交付。使用分支推送的真实前后版本，避免按父提交猜测合并范围。工作流改动随下一次合并生效。

## 最终实施结果

[PR #2](https://github.com/houta-higuchi/nexus/pull/2)合并到 staging 后自动触发[分支发布](https://github.com/houta-higuchi/nexus/actions/runs/51954347292)。报告中的 stagingMerge 为 true，合并 SHA 为 e0928bf6 开头，652 项检查全部通过。环境限制仍只允许 staging，专用签名与 SSH 身份已通过实际验证。两次单路直传均因预估耗时超过接收时限而取消，旧版本持续运行。[后续发布](0027-staging-transfer.md)沿用该分支判断并成功激活。
