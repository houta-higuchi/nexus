Status: ready-for-agent
Blocked by: 10

# 13: 编号与中文词法查证

**What to build**

用户在已选版本内用编号、关键词或中文词法查证。需要补充章节或邻段时，仅纳入有权且符合条目的资料。

指定文件问答 · 增量规格用户故事 23、27 · 验收 T14、R2

**责任模块**　Knowledge、AI、助手前端

**原工单关联**　复用 AI 19、26 的编号、词法与干扰样本，保留原混合检索专项。

**不涉及范围**　不启用向量、混合、跨库语义检索或自动扩大选择。

## 验收条件

- [x] Unit Test · 精确区分 E001、E002 和相近型号，中文词法保留原问题与编号。邻段扩展不能越过文件、版本或不相关条目边界。
- [x] Integration Test · 让未选或无权材料的相似度更高，检查候选、受控模型输入及引用均不包含它。邻段补全前撤权也不能引入该段。
- [x] Integration Test · 核对每条获准来源及定位，缺证时明确限制。首批不得调用向量化、混合或跨库检索。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0085](../../../docs/ai/assistant/changes/0085-lexical-evidence.md) 与 [IAM 0159](../../../docs/iam/authorization/changes/0159-lexical-evidence.md) 记录本次隔离实施。Node 25/25，真实[浏览器用例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLexicalBrowserTests.cs)及 IAM 架构 6/6，均无跳过。所选 V3 仅命中 BS-9 E003 第 7 行 73℃，未选旧版、无权手册、近似型号与编号均未进入模型和引用。事故原因缺证未调用模型。补全前撤销 Expand 得到 403，审计对应本次拒绝。仅限已就绪隔离 TXT，未开放向量、混合或跨库检索。
