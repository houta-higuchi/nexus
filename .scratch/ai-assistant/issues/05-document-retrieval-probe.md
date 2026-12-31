Status: ready-for-agent
Blocked by: None

# 05: 文档解析与中文检索实验

**What to build**

用合成扫描页、表格和大文件测定位、召回及资源消耗。

Phase 0 · 规格用户故事 41、42、43、80 · 验收 T05

**不涉及范围**　正式知识库、企业资料和生产解析器选型承诺。

## 验收条件

- [x] Integration Test · 独立生成扫描与文字混排页、旋转页、表格和大文件，核对已知编号、单位、页区、源行与公式缓存异常。
- [x] Integration Test · 固定中文同义词、近似型号和报警编号样本，比较精确、词法、向量与混合召回，记录正确来源排名、召回率和误命中。
- [x] Integration Test · 分别记录耗时、内存峰值、资源限制和不支持的格式，超限时返回可辨别的失败，保留各候选的可复现实验。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `569b4f3`。[实施记录](../../../docs/ai/assistant/changes/0009-05-probe.md) · [样本、排名、资源消耗与局限](../../../docs/ai/knowledge/probe.md)。以下命令从仓库根目录分别进入实验目录执行。

```sh
(
  cd fast-api/probes/document-parsing
  export TESSDATA_PREFIX=/usr/local/share/tessdata
  uv sync --frozen
  uv run --frozen python -m compileall -q probe.py test_probe.py
  uv run --frozen python -m unittest -v
)
(
  cd nodejs/probes/document-retrieval
  pnpm --ignore-workspace install --frozen-lockfile
  pnpm run build
  pnpm test
)
```

两个构建通过，解析和检索各 5 项集成测试通过，无跳过。混排 PDF、旋转定位、源行和缓存异常已核对，50 万行大文件及超限反例可复现。按精确、词法、向量、混合顺序，Recall@2 为 3/7、3/7、5/7、7/7，前两名误命中分别为 2、3、3、1。结果限合成样本与本地 8 维向量，不代替生产验收。
