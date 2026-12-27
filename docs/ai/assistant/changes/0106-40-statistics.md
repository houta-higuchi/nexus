# 0106 受控统计与 Assistant 到 IAM、File 的隔离接入

## 变更背景

[工单 40](../../../../.scratch/ai-assistant/issues/40-stable-manifest.md) 的消费端仅有合成清单。[0105](0105-remaining-approval.md) 已批准按[联合评审](../remaining-review.md)推进两个独立的隔离专项。

## 变更内容与范围

登记 B 的 POST 温度统计及 Resolve、Compute、Deliver，Knowledge 按受信范围解析受控来源，File 冻结后连续翻页、按版输入、交付复核。A、B 在 Node 的 file-access 共用受信 HTTPS 传输与严格的逐分配校验。同步更新契约、使用说明及验证。已批准测试边界为 Assistant HTTP、IAM 与 File 公开协议、统计用例，覆盖核权、冻结、完整性和无披露拒绝。协议测试只验证客户端行为，真实 SSO 联调另记。

## 影响分析

两组按 IAM 发布的独立清单、执行器和客户端分别显式注入，默认关闭。按应用当前修订、本人和服务资格核对操作、字段与用途。无新增包依赖，无跨模块内部引用。统计不落库，不保留原件、清单或中间结果。失权、取消、依赖不明、过期不交付。

## 不涉及范围

不修改既有工单、ADR、生产、普通问答、索引、附件工作流与页面、IAM 或 File 服务端、动态计算或导出。真实验收与发布授权独立记录。

## 最终实施结果

实施中，尚未验证。

A 的受信传输使用 file-access 公开的 attachmentSite、attachmentWorker 与 attachmentVerifier。站点持 site 和在线签发器，Worker 持 taskData、独立签发器及任务关系，按每次调用已登记的 callId 请求委派。回查专机按配置的客户端和独占角色校验。只接受符合[附件清单](../attachment.json)的本人或专机完整分配。调用方按保存的主体和版本先后核权，不将本人访问扩大为普通下载或系统身份。传输仅返回固定响应投影，协议故障拒绝交付。真实 File、IAM 与附件流程仍由 A 专项验收。
