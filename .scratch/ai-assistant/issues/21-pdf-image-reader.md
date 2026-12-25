Status: ready-for-agent
Blocked by: 20

# 21: PDF 与图片解析

**What to build**

文字页、扫描页和图片可回到原区域，低置信数值标记。

Phase 2 · 规格用户故事 10、41 · 验收 T13、T15

**不涉及范围**　视频、压缩包和未经批准的外部识别服务。

## 验收条件

- [x] Unit Test · 用文字与扫描混排、旋转、多栏样本校验阅读顺序与去重，区分原文、OCR 和视觉解释。
- [x] Integration Test · 从回答打开指定版本的 PDF 页区、PNG 或 JPG 原图区域，定位失准时展示真实精度及可核验片段。
- [x] Integration Test · 对模糊报警编号、小数点和单位注入识别偏差，低置信数值不得直接用于确定性结论，显示复核提示。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `d195ef8`。见[实施记录](../../../docs/ai/assistant/changes/0025-21-page-reader.md)。按[本地解析说明](../../../fast-api/page-reader/README.md)准备进程，并在同一环境按[后端说明](../../../nodejs/README.md)和[浏览器说明](../../../apps/ai-assistant/README.md)复验。

PyMuPDF 真实解析混排、旋转、多栏和两种图片。Chrome 从合成来源分别选择 v3，打开 PDF 第 32 页、PNG 和 JPG 的同版高亮。偏差注入验证摘录和仅整页降级，也验证识别值未出现在模型输入、SSE 或回答快照中。OCR 尚无校准，全部提示复核。只运行隔离合成样本，真实 IAM、File 授权和预览仍为 BLOCKED。
