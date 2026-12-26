# 0153 单文件可信启动与一次兑换

## 变更背景

按[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)实施工单 08。原合成启动不能证明真实选版、跨站身份或兑换资格。

## 变更内容与范围

按[联合约定](../../../ai/assistant/file-qa-review.md)在隔离环境接入 FileSelection、FileQa 的启动和兑换，用独立反向委派绑定用户与指定版本。复用真实站点、SSO 及固定版元数据复核。

## 不涉及范围

不接入企业资料或共享生产环境，不开放多选、提问、下载、附件或旧兼容路径。

## 影响分析

IAM 新增独立执行器与调用关系。File 和 Assistant 仅按公开 HTTPS 契约协作。清单默认关闭，需分别核实应用准入、操作、行字段与版本许可。Assistant 需持久化绑定，旧个人会话保持隔离。

## 最终实施结果

IAM 在 FileSelection、Assistant 的 FileQa 中登记五条用户操作及一条受信内部委派操作，扩展 Create 写字段配置。File 的用户令牌只在来源侧使用。签发和复核分别验证独占服务、目标应用、助手、目录、会话和来访角色，单次证明绑定实际版本集合。既有代用户任务不能使用启动入口。

IAM 架构专项 5/5 通过。已补上 File 应用层的启动操作映射。开启 NEXUS_NODE_FILE_ACCESS=1 后，OnlineDelegationTests 与 TaskDelegationTests 回归 2/2 通过。真实浏览器联调 1/1 通过，验证错误来源、目标或助手在签发前被拒，用户替换与服务撤权后无法兑换。
