Status: ready-for-agent
Blocked by: 40, 41

# 42: 可复核的数据计算

**What to build**

从表格源行复算，按权限查看方法和图表，独立核对覆盖。

Phase 4 · 规格用户故事 43、65、66、67、68、70 · 验收 T22

**不涉及范围**　报告文件导出、模型自行证明完整性和替换正式业务判定规则。

## 验收条件

- [x] Unit Test · 固定时区、区间、日期格式和单位，将表格转换成带源行映射的分析输入，用已知结果核对公式、精度和缺行口径。
- [x] Integration Test · 从问题生成受控计算，独立核对输入清单与实际覆盖。用户按权限查看数据版本、条件、代码引用、镜像和结果依据。
- [x] Integration Test · 图表只接受受控 ECharts 配置或静态 PNG，禁用脚本、外部资源和回调。撤销输入权限后相应结果和图表不可读。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `551520b`，快进至 `f03c7f1`。见[实施记录和复验命令](../../../docs/ai/assistant/changes/0046-42-reproducible-computation.md)与[分析口径](../../../docs/ai/sandbox/design.md)。

在 nodejs 构建后设置 ANALYSIS_TEST_IMAGE，执行 `node --test --test-isolation=none modules/knowledge/core/test/daily.test.mjs services/ai-api/test/temperature-analysis.test.mjs`。3 项表格用例和 6 项 HTTP 用例通过。隔离开发镜像复算 2/3 天与 3/3 天，分别得到已测平均 21.51℃ 和完整平均 10℃。伪造行号、总和或均值均被拒绝。旧版本撤权后无法读取计算与图表。

勾选仅对应隔离合成数据和开发 Runner。真实 IAM 委派、File 按授权冻结清单联调仍为 **BLOCKED**。未启用生产动态分析。修复和跨重启重算留给工单 43。
