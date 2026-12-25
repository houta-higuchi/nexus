# 中文检索实验

在本目录使用 Node.js 24.19.0 和 pnpm 10.33.4。独立锁文件只用于该实验，根工作区不递归运行本目录。

```sh
pnpm --ignore-workspace install --frozen-lockfile
pnpm run build
pnpm test
```

每个候选单独运行，使用相同的合成来源和问题。测试输出完整来源顺序、正确排名、Recall@2、误命中数、精确率、耗时与峰值内存。参见[实验基线与局限](../../../docs/ai/knowledge/probe.md)。
