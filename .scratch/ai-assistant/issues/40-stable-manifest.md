Status: ready-for-agent
Blocked by: 23, 24

# 40: 全量统计与稳定清单

**What to build**

按截止点去重并核对覆盖，缺页时拒绝全量结论。

Phase 4 · 规格用户故事 65、66、67 · 验收 T20

**外部前置条件**　File 须提供按授权和截止点冻结文件版本集合的稳定清单，含总数、有效期和结束标志。普通分页不满足全量统计要求。 缺失时将相应联调记为 BLOCKED。

**不涉及范围**　用相似度候选代替完整样本、依赖动态代码确定正式口径。

## 验收条件

- [ ] Integration Test · 两个目录共享同一文件，按截止点生成稳定版本清单，翻页中上传新版本，核对唯一文件数、版本和总数均不漂移。
- [x] Integration Test · 按预定规则统计，展示匹配、去重、成功、失败、排除及覆盖口径。缺一页、清单过期或缺少关键输入时禁止声称全量。
- [x] Integration Test · 在读取下一页前撤权，不能用清单固定旧访问权。区分可披露的部分结果与无法完成的总体结论。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `b2d73fe`。[实施记录与复验](../../../docs/ai/assistant/changes/0044-40-stable-manifest.md) · [统计口径](../../../docs/ai/knowledge/design.md)

在 nodejs 构建后执行 `node --test services/ai-api/test/manifest.test.mjs`。6 项通过。两个目录三次命中对应两份文件。翻页新增 v2 后本次仍读取 v1，下次统计才使用 v2。缺页、过期、缺测不返回总体超温数。页间撤权不再读取下一页，交付撤权不返回统计。

勾选只表示隔离合成消费端验证通过。File 尚无按授权和截止点冻结的公开稳定清单，真实 IAM 与 File 联调 **BLOCKED**。第一项的真实清单生成与版本冻结仍待验证。

[批准 B 后的真实联调](../../../docs/ai/assistant/changes/0109-40-real.md)单独记录 T20 的真实 SSO、IAM、File 和 Assistant 证据，原验收勾选保留。[浏览器复验入口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#两个受控目录的超温统计)。

StatisticsBrowserTests 在隔离环境 1 项通过、0 跳过。两个真实目录、三次命中、两份唯一 CSV，页间获准 V2 未影响本次 V1，下次新清单改读 V2。超温行数依次为 2 和 3。缺页、缺测只交付受限部分结果。到期、撤权与依赖异常不披露计数。原先缺少稳定清单的真实联调阻塞已解除，限批准 B 的 T20 专项。
