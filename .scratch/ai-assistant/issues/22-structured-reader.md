Status: ready-for-agent
Blocked by: 20

# 22: 结构化文档解析

**What to build**

Word、演示文稿及 Markdown 按章节、页或行定位。

Phase 2 · 规格用户故事 10、42 · 验收 T13

**不涉及范围**　旧版 Office、宏执行及未经验证的固定页码推断。

## 验收条件

- [x] Unit Test · DOCX 样本保留章节、段落、列表和表格关系，PPTX 保留页序和对象，Markdown 与 TXT 保留标题或行号。
- [x] Integration Test · 点击回答中的引用，分别返回指定版本的 Word 段落或表格、幻灯片对象和文本行，长文分块后位置仍准确。
- [x] Integration Test · 缺少稳定页码映射时用实际章节或文本位置定位，损坏和不支持的输入返回明确处理状态。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `f03c7f1`。[实施及验证命令](../../../docs/ai/assistant/changes/0026-22-structured-reader.md) · [格式与限制](../../../docs/ai/knowledge/processing.md)

在 nodejs 构建后，配置临时 PostgreSQL 16 的 `ASSISTANT_TEST_DB`，运行 `node --test --test-isolation=none modules/knowledge/core/test/structured.test.mjs modules/assistant/core/test/evidence.test.mjs services/ai-api/test/file-reads.test.mjs`。验证章节和列表、表格段落、幻灯片关系顺序、代码块及分块偏移。损坏与不支持的输入返回不同失败原因，重复读取不调用模型。

在 apps/ai-assistant 安装依赖后使用同一环境运行 `node --test --test-name-pattern 结构化文档 test/tasks.test.mjs`。Chrome 经独立 Worker 点开 Word v4 长段和表格、PPTX v6 对象、Markdown v8 第 505 行与 TXT v3 第 3 行，核对位置与摘录。仅使用隔离合成资料、身份和模型。真实 IAM 和 File 授权、预览与下载仍为 BLOCKED。
