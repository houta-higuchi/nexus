Status: ready-for-agent
Blocked by: 14

# 15 扫码、标签组合和批量文件操作

## 交付内容

接入服务端检索、归档筛选和批量选择。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F04 F05 F06

## 验收条件

- [ ] Integration Test　键盘扫码并回车后，完全匹配标签值优先。验证分类精确检索、大小写、含斜杠工单及 AND 和 OR 组合。
- [ ] Integration Test　验证文件名、时间、大小、类型、来源、目录子树及归档状态筛选。扩展属性仅展示。分页 total 与实际文件数一致。
- [ ] Integration Test　当前页与全部匹配项的批量操作范围可区分。验证批量下载、关联、移动、标签及删除恢复。

## Comments
