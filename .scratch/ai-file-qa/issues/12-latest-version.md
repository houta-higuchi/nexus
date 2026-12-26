Status: ready-for-agent
Blocked by: 11

# 12: 另询最新版本与换版保护

**What to build**

用户对一个文件显式另询最新，File 确认实际当前版并重新鉴权，助手新建独立会话。原会话和旧版依据不变。

指定文件问答 · 增量规格用户故事 20～22、43 · 验收 T12、T16

**责任模块**　助手前端、AI、Knowledge、File

**原工单关联**　复用 AI 25 的换版校验及 32 的另询最新场景。独立于本组 24、25 的知识库同步。

**不涉及范围**　不根据自然语言自动改范围，不自动追版或用旧版代答。

## 验收条件

- [x] Integration Test · 对未入库文件从固定 V3 另询最新，等待 V4 并按需解析，只交付 V4 的结果。原会话仍可按当前权限访问 V3，不写共享索引。
- [x] Integration Test · 在读取、模型出站及最终交付前分别发布 V5，检查后续步骤拒绝过时结果并提示重查，未自动发起 V5 读取。显式指定 V4 仍可按许可处理。
- [x] Integration Test · 最新版无权或状态无法确认时，响应、历史和事件均不泄漏受限版本信息。知识库内查询不能扩大到未选库。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　68d57d01 上的实施和验证见 [Assistant 0084](../../../docs/ai/assistant/changes/0084-latest.md)、[File 0016](../../../docs/file/authorization/changes/0016-latest.md) 和 [IAM 0158](../../../docs/iam/authorization/changes/0158-latest.md)。[真实浏览器](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLatestBrowserTests.cs) 1/1 通过。固定 V3 另询 V4，发布 V5 后分别拦截读取、模型发送和首次交付，无自动追版。已交付和固定 V4 仍可按许可读取。已核验撤权、决策不完整、网关、服务直调和审计。Node 77/77 覆盖独立 PostgreSQL、pgvector 全局候选与合成知识库范围，助手浏览器 12/12、IAM 并发仓储 1/1、IAM 架构 5/5、通用架构 183/183 通过，构建、类型、依赖和清单检查通过。限隔离 TXT 与受控模型，未执行完整 T16 或来源同步专项。
