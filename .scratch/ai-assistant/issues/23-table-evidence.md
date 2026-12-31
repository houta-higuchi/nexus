Status: ready-for-agent
Blocked by: 20

# 23: 表格解析与引用

**What to build**

CSV 和 Excel 保留单元格、源行及公式可信度。

Phase 2 · 规格用户故事 10、43 · 验收 T13

**不涉及范围**　执行宏、外部链接加载和通用公式计算引擎。

## 验收条件

- [x] Unit Test · 对多工作表、合并表头、隐藏行、日期、单位、CSV 编码和引号换行样本，核对类型、值及原始行映射。
- [x] Integration Test · 从回答打开指定文件版本、工作表与单元格范围或 CSV 行列，过滤后仍指向原始行。
- [x] Integration Test · 公式缓存缺失或过期时说明可靠性，不能核验的值不参与关键计算。大型明细不依赖逐行向量化。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `6003713`，验证前快进至 `d195ef8`。[实施及验证命令](../../../docs/ai/assistant/changes/0027-23-table-evidence.md) · [表格演示](../../../docs/ai/knowledge/tables.md)

在 nodejs 构建后运行 `node --test modules/knowledge/core/test/table.test.mjs`。在 apps/ai-assistant 安装依赖，配置仅回环可达的隔离 PostgreSQL 16 连接 `ASSISTANT_TEST_DB`，执行 `node --test --test-name-pattern=Excel test/tasks.test.mjs`。原始版本按点击引用时的授权核验，当前仅使用合成登录、文件和模型。真实 IAM、File 预览与下载仍为 BLOCKED。

后端 93 项和 Chrome 3 项通过，无跳过。验证合并表头、隐藏行、日期、单位、跨行字段、50 万条明细和重复编号。浏览器核对 v2 压力表 A5:D5、A6:D6 与 v7 CSV 第 4 行，缓存过期与缺失只显示限制。
