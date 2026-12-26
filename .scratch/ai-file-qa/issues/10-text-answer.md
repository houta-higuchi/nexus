Status: ready-for-agent
Blocked by: 08

# 10: 指定文本版本提问与回答

**What to build**

经真实启动进入会话，对已就绪的隔离 TXT 指定版本提问。用户获得核验后的事实、获准版本和原始行定位，无法查证时明确说明。

指定文件问答 · 增量规格用户故事 14～15、23、28 · 验收 T12、T13、T15

**责任模块**　AI、Knowledge、File、助手前端

**原工单关联**　复用 AI 19 的证据校验及 20 的文本样本，真实等待和原文阅读分别由本组 11、15 补齐。

**不涉及范围**　不开放共享索引、整页预览或原件下载。摘录额度未接通前仅交付获准的事实和定位。

## 验收条件

- [x] Integration Test · 使用真实 File 中不同值的 V2、V3，选择 V3 问 E001。核对受控模型输入、SSE 和快照只使用 V3，引用指向含空行的原始行号。
- [x] Integration Test · 刷新和追问后仍限定原版，文件未记载的问题提示缺证。伪造来源、跨会话访问或尝试附加工具与记忆均不扩大范围。
- [x] Integration Test · 替换成其他执行的证据标识、未知标识、错误数值或单位，错误陈述不能出现在任何帧、历史或快照中。
- [x] Integration Test · 缺少问答许可或外发策略不允许时停止相应交付。无预览和下载许可的用户不能借引用取得完整原文。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0082](../../../docs/ai/assistant/changes/0082-text-answer.md) 与 [IAM 0156](../../../docs/iam/authorization/changes/0156-text-answer.md) 记录本次隔离实施。[真实浏览器](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileAnswerBrowserTests.cs) 1/1 通过。V3 第 4 行的 75℃ 与 V2 的 65℃、E002 的 85℃ 区分。受控模型、SSE、快照和历史仅发布本轮获准事实。真实 SSO 下验证刷新、追问、编辑、跨会话和跨用户拒绝、篡改、外发限制、撤销提问与在线读取。无原件、预览或摘录。未就绪文件和长期任务仍按第 11 票验证。
