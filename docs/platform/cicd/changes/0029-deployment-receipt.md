# 0029 防止部署回执被 GitHub 屏蔽后误报

## 变更背景

[PR #4](https://github.com/houta-higuchi/nexus/pull/4)合并后自动触发发布。[首次验证](https://github.com/houta-higuchi/nexus/actions/runs/51972611711/attempts/1)中 IAM 日志关联测试失败，结果作业准确提示未部署，服务器仍为 e216c45d。[第二次运行](https://github.com/houta-higuchi/nexus/actions/runs/51972611711/attempts/2)在同一提交通过全部 652 项测试。服务器已确认 14fb995a，独立 SSH 状态查询一致，但 [GitHub 屏蔽了部署作业的 confirmed_sha 输出](https://github.com/houta-higuchi/nexus/actions/runs/51972611711/job/160707161248)，导致提示误报版本未确认。

## 变更内容

保留提交与制品、激活回执和独立状态的全长 SHA 匹配。双重确认通过后只输出固定的确认标志，结果页使用本次运行的 GitHub SHA 显示版本。空标志与跳过作业均不得推断为成功。

## 变更范围

staging 的 GitHub Actions 回执、结果脚本测试及说明。

## 不涉及范围

不关闭密钥过滤，不传递敏感值，不改变服务器协议、应用、业务验证、权限或 main。暂缓无关专项。

## 影响分析

减少跨作业数据，不增加权限或外部依赖。部署仍然在独立运行器中验证服务器实际版本。空回执仍阻止成功提示。

## 最终实施结果

本地部署工具 95 项测试、类型检查、部署计划和文档检查通过。直接执行工作流的回执脚本，覆盖两次匹配、任一次不匹配和空回执，只有两次匹配才输出固定标志。沿用 0028 记录的 actionlint 字段例外。托管结果由后续合并运行核验。

[PR #5](https://github.com/houta-higuchi/nexus/pull/5) 的合并前检查曾在 IAM PortalTests 跳转个人中心时超时，同一提交[重跑通过](https://github.com/houta-higuchi/nexus/actions/runs/51979607277/attempts/2)。未改动 IAM 或排除测试。合并到 staging 后于 2026-12-27 上海时间 01:43:02 自动触发[托管发布](https://github.com/houta-higuchi/nexus/actions/runs/51984390383)，02:10:57 首次尝试成功。报告识别为 staging 合并，三站、部署工具、.NET 和浏览器检查通过，652 项 .NET 测试无跳过。[成功注解](https://github.com/houta-higuchi/nexus/actions/runs/51984390383/job/160738632620)显示「部署成功，服务器已确认运行此版本 (283f216b)」。独立执行受限 status 与 cloud verify 均确认 B 正在运行 283f216bf819639c3079cca5a02ef51ff1821d1f，与远端 staging 一致。main 仍为 ece2c76c 开头。本次提示在 Actions 中查看，未接入邮件或外部消息。未执行独立专项和人为故障注入。
