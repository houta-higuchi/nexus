Status: ready-for-agent
Blocked by: 20

# 22: 结构化文档解析

**What to build**

Word、演示文稿及 Markdown 按章节、页或行定位。

Phase 2 · 规格用户故事 10、42 · 验收 T13

**不涉及范围**　旧版 Office、宏执行及未经验证的固定页码推断。

## 验收条件

- [ ] Unit Test · DOCX 样本保留章节、段落、列表和表格关系，PPTX 保留页序和对象，Markdown 与 TXT 保留标题或行号。
- [ ] Integration Test · 点击回答中的引用，分别返回指定版本的 Word 段落或表格、幻灯片对象和文本行，长文分块后位置仍准确。
- [ ] Integration Test · 缺少稳定页码映射时用实际章节或文本位置定位，损坏和不支持的输入返回明确处理状态。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments
