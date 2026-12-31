# 0106 受控统计与 Assistant 到 IAM、File 的隔离接入

## 变更背景

[工单 40](../../../../.scratch/ai-assistant/issues/40-stable-manifest.md) 的消费端仅有合成清单。[0105](0105-remaining-approval.md) 已批准按[联合评审](../remaining-review.md)推进两个独立的隔离专项。

## 变更内容与范围

登记 B 的 POST 温度统计及 Resolve、Compute、Deliver，Knowledge 按受信范围解析受控来源，File 冻结后连续翻页、按版输入、交付复核。A、B 在 Node 的 file-access 共用受信 HTTPS 传输与严格的逐分配校验。同步更新契约、使用说明及验证。已批准测试边界为 Assistant HTTP、IAM 与 File 公开协议、统计用例，覆盖核权、冻结、完整性和无披露拒绝。协议测试只验证客户端行为，真实 SSO 联调另记。

合入 IAM 与 File 提供方后，部署计划检查发现两组共用的 IAM 验证脚本 check_assistant_scopes.py 漏登记。将脚本与本次 Node 验证脚本一并登记到 deploy/inventory/projects.py，仅用于清单校验，不变更 IAM 工程或运行时授权。

## 影响分析

两组按 IAM 发布的独立清单、执行器和客户端分别显式注入，默认关闭。按应用当前修订、本人和服务资格核对操作、字段与用途。无新增包依赖，无跨模块内部引用。统计不落库，不保留原件、清单或中间结果。失权、取消、依赖不明、过期不交付。

## 不涉及范围

不修改既有工单、ADR、生产、普通问答、索引、附件工作流与页面、IAM 或 File 服务端、动态计算或导出。真实验收与发布授权独立记录。

## 最终实施结果

已实现并验证 Node 客户端及隔离宿主。真实 SSO、IAM 与 File 验收由独立联调记录。

A 的受信传输使用 file-access 公开的 attachmentSite、attachmentWorker 与 attachmentVerifier。站点持 site 和在线签发器，Worker 持 taskData、独立签发器及任务关系，按每次调用已登记的 callId 请求委派。回查专机按配置的客户端和独占角色校验。只接受符合[附件清单](../attachment.json)的本人或专机完整分配。调用方按保存的主体和版本先后核权，不将本人访问扩大为普通下载或系统身份。传输仅返回固定响应投影，协议故障拒绝交付。真实 File、IAM 与附件流程仍由 A 专项验收。

B 以[独立 Assistant 站点](../statistics.md)显式装配 Knowledge 与 file-access，入口为 [Statistics.Temperature](../statistics.yaml)。受信来源由部署方按当前用户与库提供，权限与来源必须在每步重新匹配。按 File 冻结顺序逐版统计，拒绝将依赖或授权异常当作输入缺失。未修改原合成入口。补充 A 上传在签发前验证 UTF-8，B 解析后清零原始字节。

Node 24.19.0、pnpm 10.33.4 在 nodejs 目录执行离线冻结安装及单并发 pnpm build 通过。四项 file-access 公开传输测试与六项统计用例和 HTTP 协议测试均通过，无跳过。已核对 OpenAPI 路由、清单、引用与本地链接，执行 IAM 的 check_assistant_scopes.py 和部署计划检查通过。不能凭受控传输测试判定工单 40 的首项已通过。

合入附件工作流后追加空正文带 JSON 类型的检查。旧构建由 Fastify 在授权前返回另一种 400 结构，现先严格核对规范路径和空正文，再按用户凭据决策。重建并复验两套统计测试 12 项通过、无跳过。复验用命令如下。

```sh
cd nodejs
export npm_config_workspace_concurrency=1 OTEL_TRACES_SAMPLER=always_off
pnpm install --offline --frozen-lockfile
pnpm build
pnpm typecheck
pnpm check:deps
node --test --test-concurrency=1 packages/file-access/test/*.test.mjs modules/knowledge/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/*.test.mjs
```

初次接入时工作区构建、类型与依赖检查通过。合入 `899966ae` 后重建 AI API 及其项目引用，并重新执行 AI API 类型检查、工作区依赖检查、部署计划和 IAM 清单校验。最终 `9f6a2c44` 的上述串行测试共 261 项，217 项通过，0 项失败，44 项因未配置独立数据库、页区解析进程或 Runner 环境跳过。跳过项不计为通过，私有附件工作流的数据库验证见 [0107](0107-30-attachments.md)。本票不改原工单勾选。
