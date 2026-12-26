Status: ready-for-agent
Blocked by: 06, 10

# 11: 文件等待、任务恢复与独立取消

**What to build**

未就绪的指定文件进入统一处理队列。两个获准用户可以共享合规的解析工作，各自独立等待或取消，重启后仍在原执行中恢复。

指定文件问答 · 增量规格用户故事 15～19 · 验收 T12、R4

**责任模块**　AI 任务执行器、Knowledge、File、助手前端

**原工单关联**　复用 AI 13、14、20 的持久等待、取消及恢复。与本组 15 一同覆盖同版原文读取。

**不涉及范围**　不建立即时解析旁路，不用模型轮询，不让用户任务代建共享索引。

## 验收条件

- [x] Integration Test · 两人等待同版时取消其一，另一人继续。断开 SSE、重启执行器并发布新版，核对原任务只交付一次原版回答和一次完成通知，取消任务没有重启。
- [x] Integration Test · 分别注入通知重复、并发、丢失和迟到，核对登记、补查、恢复后无多重终态或重复副作用。解析失败与缺证、等待有可区分的结果。
- [x] Integration Test · 退出后允许已提交的任务继续。恢复前撤权或停用账号则无后续受限读取和模型外发。重新登录后只可取得仍获准的结果。
- [x] Integration Test · 机器没有索引许可时，用户可按需处理未入库文件。跨租户或不可共享范围不复用，企业索引和全局检索无新增内容。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0083](../../../docs/ai/assistant/changes/0083-wait-recovery.md) 与 [IAM 0157](../../../docs/iam/authorization/changes/0157-wait-recovery.md) 记录本票验证。集成基线 aea6fbfb 上，[真实浏览器](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileWaitBrowserTests.cs) 1/1 通过。双人等待、独立取消、退出后重启、撤权停用、V4 发布后仍只交付一次 V3 第 4 行 75℃、通知与终态去重、漏发补查、失败与缺证已核对。[按需处理](../../../nodejs/services/ai-api/test/file-answer-processing.test.mjs)使用真实 PostgreSQL 和 pgvector 验证跨租户与共享范围隔离及全局检索无新增候选。Node 48/48、助手浏览器 7/7、IAM 架构 5/5、.NET 通用架构 183/183，构建、类型、依赖及清单检查通过。限隔离 TXT 与受控模型，另询最新及完整里程碑另验。
