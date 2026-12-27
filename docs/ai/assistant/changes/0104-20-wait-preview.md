# 0104 真实 TXT 等待后从同一执行打开原文

## 变更背景

[原工单 20](../../../../.scratch/ai-assistant/issues/20-file-wait.md)第一项要求在真实 File 选择隔离文本并等待，完成后打开同版原文。[等待与恢复](0083-wait-recovery.md)核对到引用文字，[原始行预览](0087-text-preview.md)另测点击。两组结果无法证明同一用户在原执行恢复后能点开同一版原文。

## 变更内容与范围

功能验收补充。在 IAM 的 [FileWaitBrowserTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileWaitBrowserTests.cs) 中沿用真实 SSO、File Admin、助手、独立 Worker 和受控模型。比对本人提交的文件及版本、原 Run 采纳的证据、点击产生的预览请求和阅读器高亮。保留 V4 发布、模型仅收到一次 V3 内容、拒绝和补查断言。同步更新测试说明并在原工单 Comments 末尾追加复验。

## 不涉及范围

不改业务实现、接口、权限清单、默认授权、其他格式和原工单依赖、勾选或历史记录。不接入企业资料，不切换生产，不据此放行完整 Phase 2。

## 影响分析

仅在本例隔离站点按[原版行预览](../file-answer.md#原版行预览)启用现有许可。本人点击触发 `GET /api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/preview`，受 Assistant.FileQa.Preview 和证据归属约束。经在线委派调用 `POST /internal/file/files/{fileId}/versions/{versionId}/preview/lines`，File 核对用户和在线服务的 preview 许可交集。任务执行器仍只有 qa 用途，下载保持关闭。无新增依赖。

## 最终实施结果

在 `a97465b6` 加本次测试增量上，先按[等待与恢复](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#等待与恢复)启动真实 Chrome。默认问答许可下，原 Run 已完成，证据与选版一致，页面显示定位文字，但新增的可点击断言失败。

[隔离夹具](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/AiBrowserFixture.Launch.cs)增加默认关闭的 `enableLinePreview`。仅此用例启用，沿用已有清单、在线委派和用户、在线服务两份资源许可。等待场景不附带上传或授权预览专项的 Markdown 样本。

- 真实浏览器 `FileWaitBrowserTests` 通过 1/1，零跳过，耗时 7 分 50 秒。Alice 取消后 Bob 仍在等待。Bob 退出后原浏览器读取返回 401。发布 V4 后多次唤醒，只读取一次选定的 V3，受控模型仅收到一次 75℃ 的依据。重复投递和补查未重新开始任务。
- Bob 重新登录，在原会话点击「sample.txt · V3 · 第 4 行」。核对提交时的文件与版本、模型回执中的证据号、原 Run 的已采纳证据和实际预览路径。助手和 File 均返回 200，阅读器仅显示并高亮第 4 行「E001 上限为 75℃。」。IAM 同一调用链上的签发与目标复核审计均匹配 preview 用途。原撤权、失败、事件与通知断言保留。
- IAM 集成工程首次编译因机器负载中止，恢复后构建与后续增量构建均通过，零警告、零错误。四个站点和 Node 的 18 份构建产物在源码一致时独立复制并比对。IAM 架构测试通过 5/5，零跳过。IAM 契约、文件启动、披露清单脚本均通过。

随后同步集成分支至 `b05185fc`，逐项比对本次增量。复跑 IAM 契约、文件启动、披露与助手范围四份检查脚本均通过，三份文档的 163 个仓库链接及锚点已核对。上述构建和浏览器结果不覆盖该次同步引入的统计、附件、选版复验及其测试装配，最新组合需在集成树另验。
