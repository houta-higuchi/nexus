# 原 31 · 同一解析产物上的跨账号撤权

## 变更背景

[原 31](../../../../.scratch/ai-assistant/issues/31-revocation.md)第一项要求在高权限预热后换窄权限用户逐环节撤权。[0094](0094-revocation-t10.md)的任务逐项撤权使用同一用户，历史切换用户另验。需要在同一份已就绪的 V3 上关联两人的实际执行和授权结果。

## 变更内容与范围

仅修改 IAM 隔离联调的 [FileRevocationBrowserTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileRevocationBrowserTests.cs) 与所需测试夹具。沿用[增量规格的观察入口](../../../../.scratch/ai-file-qa/spec.md#观察入口与证据)，用两个 SSO 会话经 File Admin 和助手登记任务，在高权限用户预热后逐项验证窄权限任务。以公开 HTTP、SSE、任务执行、File 与 IAM 审计和隔离重排及模型接收记录核对许可、内容与次数。保留原有拒绝和重复投递断言，仅在原票 Comments 末尾追加证据。

## 不涉及范围

不改变正式许可、服务代码、清单、配置、契约、模块依赖或 ADR。不修改原票依赖、勾选或历史。不接入企业资料、常规重排或生产环境，不推断完整 Phase 2 已通过。

## 影响分析

隔离站点继续按 [0094](0094-revocation-t10.md) 发布清单和装配执行器。两人均有 Member 对 sample.txt 的问答权。仅 Alice 额外分配测试角色 GuideReader，沿用已启用的 File 选版、启动、问答核验、元数据和正文读取功能。编辑员只对该角色授予 guide-5.txt 的 qa 许可。在线服务和 Worker 分别需有该文件的同用途许可。问答许可不开放预览、下载或企业索引。

沿用 File 的 `GET /api/file/qa/files`、`POST /api/file/assistant-launches`，助手的 `POST /api/ai/file-qa/conversations/{id}/messages`、`GET /api/ai/file-qa/runs/{id}` 与其 `/events`。以真实 IAM 两跳审计中的发起人对照两个 SSO 会话的用户标识。只有隔离 Worker 的 probe 测试启用受控重排接收端。

## 最终实施结果

在 `b05185fc` 的首轮对照中，两份手册都授予 Member，Alice 首轮问答成功后，Bob 的文件列表仍含 guide-5.txt，新增断言按预期失败。同步至 `374d2261`，仅隔离测试改用独立 GuideReader 区分可读范围。

两人通过浏览器在解析前先提交问题。资料就绪后再提交会即时回答，因此让 Bob 的任务保留等待状态，只先恢复 Alice 的任务。此时 Alice 已获得两份手册，Bob 才启动新请求和恢复其余任务。检查真实 Worker 对两个文件及版本各读取一次，断言重复投递后原文读取记录未变。

在 `374d2261` 加本次测试变更上，FileRevocationBrowserTests 通过 1/1，零跳过，用时 10 分 56 秒。共 11 个任务，Alice 1 个，Bob 10 个。

- Alice 同时选中 sample.txt V3 和 guide-5.txt V1，重排、模型和回答均有 E001 的 75℃ 和 55℃。Bob 的文件列表只有前者。提交 Alice 的两版组合、跨用户取原 Run 均返回 404。单独启动 V3 先获准，撤回问答许可后再启动返回 404。
- 重授后，Bob 首个任务的重排、模型、快照及 SSE 均有 75℃。逐次检查 Bob 的重排和模型输入、快照以及撤权后的回放均不含 guide-5.txt 的文件号、版本号、名称或 55℃，也不含 E002 的 85℃。
- 分别在等待中、取得就绪通知后恢复前、丢失准入响应后重试前、工具前、重排前撤权，重排和推理均未收到新输入。另测仅撤重排功能，IAM 返回 403，未降级送模。推理前撤权只有重排收到请求。发布前撤权两端各收到一次。这八个任务最终均为 Failed / revoked，答案段落为空。
- 交付前撤权时已完成推理。与其他文件许可撤权场景一样，网关和直调的快照与回放均返回 403，重授后该任务才能取回 75℃。按实际调用号和决策号核对 File 的最终检查与 IAM 两跳委派及主体。所有 Bob 任务重复唤醒均无效。两人合计重排 5 次、推理 4 次。
- 四个站点和 Node 的 18 份构建产物来自 `77b4f69e` 工单树，源码与本次所用项目一致，独立复制后逐目录比对。Node 24.19.0 与 pnpm 10.33.4 在本树冻结离线安装。IAM 集成工程首次构建和同步 20 后的增量构建均零警告、零错误。IAM 架构测试 5/5，零跳过。IAM 契约、文件启动、披露和助手范围四份静态检查通过。
- 随后同步至 `a7a21f91`，核对三份 C# 增量的稳定补丁标识与同步前一致。新增附件测试入口按模块选择，FileQa 仍走 file-wake 和原 Worker 配置。上述构建和浏览器结果只覆盖同步前基线，合并后的组合由集成树另验。

## 复验

按[逐环节撤权与 T10](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#逐环节撤权与-t10)准备隔离站点、Node AI API 及依赖、本机 Chrome、开发证书和 Docker。在 `aspnet-core/` 执行。

```bash
set -euo pipefail
export NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
export DOTNET_PROCESSOR_COUNT=2 OTEL_TRACES_SAMPLER=always_off
unset Audit__RetentionDays
project=modules/iam/test/Nexus.Iam.IntegrationTests
uv run --with openapi-spec-validator --with openapi-schema-validator --with pyyaml "$project/Manifests/check_contract.py"
for check in check_file_launch check_disclosure check_assistant_scopes; do
  python3 "$project/Manifests/$check.py"
done
dotnet build "$project" -m:1
dotnet test "$project" --no-build -m:1 --filter FullyQualifiedName~Architecture
dotnet test "$project" --no-build -m:1 --filter FullyQualifiedName~Gateway.FileRevocationBrowserTests.
```
