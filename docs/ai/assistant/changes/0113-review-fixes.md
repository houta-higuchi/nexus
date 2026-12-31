# 0113 私有附件和稳定清单评审修复

## 变更背景

[批准范围](0105-remaining-approval.md)的两项隔离实施经契约及工程规范评审发现，附件在等待锁期间可能到期，清单截止点可能早于实际数据库快照，站点最终处理结果缺少关联审计。

## 变更内容与范围

- A 以事务保护任务写回，取消和截止信号传入重排和模型。回放、计量与任务重试规则归属 Assistant 用例。
- B 在冻结快照时取时，在数据库核验全集并分页。统计站点强制 HTTPS，解析在请求内隔离。
- 两站点记录脱敏交付事件。收紧 File 应用契约和错误码，核对 IAM、File 测试命名与夹具，更新现行文档。

## 不涉及范围

不新增路由或授权能力，不修改工单、历史记录、批准正文和 ADR。不改变数据留存期限、模型和统计规则，不接入企业资料或生产。

## 影响分析

沿用[联合评审](../remaining-review.md)的本人及机器入口、用途、清单、映射与默认关闭策略。使用已有 PostgreSQL、Node 内置线程及受信授权上下文，不增加跨模块依赖。沿用 [0106](0106-40-statistics.md) 和 [0107](0107-30-attachments.md) 已批准的测试边界。通过 Assistant 持久化接口及 File HTTP 验证并发和时间边界，通过站点、模型及 IAM/File 协议验证撤权、取消和审计脱敏。真实 SSO 联调另行复验。

## 最终实施结果

[附件](../private-attachments.md)写回已改为锁定等待中任务后校验租约和期限，提交前再次核对。原实现的并发回归中，调用者收到拒绝，测试时钟回拨后仍能读到已持久化的完成状态和答案。修复后无需补扫即可确认没有写入答案。Assistant 用例负责任务尝试次数、失败分类、发送预占、回放和摘录条件，宿主注入可信任务准入、原版访问和问答能力。取消或失租会中断在途重排和推理。

[统计](../statistics.md)使用 HTTPS。CSV 解析与逐行计算在请求内的受限线程完成，单进程最多两个并行，超过上限视为依赖不可用。线程只收合成材料、版本标识和阈值。拒绝、失效或断连时不新增交付。两站点在 HTTP 响应结束或断连时按固定字段输出审计，不采集凭据、证明和正文。新增两个 Node 源文件已登记部署清单。

[File](../../../file/authorization/assistant-scopes.md)在可重复读事务首条 SQL 取数据库时间，隔离测试在快照建立后读受控时钟。首条查询前发布新版本并推进 30 秒时，原实现的截止点早了 30 秒，修复后与新快照一致。数据库复核完整冻结集合后按原序分页，保留撤权后整份拒绝。Freeze、Page 和 Lines 输入与输出各用具名契约，Create 用具名输出。原始上传、二进制传输和无正文检查沿用专用协议，所有调用仍校验一次性授权上下文。业务错误码统一在 Domain.Shared 声明，由 HTTP 层映射到既有公开结果。

三项维护建议均已采纳。IAM 两个夹具复用独立生成执行器配置的函数。File 仓储以收据键和收据数据传参，授权计算区分用途与客户端，仅在读写快照时转换为旧编码。六个异步测试方法已补 Async，按类名筛选不变。已同步联合评审状态和架构说明，批准正文保留。

### 验证

在 Node.js 24.19.0、pnpm 10.33.4 和独立 PostgreSQL 16 环境中离线冻结安装，构建 ai-api 和项目引用，检查依赖、四个受影响包类型及部署计划。按以下命令验证附件、位置计量、问答、模型取消、统计、清单与两站点的成功、拒绝、失败和部分交付审计。测试证书由 OpenSSL 临时生成。PRIVATE_ATTACHMENT_DB 与 FILE_JOBS_TEST_URL 均指向本次可丢弃的专用数据库。

```sh
cd nodejs
node --test --test-concurrency=1 modules/assistant/core/test/{attachments,disclosure,excerpt,file-answer}.test.mjs modules/knowledge/core/test/{daily,table,rerank}.test.mjs services/ai-api/test/{private-attachments,statistics,file-job-verify,manifest}.test.mjs packages/file-access/test/scopes.test.mjs
```

Node 定向 Unit Test 与 Integration Test 共 50 项通过，无跳过。ai-api 构建及四包类型检查、pnpm check:deps 和部署计划通过。

.NET 使用 DOTNET_PROCESSOR_COUNT=2 和 -m:1。在 aspnet-core 下构建并执行 File 和 IAM 两个集成项目，分别以 FullyQualifiedName~AssistantFileTests、FullyQualifiedName~AssistantScopeTests 筛选。各 4 项通过，无跳过。除时间和并发边界外，还覆盖撤销前页许可时拒绝读取后页、拒绝时不移动游标、受信调用和直调拒绝。Nexus.Architecture.Tests 183 项通过，无跳过。IAM 清单检查、6 份文档的 108 个本地链接、评审正文一致性和 Git 空白检查通过。

本票采用隔离数据库和受控协议测试。真实 SSO、跨站点和浏览器回归由集成验收另记。未发布、未调整角色或改变生产状态。
