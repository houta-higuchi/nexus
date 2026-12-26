# 0013 多文件与同文件多版本选择

## 变更背景

按[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)实施工单 09。单选启动无法同时核对同一文件的不同版本及其他资料。

## 变更内容与范围

沿用[可信启动](../../../ai/assistant/file-launch.md)的 FileSelection 和 FileQa 入口、执行器及逐次授权。File Admin 从列表和详情累计选择。File 在一次读取中逐项确认许可和当前版条件，按文件与版本去重并保序。IAM 与助手仅接受 1～10 个互异组合，按顺序绑定，兑换、刷新复核全量，失效时整体拒绝。通过公开接口和隔离浏览器验证，联动 10 核验提问、编辑和追问。

## 不涉及范围

不自动换版、补充其他来源、开放附件、接入企业资料或发布到共享环境。正式问答由工单 10 实施。

## 影响分析

操作、清单、角色、授权配置和模块依赖不变。每个版本独立核对本人及服务问答许可。沿用已批准的双 ID 数组契约和服务端保存的有序范围。旧节点只接受单版，混合部署时可能拒绝多选。

## 最终实施结果

File Admin 支持从列表和版本详情加入或移除资料，保留单版按钮。File 以一次授权查询加载候选的具体版本，逐项核对原始请求，再把去重后的有序双 ID 交付 IAM 和 Assistant。旧版伪装当前版即使藏在重复项中也被拒绝。Nexus.File.Application.Tests 5/5 通过，含同文件多版、1～10 项边界、缺少版本与空集。

启动清单静态检查通过，含工单 08 与 09 的 Nexus.Architecture.Tests 183/183 通过。[隔离浏览器联测](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMultipleLaunchBrowserTests.cs) 1/1 通过。桌面与手机核对手册 V3、V2 和另外八份 TXT 的提交与展示顺序，刷新仍固定原范围。最后一项失效后原会话和未兑换链接均整体拒绝，响应无文件名、无局部范围，页面提示重选。正式提问、编辑和追问的联测由工单 10 补齐。

File Admin 类型检查、构建和版本许可页面回归 8/8 通过。FileSelectionTests 与原有单版 FileLaunchBrowserTests 各 1/1 通过。
