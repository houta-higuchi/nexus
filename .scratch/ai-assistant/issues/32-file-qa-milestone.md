Status: ready-for-agent
Blocked by: 21, 31

# 32: 首个正式里程碑回归

**What to build**

跨版本重启后从答案核验 V3 第 32 页，撤权后不可再读。

Phase 2 · 规格用户故事 1、2、3、4、5、7、8、9、10、11、12、13、14、15、16、19、20、21、25、26、27、28、29、30、31、39 · 验收 T16

**不涉及范围**　以单个回归场景代替全部格式、附件或索引切换的专项验收。

## 验收条件

- [ ] Integration Test · 经浏览器从 File Admin 选 V3 并限定仅选中资料，加入 V2、近似编号和高相似无权干扰。问 E001 上限时核对等待状态。
- [x] Integration Test · 断开 SSE、重启 Worker、发布 V4 并重复投递完成通知。恢复同一 Run，只交付一次 75℃，点击引用打开 V3 第 32 页。
- [ ] Integration Test · 追问未记载的事故原因时提示缺证，显式查最新时等待 V4。分别在等待时和回答后撤销 V3，核对出站请求、历史搜索、回放及下载均无越权。
- [ ] Integration Test · 关联浏览器、File、模型与事件的同一执行记录，重跑 R4 的补充、取消、通知丢失和重连场景，确认无重放副作用和多重终态。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `a105fad`。见[变更与复现](../../../docs/ai/assistant/changes/0036-32-file-qa-milestone.md)。在 apps/ai-assistant 按说明配置临时数据库和页区进程，执行 `node --test --test-name-pattern T16 test/tasks.test.mjs`。合成来源经 Chrome、API、独立 Worker、PostgreSQL 与真实 PDF 解析，断开 SSE、重启、发布 V4 和重复通知后同一 Run 只回答一次 75℃，打开 V3 第 32 页。缺证、显式等最新、等待与回答后撤权、补充、取消、漏通知及重连均通过隔离回归。

正式 T16 **BLOCKED**。第一项缺真实 File Admin，第三项缺真实版本下载与 IAM 委派，第四项已通过 Run ID 和证据 ID 关联浏览器、合成 File 读取、模型请求与事件并重跑 R4，缺真实 File 的执行记录。三项保留未勾选。真实服务具备后须按 T10 和 T16 重跑。
